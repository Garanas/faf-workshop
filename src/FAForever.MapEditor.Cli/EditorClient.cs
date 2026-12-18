using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FAForever.MapEditor.Cli
{
    /// <summary>
    /// Sends a command to an editor started with <c>--automation port</c> and prints its answer:
    /// <c>faf-map editor stroke points=[[10,10],[50,50]]</c>.
    /// </summary>
    public static class EditorClient
    {
        /// <param name="json">
        /// The command's arguments as one JSON object, or <c>@file</c> for a file that holds it (see
        /// <see cref="BuildBody"/>); null for none.
        /// </param>
        /// <returns>0 when the editor did the command, 1 when it refused, 3 when no editor answered.</returns>
        public static int Send(int port, string command, IEnumerable<string> arguments, string? json = null)
        {
            JsonObject body;
            try
            {
                body = BuildBody(command, arguments, json);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }

            using HttpClient client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            try
            {
                // always a body: Windows refuses a POST without one
                using StringContent content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                using HttpResponseMessage response = client.PostAsync($"http://localhost:{port}/{command}", content).GetAwaiter().GetResult();
                Console.WriteLine(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                return response.IsSuccessStatusCode ? 0 : 1;
            }
            catch (HttpRequestException exception)
            {
                Console.Error.WriteLine($"No editor answered on port {port}; start one with faf-map-editor --automation {port} ({exception.Message})");
                return 3;
            }
        }

        /// <summary>
        /// The request body for a command: the <c>name=value</c> pairs, and the JSON object of
        /// <paramref name="json"/> whose members are added to them. A member can have any name and any JSON
        /// value there, so <c>--args '{"id":3,"refs":["snapshot:3"]}'</c> passes an argument called <c>id</c>
        /// and an array. For <c>run</c>, where <c>id</c> names the command to run, the first argument without
        /// an <c>=</c> is that id (<c>run snapshot.look</c>), and the object is the command's own arguments
        /// (sent as <c>args</c>, which the editor passes on); for any other command it is the body itself.
        /// </summary>
        /// <exception cref="ArgumentException">An argument that is no <c>name=value</c>, or JSON that is no object.</exception>
        public static JsonObject BuildBody(string command, IEnumerable<string> arguments, string? json)
        {
            JsonObject body = [];
            bool isRun = command == "run";
            foreach (string argument in arguments)
            {
                int split = argument.IndexOf('=');
                if (split <= 0)
                {
                    if (isRun && !body.ContainsKey("id") && split < 0 && argument.Length > 0)
                    {
                        body["id"] = argument;
                        continue;
                    }
                    throw new ArgumentException($"'{argument}' is not name=value");
                }
                body[argument[..split]] = Value(argument[(split + 1)..]);
            }
            if (json is not null)
            {
                string text = json.StartsWith('@') ? File.ReadAllText(json[1..]) : json;
                JsonObject given;
                try
                {
                    given = JsonNode.Parse(text) as JsonObject ?? throw new ArgumentException("--args must be a JSON object");
                }
                catch (JsonException exception)
                {
                    throw new ArgumentException($"--args is not JSON: {exception.Message}");
                }
                JsonObject target = body;
                if (isRun)
                {
                    target = body["args"] as JsonObject ?? [];
                    body["args"] = target;
                }
                foreach ((string name, JsonNode? value) in given.ToList())
                {
                    given.Remove(name);
                    target[name] = value;
                }
            }
            return body;
        }

        /// <summary>
        /// A value that reads as JSON (a number, an array, true) as such, any other as text: a path
        /// stays a path.
        /// </summary>
        private static JsonNode? Value(string text)
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                return JsonValue.Create(text);
            }
        }
    }
}
