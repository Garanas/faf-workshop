using System.Text.Encodings.Web;
using System.Text.Json;

namespace FAForever.Inspect
{
    /// <summary>
    /// The JSON settings of the inspector's output: indented, and with paths and non-ASCII text written
    /// as they are rather than escaped.
    /// </summary>
    internal static class InspectorJson
    {
        public static JsonSerializerOptions Options { get; } = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true,
            // A map or mesh can hold NaN or an infinity, which JSON has no number for.
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        public static JsonWriterOptions WriterOptions { get; } = new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = true,
        };
    }

    /// <summary>
    /// Writes selected values as JSON, for scripts and agents. One match is written as its value; several
    /// as an object keyed by their paths. What the limits leave out is written as an object whose keys
    /// start with <c>$</c>: <c>{"$fields": 12}</c>, <c>{"$elements": 1040, "first": [...]}</c>,
    /// <c>{"$bytes": 174868, "start": "44 44 53 20 …"}</c>, <c>{"$notRead": "show … body"}</c>.
    /// </summary>
    internal sealed class JsonRenderer(Stream output, RenderLimits limits, string fileArgument)
    {
        public void Write(IReadOnlyList<ModelMatch> matches)
        {
            using Utf8JsonWriter writer = new Utf8JsonWriter(output, InspectorJson.WriterOptions);
            if (matches.Count == 1)
            {
                WriteValue(writer, matches[0].Path, matches[0].Value, limits.Depth);
            }
            else
            {
                writer.WriteStartObject();
                foreach (ModelMatch match in matches)
                {
                    writer.WritePropertyName(match.Path.ToString());
                    WriteValue(writer, match.Path, match.Value, limits.Depth);
                }
                writer.WriteEndObject();
            }
            writer.Flush();
            output.WriteByte((byte)'\n');
        }

        private void WriteValue(Utf8JsonWriter writer, ModelPath path, object? value, int depthLeft)
        {
            switch (ModelNode.Of(value))
            {
                case ModelNode.Scalar scalar:
                    JsonSerializer.Serialize(writer, scalar.JsonValue, scalar.JsonValue?.GetType() ?? typeof(object), InspectorJson.Options);
                    break;

                case ModelNode.Bytes bytes:
                    writer.WriteStartObject();
                    writer.WriteNumber("$bytes", bytes.Data.Length);
                    writer.WriteString("start", TextRenderer.DescribeBytes(bytes.Data));
                    writer.WriteEndObject();
                    break;

                case ModelNode.Deferred:
                    writer.WriteStartObject();
                    writer.WriteString("$notRead", $"show {fileArgument} {path}");
                    writer.WriteEndObject();
                    break;

                case ModelNode.Mapping mapping:
                    WriteMapping(writer, path, mapping, depthLeft);
                    break;

                case ModelNode.Sequence sequence:
                    WriteSequence(writer, path, sequence, depthLeft);
                    break;
            }
        }

        private void WriteMapping(Utf8JsonWriter writer, ModelPath path, ModelNode.Mapping mapping, int depthLeft)
        {
            writer.WriteStartObject();
            if (mapping.TypeName is not null)
            {
                writer.WriteString("$type", mapping.TypeName);
            }
            if (depthLeft <= 0 && mapping.Entries.Count > 0)
            {
                writer.WriteNumber("$fields", mapping.Entries.Count);
            }
            else
            {
                foreach (KeyValuePair<string, object?> entry in mapping.Entries)
                {
                    writer.WritePropertyName(entry.Key);
                    WriteValue(writer, path.Append(new PathStep.Key(entry.Key)), entry.Value, depthLeft - 1);
                }
            }
            writer.WriteEndObject();
        }

        private void WriteSequence(Utf8JsonWriter writer, ModelPath path, ModelNode.Sequence sequence, int depthLeft)
        {
            int count = sequence.Items.Count;
            bool allScalars = sequence.IsNumeric || AllScalars(sequence);
            bool fitsDepth = depthLeft > 0 || allScalars;

            if (fitsDepth && count <= limits.Items)
            {
                writer.WriteStartArray();
                for (int i = 0; i < count; i++)
                {
                    WriteValue(writer, path.Append(new PathStep.Index(i)), sequence.Items[i], depthLeft - 1);
                }
                writer.WriteEndArray();
                return;
            }

            writer.WriteStartObject();
            writer.WriteNumber("$elements", count);
            if (sequence.IsNumeric && count > 0)
            {
                (double minimum, double maximum) = TextRenderer.Range(sequence);
                writer.WritePropertyName("min");
                JsonSerializer.Serialize(writer, minimum, InspectorJson.Options);
                writer.WritePropertyName("max");
                JsonSerializer.Serialize(writer, maximum, InspectorJson.Options);
            }
            if (fitsDepth)
            {
                writer.WritePropertyName("first");
                writer.WriteStartArray();
                for (int i = 0; i < Math.Min(count, limits.Items); i++)
                {
                    WriteValue(writer, path.Append(new PathStep.Index(i)), sequence.Items[i], depthLeft - 1);
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }

        private static bool AllScalars(ModelNode.Sequence sequence)
        {
            foreach (object? item in sequence.Items)
            {
                if (ModelNode.Of(item) is not ModelNode.Scalar)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
