using System.IO.Compression;
using System.Text.Json;

namespace FAForever.Inspect.Tests
{
    [TestClass]
    public class LayoutTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001/HardFFA.scmap";
        private const string ThetaPassage = "assets/maps/theta_passage_-_faf_version.v0001/theta_passage_-_faf_version.scmap";
        private const string FafReplay = "assets/replays/23225104.fafreplay";
        private const string ScfaReplay = "assets/replays/22338092.scfareplay";
        private const string Mesh = "assets/meshes/xsa0402_lod1.scm";
        private const string Save = "assets/maps/HardFFA.v0001/HardFFA_save.lua";
        private const string Scenario = "assets/maps/HardFFA.v0001/HardFFA_scenario.lua";

        private static (int ExitCode, string Output, string Errors) Layout(string file, string? path = null, params string[] options)
        {
            LayoutOptions layoutOptions = new LayoutOptions
            {
                File = file,
                Path = path,
                Json = options.Contains("--json"),
                All = options.Contains("--all"),
                Depth = options.Contains("-d0") ? 0 : null,
                Items = 20,
            };
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            int exitCode = LayoutCommand.Run(layoutOptions, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        [TestMethod]
        public void ShowsWhereTheSkyboxLies()
        {
            long length = new FileInfo(ThetaPassage).Length;

            (int exitCode, string output, _) = Layout(ThetaPassage, "skybox", "--json");

            Assert.AreEqual(0, exitCode);
            using JsonDocument json = JsonDocument.Parse(output);
            Assert.AreEqual("skybox", json.RootElement.GetProperty("name").GetString());
            long end = json.RootElement.GetProperty("offset").GetInt64() + json.RootElement.GetProperty("length").GetInt64();
            Assert.IsTrue(end < length, "the skybox ends before the props");
            Assert.AreEqual(463, json.RootElement.GetProperty("length").GetInt64());
        }

        [TestMethod]
        public void ListsThePartsOfAMapInOrderWithTheirOffsets()
        {
            (int exitCode, string output, _) = Layout(HardFfa);

            Assert.AreEqual(0, exitCode);
            string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.AreEqual("offset        length  part", lines[0]);
            StringAssert.StartsWith(lines[1], "0x00000000             8  header");
            StringAssert.Contains(output, "heightmap (4 parts)");
            StringAssert.Contains(output, "props (2,227 parts)");
            Assert.IsFalse(output.Contains("(not read)"), "a map has no byte the parser skips");
        }

        [TestMethod]
        public void ShowsAPartWithItsChildrenAndLimitsTheElementsOfAList()
        {
            (int exitCode, string output, _) = Layout(HardFfa, "props");

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "  count");
            StringAssert.Contains(output, "  [19]");
            Assert.IsFalse(output.Contains("  [20]"));
            StringAssert.Contains(output, "… 2,206 more: props[20..]");
        }

        [TestMethod]
        public void SelectsElementsByRange()
        {
            (int exitCode, string output, _) = Layout(HardFfa, "decals[3..4]", "-d0");

            Assert.AreEqual(0, exitCode);
            string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual(3, lines.Length);
            StringAssert.EndsWith(lines[1].TrimEnd(), "decals[3] (9 parts)");
            StringAssert.EndsWith(lines[2].TrimEnd(), "decals[4] (9 parts)");
        }

        [TestMethod]
        public void ShowsTheFileAndTheStreamOfAFafReplay()
        {
            (int exitCode, string output, _) = Layout(FafReplay, null, "--json");

            Assert.AreEqual(0, exitCode);
            using JsonDocument json = JsonDocument.Parse(output);
            JsonElement file = json.RootElement.GetProperty("file");
            Assert.AreEqual("metadata", file[0].GetProperty("name").GetString());
            Assert.AreEqual("body", file[1].GetProperty("name").GetString());
            Assert.AreEqual(new FileInfo(FafReplay).Length, file[1].GetProperty("offset").GetInt64() + file[1].GetProperty("length").GetInt64());
            JsonElement stream = json.RootElement.GetProperty("stream");
            Assert.AreEqual("header", stream[0].GetProperty("name").GetString());
            Assert.AreEqual(332_540, stream[1].GetProperty("children").GetProperty("$parts").GetInt32());
        }

        [TestMethod]
        public void GoesIntoTheStreamOfAReplayByDefault()
        {
            (int exitCode, string output, _) = Layout(FafReplay, "header.seed");
            (int fileExitCode, string file, _) = Layout(FafReplay, "file.metadata");

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "stream (offsets from the first byte of the decompressed body):");
            StringAssert.Contains(output, "4  stream.header.seed");
            Assert.AreEqual(0, fileExitCode);
            StringAssert.Contains(file, "0x00000000           567  file.metadata: a line of JSON");
        }

        [TestMethod]
        public void DescribesTheMessagesOfAReplay()
        {
            (int exitCode, string output, _) = Layout(ScfaReplay, "body[0..1]");

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "stream.body[0]: SetCommandSource 0");
            StringAssert.Contains(output, "stream.body[1]: ");
        }

        [TestMethod]
        public void ShowsTheSkippedBytesOfAMesh()
        {
            (int exitCode, string output, _) = Layout(Mesh);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "header (12 parts): MODL");
            StringAssert.Contains(output, "(not read)");
            StringAssert.Contains(output, "vertices (");
        }

        [TestMethod]
        public void ShowsTheEntriesOfAnArchiveAndAFileInIt()
        {
            string folder = Path.Combine(Path.GetTempPath(), "faf-inspect-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string archive = Path.Combine(folder, "hardffa.v0001.zip");
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(HardFfa, "HardFFA.v0001/HardFFA.scmap");
                    zip.CreateEntryFromFile(Scenario, "HardFFA.v0001/HardFFA_scenario.lua");
                }

                (int exitCode, string output, _) = Layout(archive, null, "--json");
                (int entryExitCode, string entry, _) = Layout(archive + "!/hardffa.scmap", "version");

                Assert.AreEqual(0, exitCode);
                using JsonDocument json = JsonDocument.Parse(output);
                CollectionAssert.AreEqual(
                    new[] { "HardFFA.v0001/HardFFA.scmap", "HardFFA.v0001/HardFFA_scenario.lua", "directory", "endOfDirectory" },
                    json.RootElement.EnumerateArray().Select(part => part.GetProperty("name").GetString()).ToList());
                long position = 0;
                foreach (JsonElement part in json.RootElement.EnumerateArray())
                {
                    Assert.AreEqual(position, part.GetProperty("offset").GetInt64());
                    position += part.GetProperty("length").GetInt64();
                }
                Assert.AreEqual(new FileInfo(archive).Length, position);
                Assert.AreEqual(0, entryExitCode);
                StringAssert.Contains(entry, "0x000400a2             4  version");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void RefusesTextFiles()
        {
            (int exitCode, _, string errors) = Layout(Save);

            Assert.AreEqual(1, exitCode);
            StringAssert.Contains(errors, "is text: layout reads the binary formats");
        }

        [TestMethod]
        public void NamesThePartsThereAreWhenAPartIsMissing()
        {
            (int exitCode, _, string errors) = Layout(HardFfa, "skybox");

            Assert.AreEqual(1, exitCode);
            StringAssert.Contains(errors, "The file has no part 'skybox'; it has header, previewHeader");
        }
    }
}
