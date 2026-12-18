using System.Text;
using CommandLine;

namespace FAForever.Inspect
{
    [Verb("show", HelpText = "Show a file's contents as its library reads them, or one part of them: "
        + "'show theta.scmap skybox', 'show 25717491.fafreplay header', 'show uel0101_unit.bp UnitBlueprint.Weapon[1]'.")]
    internal sealed class ShowOptions
    {
        [Value(0, MetaName = "file", Required = true, HelpText = "The file: .scmap, .scm, .fafreplay, .scfareplay, "
            + ".lua (_save.lua, _scenario.lua), .bp or .zip; a file in an archive as archive.zip!/folder/file.scmap.")]
        public string File { get; set; } = "";

        [Value(1, MetaName = "path", HelpText = "The part to show: fields separated by dots, each with selectors "
            + "in brackets: [3] (from 0; on a Lua table the key 3), [2..5], [10..], [*], [field=value] "
            + "([type=IssueCommand] by kind), ['key with spaces']. Case does not matter. Without one, the whole file.")]
        public string? Path { get; set; }

        [Option("json", HelpText = "Write JSON, for scripts and agents; what the limits leave out is an object with $-keys.")]
        public bool Json { get; set; }

        [Option('d', "depth", Default = 2, HelpText = "How many levels below the shown part to write.")]
        public int Depth { get; set; }

        [Option('n', "items", Default = 20, HelpText = "How many elements of a list to write.")]
        public int Items { get; set; }

        [Option("all", HelpText = "Write everything below the shown part, without the depth and items limits "
            + "(raw bytes stay summarised).")]
        public bool All { get; set; }

        [Option("format", HelpText = "Read the file as scmap, scm, replay, lua or zip, whatever its name.")]
        public FileFormat? Format { get; set; }
    }

    [Verb("layout", HelpText = "Show where each part of a file lies: offset, length and what it holds, as the "
        + "library reads it: 'layout theta.scmap', 'layout theta.scmap skybox', 'layout 25717491.fafreplay header'.")]
    internal sealed class LayoutOptions
    {
        [Value(0, MetaName = "file", Required = true, HelpText = "The file: .scmap, .scm, .fafreplay, .scfareplay or .zip; "
            + "a file in an archive as archive.zip!/folder/file.scmap.")]
        public string File { get; set; } = "";

        [Value(1, MetaName = "path", HelpText = "The part to show, by the names the layout gives: 'skybox', 'decals[3]', "
            + "'decals[10..20]', 'props[*]'. A replay has two spaces, 'file' and 'stream' (the decompressed replay, "
            + "where the header and the messages are); a path without one goes into the stream.")]
        public string? Path { get; set; }

        [Option("json", HelpText = "Write JSON, for scripts and agents.")]
        public bool Json { get; set; }

        [Option('d', "depth", HelpText = "How many levels of parts to write below the shown one; by default 0 for the "
            + "whole file and 1 for a selected part.")]
        public int? Depth { get; set; }

        [Option('n', "items", Default = 20, HelpText = "How many parts of a list to write.")]
        public int Items { get; set; }

        [Option("all", HelpText = "Write every part below the shown one.")]
        public bool All { get; set; }

        [Option("format", HelpText = "Read the file as scmap, scm, replay or zip, whatever its name.")]
        public FileFormat? Format { get; set; }
    }

    internal static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Parser parser = new Parser(settings =>
            {
                settings.CaseInsensitiveEnumValues = true;
                settings.HelpWriter = Console.Error;
            });
            return parser.ParseArguments(args, typeof(ShowOptions), typeof(LayoutOptions)).MapResult(
                (ShowOptions options) => Show(options, Console.Out, Console.Error),
                (LayoutOptions options) => LayoutCommand.Run(options, Console.Out, Console.Error),
                _ => 2);
        }

        /// <summary>
        /// The <c>show</c> verb: opens the file, selects the path and writes what it selected.
        /// </summary>
        /// <returns>The exit code: 0 when it wrote, 1 when the file or the path is wrong.</returns>
        public static int Show(ShowOptions options, TextWriter output, TextWriter errors)
        {
            try
            {
                ModelPath path = ModelPath.Parse(options.Path);
                object model = InspectedFile.Open(options.File, options.Format);
                IReadOnlyList<ModelMatch> matches = ModelNavigator.Select(model, path);
                RenderLimits limits = options.All ? RenderLimits.None : new RenderLimits(options.Depth, options.Items);
                string fileArgument = Quote(options.File);

                if (options.Json)
                {
                    using MemoryStream json = new MemoryStream();
                    new JsonRenderer(json, limits, fileArgument).Write(matches);
                    output.Write(Encoding.UTF8.GetString(json.ToArray()));
                }
                else
                {
                    new TextRenderer(output, limits, fileArgument).Write(matches, System.IO.Path.GetFileName(options.File));
                }
                return 0;
            }
            catch (Exception failure) when (failure is InspectException or ModelPathException or FormatException)
            {
                errors.WriteLine(failure.Message);
                return 1;
            }
        }

        private static string Quote(string argument) => argument.Contains(' ') ? $"\"{argument}\"" : argument;
    }
}
