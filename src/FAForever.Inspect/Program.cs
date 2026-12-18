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

    [Verb("hex", HelpText = "Dump the bytes of a part of a file, each field on its own line with its name: "
        + "'hex theta.scmap lighting', 'hex theta.scmap 0x60552:32', 'hex 25717491.fafreplay header.seed'.")]
    internal sealed class HexOptions
    {
        [Value(0, MetaName = "file", Required = true, HelpText = "The file; a file in an archive as archive.zip!/folder/file.scmap.")]
        public string File { get; set; } = "";

        [Value(1, MetaName = "target", Required = true, HelpText = "A part, by the names layout gives ('skybox', "
            + "'decals[3]', 'props[0..2]'), or an offset and a length in bytes ('0x60552:32', '394578:32'; an offset "
            + "alone shows --bytes bytes).")]
        public string Target { get; set; } = "";

        [Option("space", HelpText = "For a replay: 'file' or 'stream' (the decompressed replay, the default).")]
        public string? Space { get; set; }

        [Option('b', "bytes", Default = 256, HelpText = "How many bytes to write at most.")]
        public long Bytes { get; set; }

        [Option("all", HelpText = "Write every byte of the target.")]
        public bool All { get; set; }

        [Option("json", HelpText = "Write JSON: per field its path, offset, length and bytes in hexadecimal.")]
        public bool Json { get; set; }

        [Option("format", HelpText = "Read the file as scmap, scm, replay, lua or zip, whatever its name.")]
        public FileFormat? Format { get; set; }
    }

    [Verb("find", HelpText = "Find where text, bytes or a number occur in a file, and in which field: "
        + "'find theta.scmap cirrus', 'find theta.scmap --float 17.5', 'find 25717491.fafreplay --int 60 --in header'.")]
    internal sealed class FindOptions
    {
        [Value(0, MetaName = "file", Required = true, HelpText = "The file; a file in an archive as archive.zip!/folder/file.scmap.")]
        public string File { get; set; } = "";

        [Value(1, MetaName = "text", HelpText = "Text to find, in UTF-8 and in UTF-16.")]
        public string? Text { get; set; }

        [Option("bytes", HelpText = "Bytes to find, in hexadecimal: '4d617000'.")]
        public string? Bytes { get; set; }

        [Option("float", HelpText = "A 32-bit float to find, as the file writes it (little-endian): '17.5'.")]
        public string? Float { get; set; }

        [Option("int", HelpText = "A 32-bit integer to find (little-endian): '60'.")]
        public string? Int { get; set; }

        [Option('i', "ignore-case", HelpText = "Match text without regard to case (ASCII letters).")]
        public bool IgnoreCase { get; set; }

        [Option("in", HelpText = "Search only this part, by the names layout gives: 'skybox', 'decals[0..9]'.")]
        public string? In { get; set; }

        [Option('n', "items", Default = 20, HelpText = "How many places to write.")]
        public int Items { get; set; }

        [Option("all", HelpText = "Write every place.")]
        public bool All { get; set; }

        [Option("json", HelpText = "Write JSON: the count, and per place its space, offset, encoding and field.")]
        public bool Json { get; set; }

        [Option("format", HelpText = "Read the file as scmap, scm, replay, lua or zip, whatever its name.")]
        public FileFormat? Format { get; set; }
    }

    [Verb("extract", HelpText = "Write one part of a file to a file of its own: 'extract theta.scmap preview -o preview.dds', "
        + "'extract theta.scmap heightmap -o height.pgm', 'extract 25717491.fafreplay stream -o 25717491.scfareplay'.")]
    internal sealed class ExtractOptions
    {
        [Value(0, MetaName = "file", Required = true, HelpText = "The file; a file in an archive as archive.zip!/folder/file.scmap.")]
        public string File { get; set; } = "";

        [Value(1, MetaName = "path", HelpText = "The part, by the names layout gives; without one, the whole file "
            + "(the way to take a file out of an archive). An embedded file (preview, waterMap, normalMaps[0], "
            + "stratumMasks[0]) gives its image.")]
        public string? Path { get; set; }

        [Option('o', "output", Required = true, HelpText = "The file to write.")]
        public string Output { get; set; } = "";

        [Option("as", Default = ExtractForm.Auto, HelpText = "raw: the bytes as they are; png or pgm: a greyscale picture "
            + "of a map's heightmap (16 bits), water masks or terrain types; auto (default): by the output's extension.")]
        public ExtractForm As { get; set; }

        [Option("stretch", HelpText = "For a picture: make its lowest value black and its highest white (8 bits), "
            + "for looking at it; the values themselves are lost.")]
        public bool Stretch { get; set; }

        [Option("format", HelpText = "Read the file as scmap, scm, replay, lua or zip, whatever its name.")]
        public FileFormat? Format { get; set; }
    }

    [Verb("diff", HelpText = "Show what differs between two files of one format, field by field as the library "
        + "reads them: 'diff a.scmap b.scmap', 'diff a.scmap b.scmap lighting', 'diff a.scmap b.scmap --layout' (by bytes).")]
    internal sealed class DiffOptions
    {
        [Value(0, MetaName = "a", Required = true, HelpText = "The first file; a file in an archive as archive.zip!/folder/file.scmap.")]
        public string A { get; set; } = "";

        [Value(1, MetaName = "b", Required = true, HelpText = "The second file, of the same format.")]
        public string B { get; set; } = "";

        [Value(2, MetaName = "path", HelpText = "Compare only this part: a path as show takes it ('lighting', "
            + "'props[0..9]', 'header.armies'), or with --layout as layout names it.")]
        public string? Path { get; set; }

        [Option("layout", HelpText = "Compare the bytes of each part as layout names them, not the values read: "
            + "for a writer that writes the same values in other bytes.")]
        public bool Layout { get; set; }

        [Option('t', "tolerance", Default = 0.0, HelpText = "Numbers that differ by at most this much count as equal: "
            + "'1e-6' for floats that went through a conversion.")]
        public double Tolerance { get; set; }

        [Option('n', "items", Default = 30, HelpText = "How many differences to write.")]
        public int Items { get; set; }

        [Option("all", HelpText = "Write every difference.")]
        public bool All { get; set; }

        [Option("json", HelpText = "Write JSON: the count, and per difference its path, change and both sides.")]
        public bool Json { get; set; }

        [Option("format", HelpText = "Read both files as scmap, scm, replay, lua or zip, whatever their names.")]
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
            return parser.ParseArguments(
                    args, typeof(ShowOptions), typeof(LayoutOptions), typeof(HexOptions), typeof(FindOptions), typeof(ExtractOptions),
                    typeof(DiffOptions))
                .MapResult(
                    (ShowOptions options) => Show(options, Console.Out, Console.Error),
                    (LayoutOptions options) => LayoutCommand.Run(options, Console.Out, Console.Error),
                    (HexOptions options) => HexCommand.Run(options, Console.Out, Console.Error),
                    (FindOptions options) => FindCommand.Run(options, Console.Out, Console.Error),
                    (ExtractOptions options) => ExtractCommand.Run(options, Console.Out, Console.Error),
                    (DiffOptions options) => DiffCommand.Run(options, Console.Out, Console.Error),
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
