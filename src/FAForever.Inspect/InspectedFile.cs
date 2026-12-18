using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using FAForever.FileFormats.Lua;
using FAForever.FileFormats.Map;
using FAForever.FileFormats.Mesh;
using FAForever.FileFormats.Replay;

namespace FAForever.Inspect
{
    /// <summary>
    /// The formats the inspector reads.
    /// </summary>
    internal enum FileFormat
    {
        Scmap,
        Scm,
        Replay,
        Lua,
        Zip,
    }

    /// <summary>
    /// A replay as the inspector shows it: the metadata line of a FAF replay, the header, and the body,
    /// which is read only when a path goes into it.
    /// </summary>
    internal sealed record ReplayFile(ReplayMetadata? Metadata, ReplayHeader Header, DeferredValue Body);

    /// <summary>
    /// A file in a zip archive, such as a map from the vault.
    /// </summary>
    /// <param name="Name">The path in the archive, with forward slashes.</param>
    /// <param name="Length">The size of the file, in bytes.</param>
    /// <param name="CompressedLength">The size of the file in the archive, in bytes.</param>
    internal sealed record ZipEntryInfo(string Name, long Length, long CompressedLength);

    /// <summary>
    /// The file could not be opened or read as the format it was taken for; the message says why.
    /// </summary>
    internal sealed class InspectException(string message, Exception? inner = null) : Exception(message, inner);

    /// <summary>
    /// Opens a file and reads it into the model of its format. A file in a zip archive is named
    /// <c>archive.zip!/folder/file.scmap</c>.
    /// </summary>
    internal static partial class InspectedFile
    {
        // The functions a blueprint file calls, which lua/system/Blueprints.lua defines; the inspector
        // keeps the table each call is given.
        private static readonly string[] BlueprintFunctions =
        [
            "UnitBlueprint", "ProjectileBlueprint", "PropBlueprint", "MeshBlueprint",
            "EmitterBlueprint", "TrailEmitterBlueprint", "BeamBlueprint",
        ];

        /// <summary>
        /// Reads a file into its model: the format's record (<see cref="Scmap"/>, <see cref="Scm"/>), a
        /// <see cref="ReplayFile"/>, the globals and blueprint calls of a Lua file, or the entries of an archive.
        /// </summary>
        /// <param name="argument">The file as given on the command line.</param>
        /// <param name="format">The format to read it as; null to tell from its name and first bytes.</param>
        /// <exception cref="InspectException">The file is missing or not in the format.</exception>
        public static object Open(string argument, FileFormat? format)
        {
            (string name, byte[] bytes) = ReadBytes(argument);
            FileFormat chosen = format ?? Detect(name, bytes);
            try
            {
                return chosen switch
                {
                    FileFormat.Scmap => ScmapParser.Parse(bytes),
                    FileFormat.Scm => ScmParser.Parse(bytes),
                    FileFormat.Replay => ReadReplay(bytes),
                    FileFormat.Lua => ReadLua(DecodeText(bytes)),
                    FileFormat.Zip => ListZip(bytes),
                    _ => throw new InspectException($"Unknown format {chosen}"),
                };
            }
            catch (Exception failure) when (failure is not InspectException)
            {
                throw new InspectException($"{name} is not a readable {chosen} file: {failure.Message}", failure);
            }
        }

        /// <summary>
        /// Tells a format from a file's extension, and else from its first bytes.
        /// </summary>
        /// <exception cref="InspectException">Neither says.</exception>
        public static FileFormat Detect(string name, ReadOnlySpan<byte> bytes)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".scmap":
                    return FileFormat.Scmap;
                case ".scm":
                    return FileFormat.Scm;
                case ".fafreplay":
                case ".scfareplay":
                    return FileFormat.Replay;
                case ".lua":
                case ".bp":
                    return FileFormat.Lua;
                case ".zip":
                    return FileFormat.Zip;
            }

