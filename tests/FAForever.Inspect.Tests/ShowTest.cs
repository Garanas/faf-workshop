using System.IO.Compression;
using System.Text.Json;

namespace FAForever.Inspect.Tests
{
    [TestClass]
    public class ShowTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001/HardFFA.scmap";
        private const string ThetaPassage = "assets/maps/theta_passage_-_faf_version.v0001/theta_passage_-_faf_version.scmap";
        private const string FafReplay = "assets/replays/23225104.fafreplay";
        private const string ScfaReplay = "assets/replays/22338092.scfareplay";
        private const string Mesh = "assets/meshes/xsa0402_lod1.scm";
        private const string Blueprint = "assets/blueprints/DAA0206_unit.bp";
        private const string Save = "assets/maps/HardFFA.v0001/HardFFA_save.lua";
        private const string Scenario = "assets/maps/HardFFA.v0001/HardFFA_scenario.lua";

        private static (int ExitCode, string Output, string Errors) Show(string file, string? path = null, params string[] options)
        {
            ShowOptions showOptions = new ShowOptions
            {
                File = file,
                Path = path,
                Json = options.Contains("--json"),
                All = options.Contains("--all"),
                Depth = 2,
                Items = 20,
            };
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            int exitCode = Program.Show(showOptions, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        [TestMethod]
        public void ShowsTheSkyboxOfAMapThatHasOne()
        {
            (int exitCode, string output, _) = Show(ThetaPassage, "skybox");

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "albedo: \"/textures/environment/Decal_test_Albedo003.dds\"");
            StringAssert.Contains(output, "planets: 4 elements");
        }

        [TestMethod]
        public void ShowsAMissingSkyboxAsNull()
        {
            (int exitCode, string output, _) = Show(HardFfa, "skybox");

            Assert.AreEqual(0, exitCode);
            Assert.AreEqual("skybox: null", output.Trim());
        }

        [TestMethod]
        public void SummarisesRawBytesAndLongListsOfNumbers()
        {
            (_, string output, _) = Show(HardFfa, null);

            StringAssert.Contains(output, "preview: ");
            StringAssert.Contains(output, "|DDS ");
            (_, string heightmap, _) = Show(HardFfa, "heightmap.samples");
            StringAssert.StartsWith(heightmap, "heightmap.samples: ushort[66049], min ");
        }

        [TestMethod]
        public void ReadsTheHeaderOfAReplayWithoutItsBody()
        {
            ReplayFile replay = (ReplayFile)InspectedFile.Open(FafReplay, null);

            IReadOnlyList<ModelMatch> matches = ModelNavigator.Select(replay, ModelPath.Parse("header.clients[0]"));

            Assert.AreEqual(1, matches.Count);
            Assert.IsFalse(replay.Body.IsLoaded);
            (_, string output, _) = Show(FafReplay, null);
            StringAssert.Contains(output, "body: (not read; read it with: show assets/replays/23225104.fafreplay body)");
        }

        [TestMethod]
        public void ReadsTheBodyWhenThePathGoesIntoIt()
        {
            ReplayFile replay = (ReplayFile)InspectedFile.Open(FafReplay, null);

            IReadOnlyList<ModelMatch> matches = ModelNavigator.Select(replay, ModelPath.Parse("body"));

            Assert.IsTrue(replay.Body.IsLoaded);
            Assert.IsInstanceOfType<FAForever.FileFormats.Replay.ReplayBody>(matches[0].Value);
        }

        [TestMethod]
        public void ReadsAReplayOfTheOriginalGame()
        {
            (int exitCode, string output, _) = Show(ScfaReplay, "header.mapPath");

            Assert.AreEqual(0, exitCode);
            Assert.AreEqual("header.mapPath: \"/maps/SCMP_026/SCMP_026.scmap\"", output.Trim());
        }

        [TestMethod]
        public void PicksFromWhatAFilterSelected()
        {
            ReplayFile replay = (ReplayFile)InspectedFile.Open(FafReplay, null);

            IReadOnlyList<ModelMatch> matches = ModelNavigator.Select(
                replay, ModelPath.Parse("body.userInput[type=IssueCommand][sourceId=1][0..2]"));

            Assert.AreEqual(3, matches.Count);
            foreach (ModelMatch match in matches)
            {
                FAForever.FileFormats.Replay.ReplayInput.IssueCommand command =
                    (FAForever.FileFormats.Replay.ReplayInput.IssueCommand)match.Value!;
                Assert.AreEqual(1, command.SourceId);
            }
        }

        [TestMethod]
        public void SelectsInEveryElementAfterAKey()
        {
            Scmap(out object map);

            IReadOnlyList<ModelMatch> matches = ModelNavigator.Select(map, ModelPath.Parse("water.waveTextures[*].texture"));

            Assert.AreEqual(4, matches.Count);
            Assert.AreEqual("water.waveTextures[3].texture", matches[3].Path.ToString());
        }

        [TestMethod]
        public void ShowsTheBonesOfAMesh()
        {
            (int exitCode, string output, _) = Show(Mesh, "bones[1].name");

            Assert.AreEqual(0, exitCode);
            Assert.AreEqual("bones[1].name: \"Engine\"", output.Trim());
        }

        [TestMethod]
        public void ShowsTheTablesOfAMapsLuaFiles()
        {
            (_, string name, _) = Show(Scenario, "ScenarioInfo.name");
            (_, string marker, _) = Show(Save, "Scenario.MasterChain._MASTERCHAIN_.Markers['Mass 139'].position");

            Assert.AreEqual("ScenarioInfo.name: \"HardFFA\"", name.Trim());
            Assert.AreEqual(
                "Scenario.MasterChain._MASTERCHAIN_.Markers['Mass 139'].position: {[1]: 168.5, [2]: 6.27, [3]: 221.5, type: \"VECTOR3\"}",
                marker.Trim());
        }

        [TestMethod]
        public void SelectsALuaListByItsKeysFromOne()
        {
            (int exitCode, string output, _) = Show(Blueprint, "UnitBlueprint.Weapon[1].DisplayName");

            Assert.AreEqual(0, exitCode);
            Assert.AreEqual("UnitBlueprint.Weapon[1].DisplayName: \"Kamikaze\"", output.Trim());
        }

        [TestMethod]
        public void ReadsAFileInAnArchiveByTheEndOfItsPath()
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

                (int listExitCode, string list, _) = Show(archive, "[*].name");
                (int exitCode, string output, _) = Show(archive + "!/hardffa.scmap", "heightmap.width");
                (int missingExitCode, _, string missing) = Show(archive + "!/other.scmap");

                Assert.AreEqual(0, listExitCode);
                StringAssert.Contains(list, "[1].name: \"HardFFA.v0001/HardFFA_scenario.lua\"");
                Assert.AreEqual(0, exitCode);
                Assert.AreEqual("heightmap.width: 256", output.Trim());
                Assert.AreEqual(1, missingExitCode);
                StringAssert.Contains(missing, "it holds HardFFA.v0001/HardFFA.scmap, HardFFA.v0001/HardFFA_scenario.lua");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void NamesTheFieldsThereAreWhenAFieldIsMissing()
        {
            (int exitCode, string output, string errors) = Show(HardFfa, "water.colour");

            Assert.AreEqual(1, exitCode);
            Assert.AreEqual("", output);
            StringAssert.StartsWith(errors, "'water' has no 'colour'; it has hasWater, elevation, ");
        }

        [TestMethod]
        public void ReportsAFileItCannotRead()
        {
            (int exitCode, _, string errors) = Show("assets/maps/HardFFA.v0001/missing.scmap");

            Assert.AreEqual(1, exitCode);
            StringAssert.StartsWith(errors, "There is no file ");
        }

        [TestMethod]
        [DataRow(HardFfa, null)]
        [DataRow(ThetaPassage, null)]
        [DataRow(FafReplay, null)]
        [DataRow(FafReplay, "body.userInput[0..50]")]
        [DataRow(ScfaReplay, "body")]
        [DataRow(Mesh, null)]
        [DataRow(Blueprint, null)]
        [DataRow(Save, null)]
        [DataRow(Scenario, null)]
        public void WritesValidJson(string file, string? path)
        {
            (int exitCode, string output, _) = Show(file, path, "--json", "--all");

            Assert.AreEqual(0, exitCode);
            using JsonDocument document = JsonDocument.Parse(output);
            Assert.IsTrue(document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array);
        }

        [TestMethod]
        public void WritesWhatTheLimitsLeaveOutAsDollarKeys()
        {
            (_, string output, _) = Show(HardFfa, null, "--json");

            using JsonDocument document = JsonDocument.Parse(output);
            JsonElement root = document.RootElement;
            Assert.AreEqual(66049, root.GetProperty("heightmap").GetProperty("samples").GetProperty("$elements").GetInt32());
            Assert.IsTrue(root.GetProperty("preview").GetProperty("$bytes").GetInt32() > 0);
        }

        private static void Scmap(out object map) => map = InspectedFile.Open(HardFfa, null);
    }
}