            if (bytes.StartsWith("Map\x1a"u8))
            {
                return FileFormat.Scmap;
            }
            if (bytes.StartsWith("MODL"u8))
            {
                return FileFormat.Scm;
            }
            if (bytes.StartsWith("PK\x03\x04"u8))
            {
                return FileFormat.Zip;
            }
            throw new InspectException(
                $"Cannot tell the format of {name}: give --format scmap, scm, replay, lua or zip");
        }

        /// <summary>
        /// Reads the bytes of a file, or of a file in an archive (<c>archive.zip!/inner/path</c>).
        /// </summary>
        private static (string Name, byte[] Bytes) ReadBytes(string argument)
        {
            Match inArchive = ArchivePathPattern().Match(argument);
            if (!inArchive.Success)
            {
                if (!File.Exists(argument))
                {
                    throw new InspectException(Directory.Exists(argument)
                        ? $"{argument} is a folder; name a file in it"
                        : $"There is no file {argument}");
                }
                return (Path.GetFileName(argument), File.ReadAllBytes(argument));
            }

            string archivePath = inArchive.Groups["archive"].Value;
            string innerPath = inArchive.Groups["inner"].Value.Replace('\\', '/');
            if (!File.Exists(archivePath))
            {
                throw new InspectException($"There is no file {archivePath}");
            }

            using ZipArchive archive = ZipFile.OpenRead(archivePath);
            ZipArchiveEntry entry = FindEntry(archive, innerPath, archivePath);
            using Stream entryStream = entry.Open();
            using MemoryStream copy = new MemoryStream();
            entryStream.CopyTo(copy);
            return (entry.Name, copy.ToArray());
        }

        /// <summary>
        /// The entry at a path in the archive, matched without regard to case; a path that names only
        /// the end of one entry's path (<c>theta.scmap</c> for <c>theta.v0001/theta.scmap</c>) finds it too.
        /// </summary>
        private static ZipArchiveEntry FindEntry(ZipArchive archive, string innerPath, string archivePath)
        {
            string wanted = innerPath.TrimStart('/');
            ZipArchiveEntry? exact = archive.Entries
                .FirstOrDefault(entry => string.Equals(entry.FullName, wanted, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            List<ZipArchiveEntry> endings = archive.Entries
                .Where(entry => entry.FullName.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (endings.Count == 1)
            {
                return endings[0];
            }

            string names = string.Join(", ", (endings.Count > 1 ? endings : archive.Entries.ToList())
                .Where(entry => entry.Name.Length > 0)
                .Select(entry => entry.FullName)
                .Take(40));
            throw new InspectException(endings.Count > 1
                ? $"{wanted} matches several files of {archivePath}: {names}"
                : $"{archivePath} holds no file {wanted}; it holds {names}");
        }

        private static string DecodeText(byte[] bytes)
        {
            // The game's own files are ASCII, some maps carry a byte order mark, and a few Latin-1 text.
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(bytes);
            }
        }

        /// <summary>
        /// Reads the metadata (of a FAF replay) and the header; the body waits until it is asked for.
        /// </summary>
        private static ReplayFile ReadReplay(byte[] bytes)
        {
            // A FAF replay starts with its JSON metadata on one line; an original one with the
            // game's version string.
            ReplayLoadingStage stage = bytes.Length > 0 && bytes[0] == (byte)'{'
                ? new ReplayLoadingStage.NotStarted(new MemoryStream(bytes))
                : new ReplayLoadingStage.Decompressed(new MemoryStream(bytes), null);

            while (stage is not ReplayLoadingStage.WithScenario)
            {
                stage = stage switch
                {
                    ReplayLoadingStage.NotStarted notStarted => ReplayLoader.ProcessReplayStage(notStarted),
                    ReplayLoadingStage.WithMetadata withMetadata => ReplayLoader.ProcessReplayStage(withMetadata),
                    ReplayLoadingStage.Decompressed decompressed => ReplayLoader.ProcessReplayStage(decompressed),
                    ReplayLoadingStage.Failed failed => throw new InspectException($"The replay cannot be read: {failed.Message}"),
                    _ => throw new InspectException($"Unexpected stage {stage.GetType().Name}"),
                };
            }

            ReplayLoadingStage.WithScenario withScenario = (ReplayLoadingStage.WithScenario)stage;
            DeferredValue body = new DeferredValue(() => ReadReplayBody(withScenario));
            return new ReplayFile(withScenario.Metadata, withScenario.Header, body);
        }

        private static ReplayBody ReadReplayBody(ReplayLoadingStage.WithScenario withScenario)
        {
            const int batchSize = 100_000;
            ReplayLoadingStage stage = ReplayLoader.ProcessReplayStage(withScenario, batchSize);
            while (true)
            {
                switch (stage)
                {
                    case ReplayLoadingStage.Complete complete:
                        return complete.Body;
                    case ReplayLoadingStage.AtInput atInput:
                        stage = ReplayLoader.ProcessReplayStage(atInput, batchSize);
                        break;
                    case ReplayLoadingStage.Failed failed:
                        throw new InspectException($"The body of the replay cannot be read: {failed.Message}");
                    default:
                        throw new InspectException($"Unexpected stage {stage.GetType().Name}");
                }
            }
        }

        /// <summary>
        /// Runs a Lua data file (<c>_save.lua</c>, <c>_scenario.lua</c>, a blueprint) and returns what it
        /// defines: the globals it assigns (<c>Scenario</c>, <c>ScenarioInfo</c>) and, for a blueprint, the
        /// table of each blueprint call by its function (<c>UnitBlueprint</c>), a list when it is called
        /// more than once.
        /// </summary>
        private static Dictionary<string, object?> ReadLua(string source)
        {
            List<(string Function, LuaData Table)> calls = new List<(string, LuaData)>();
            Dictionary<string, LuaFunction> functions = new Dictionary<string, LuaFunction>(MapLuaFunctions.All);
            foreach (string function in BlueprintFunctions)
            {
                functions[function] = arguments =>
                {
                    calls.Add((function, arguments.Count > 0 ? arguments[0] : new LuaData.Nil()));
                    return new LuaData.Nil();
                };
            }
            // In the game Sound() makes a sound handle of its table; the table is what the file says.
            functions["Sound"] = arguments => arguments.Count > 0 ? arguments[0] : new LuaData.Nil();

            IReadOnlyDictionary<string, LuaData> globals = LuaSourceParser.Execute(source, functions, Categories(source));

            Dictionary<string, object?> result = new Dictionary<string, object?>();
            foreach ((string name, LuaData value) in globals)
            {
                result[name] = value;
            }
            foreach (IGrouping<string, (string Function, LuaData Table)> group in calls.GroupBy(call => call.Function))
            {
                List<LuaData> tables = group.Select(call => call.Table).ToList();
                result[group.Key] = tables.Count == 1 ? tables[0] : tables;
            }
            return result;
        }

        /// <summary>
        /// The game's <c>categories</c> table, as far as the file names its members
        /// (<c>categories.MOBILE</c>): each stands for its own name, as <see cref="MapSaveParser"/> does.
        /// </summary>
        private static Dictionary<string, LuaData> Categories(string source)
        {
            Dictionary<string, LuaData> categories = new Dictionary<string, LuaData>();
            foreach (Match match in CategoryPattern().Matches(source))
            {
                string name = match.Groups[1].Value;
                categories[name] = new LuaData.String(name);
            }
            return new Dictionary<string, LuaData> { ["categories"] = new LuaData.Table(categories) };
        }

        private static List<ZipEntryInfo> ListZip(byte[] bytes)
        {
            using ZipArchive archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            return archive.Entries
                .Where(entry => entry.Name.Length > 0)
                .Select(entry => new ZipEntryInfo(entry.FullName, entry.Length, entry.CompressedLength))
                .ToList();
        }

        [GeneratedRegex(@"^(?<archive>.+?\.zip)![/\\](?<inner>.+)$", RegexOptions.IgnoreCase)]
        private static partial Regex ArchivePathPattern();

        [GeneratedRegex(@"\bcategories\.([A-Za-z_][A-Za-z0-9_]*)")]
        private static partial Regex CategoryPattern();
    }
}
