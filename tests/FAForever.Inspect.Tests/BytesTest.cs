using System.Text.Json;

namespace FAForever.Inspect.Tests
{
    /// <summary>
    /// The verbs that work on a file's bytes: <c>hex</c>, <c>find</c> and <c>extract</c>.
    /// </summary>
    [TestClass]
    public class BytesTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001/HardFFA.scmap";
        private const string ThetaPassage = "assets/maps/theta_passage_-_faf_version.v0001/theta_passage_-_faf_version.scmap";
        private const string FafReplay = "assets/replays/23225104.fafreplay";
        private const string Mesh = "assets/meshes/xsa0402_lod1.scm";
        private const string Save = "assets/maps/HardFFA.v0001/HardFFA_save.lua";

        private static (int ExitCode, string Output, string Errors) Hex(string file, string target, long bytes = 256, string? space = null, bool json = false)
        {
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            int exitCode = HexCommand.Run(new HexOptions { File = file, Target = target, Bytes = bytes, Space = space, Json = json }, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        private static (int ExitCode, string Output, string Errors) Find(FindOptions options)
        {
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            options.Items = options.Items == 0 ? 20 : options.Items;
            int exitCode = FindCommand.Run(options, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        private static (int ExitCode, string Output, string Errors) Extract(string file, string? path, string target, ExtractForm form = ExtractForm.Auto)
        {
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            int exitCode = ExtractCommand.Run(new ExtractOptions { File = file, Path = path, Output = target, As = form }, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        private static string NewFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "faf-inspect-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [TestMethod]
        public void DumpsAPartWithEachFieldOnItsOwnLine()
        {
            (int exitCode, string output, _) = Hex(ThetaPassage, "lighting");

            Assert.AreEqual(0, exitCode);
            string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.AreEqual("lighting (0x0006054c, 92 bytes):", lines[0]);
            Assert.AreEqual(11, lines.Length, "a title and ten fields, each on one line");
            StringAssert.StartsWith(lines[1], "0x0006054c  7b 14 ae 3f");
            StringAssert.EndsWith(lines[1], "lightingMultiplier");
            StringAssert.EndsWith(lines[10], "fogEnd");
        }

        [TestMethod]
        public void DumpsAnOffsetAndNamesTheFieldsItCrosses()
        {
            (int exitCode, string output, _) = Hex(ThetaPassage, "0x60552:20");

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "0x00060552  95 3e 81 d8");
            StringAssert.Contains(output, "lighting.sunDirection");
            StringAssert.Contains(output, "lighting.sunAmbience");
        }

        [TestMethod]
        public void StopsAtTheLimitAndSaysHowToGoOn()
        {
            (int exitCode, string output, _) = Hex(HardFfa, "preview", bytes: 32);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "size");
            StringAssert.Contains(output, "DDS |");
            StringAssert.Contains(output, "more bytes: hex assets/maps/HardFFA.v0001/HardFFA.scmap 0x00000042:");
        }

        [TestMethod]
        public void DumpsTheDecompressedStreamOfAReplayOrItsFile()
        {
            (int streamExitCode, string stream, _) = Hex(FafReplay, "body[0]");
            (int fileExitCode, string file, _) = Hex(FafReplay, "0:8", space: "file");

            Assert.AreEqual(0, streamExitCode);
            StringAssert.Contains(stream, "0x000014b5  01 04 00 00");
            StringAssert.Contains(stream, "SetCommandSource 0");
            Assert.AreEqual(0, fileExitCode);
            StringAssert.Contains(file, "{\"");
            StringAssert.Contains(file, "file.metadata");
        }

        [TestMethod]
        public void WritesTheHexOfEachFieldAsJson()
        {
            (int exitCode, string output, _) = Hex(Mesh, "header", json: true);

            Assert.AreEqual(0, exitCode);
            using JsonDocument json = JsonDocument.Parse(output);
            JsonElement parts = json.RootElement[0].GetProperty("parts");
            Assert.AreEqual("header.magic", parts[0].GetProperty("path").GetString());
            Assert.AreEqual("4d4f444c", parts[0].GetProperty("hex").GetString());
            Assert.AreEqual(12, parts.GetArrayLength());
        }

        [TestMethod]
        public void FindsTextAndNamesTheField()
        {
            (int exitCode, string output, _) = Find(new FindOptions { File = ThetaPassage, Text = "CIRRUS", IgnoreCase = true });

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "1 place of \"CIRRUS\":");
            StringAssert.Contains(output, "0x000d4253  utf-8    skybox.cirrusTexture +22");
        }

        [TestMethod]
        public void FindsANumberAsTheFileWritesIt()
        {
            (_, string floats, _) = Find(new FindOptions { File = ThetaPassage, Float = "17.5" });
            (_, string integers, _) = Find(new FindOptions { File = HardFfa, Int = "256", In = "heightmap" });

            StringAssert.Contains(floats, "water.elevation +0");
            StringAssert.Contains(integers, "2 places of int 256:");
            StringAssert.Contains(integers, "heightmap.width +0");
            StringAssert.Contains(integers, "heightmap.height +0");
        }

        [TestMethod]
        public void FindsInTheStreamOfAReplay()
        {
            (int exitCode, string output, _) = Find(new FindOptions { File = FafReplay, Int = "3", In = "header", Json = true });

            Assert.AreEqual(0, exitCode);
            using JsonDocument json = JsonDocument.Parse(output);
            JsonElement first = json.RootElement.GetProperty("places")[0];
            Assert.AreEqual("stream", first.GetProperty("space").GetString());
            StringAssert.StartsWith(first.GetProperty("path").GetString(), "stream.header.clients[");
        }

        [TestMethod]
        public void FindsInTextFilesAndRefusesTwoValues()
        {
            (int exitCode, string output, _) = Find(new FindOptions { File = Save, Text = "MASTERCHAIN" });
            (int bothExitCode, _, string errors) = Find(new FindOptions { File = Save, Text = "a", Int = "1" });

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "text +");
            Assert.AreEqual(1, bothExitCode);
            StringAssert.Contains(errors, "Give one thing to find");
        }

        [TestMethod]
        public void ExtractsTheImageOfAnEmbeddedFile()
        {
            string folder = NewFolder();
            try
            {
                string target = Path.Combine(folder, "preview.dds");

                (int exitCode, string output, _) = Extract(HardFfa, "preview", target);

                Assert.AreEqual(0, exitCode);
                StringAssert.Contains(output, "Wrote preview.file");
                byte[] image = File.ReadAllBytes(target);
                CollectionAssert.AreEqual("DDS "u8.ToArray(), image[..4]);
                Assert.AreEqual(262_272, image.Length);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void ExtractsTheHeightmapAndTheTerrainTypesAsPictures()
        {
            string folder = NewFolder();
            try
            {
                string heights = Path.Combine(folder, "heights.pgm");
                string types = Path.Combine(folder, "types.pgm");

                (int heightsExitCode, _, _) = Extract(HardFfa, "heightmap", heights);
                (int typesExitCode, _, _) = Extract(HardFfa, "terrainTypes", types);
                (int wrongExitCode, _, string wrong) = Extract(HardFfa, "lighting", Path.Combine(folder, "x.pgm"));

                Assert.AreEqual(0, heightsExitCode);
                byte[] picture = File.ReadAllBytes(heights);
                CollectionAssert.AreEqual("P5\n257 257\n65535\n"u8.ToArray(), picture[..17]);
                Assert.AreEqual(17 + 257 * 257 * 2, picture.Length);
                Assert.AreEqual(0, typesExitCode);
                Assert.AreEqual(15 + 256 * 256, File.ReadAllBytes(types).Length);
                Assert.AreEqual(1, wrongExitCode);
                StringAssert.Contains(wrong, "is not a grid");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void ExtractsTheStreamOfAReplayAsAReadableReplay()
        {
            string folder = NewFolder();
            try
            {
                string target = Path.Combine(folder, "23225104.scfareplay");

                (int exitCode, _, _) = Extract(FafReplay, "stream", target);
                StringWriter shown = new StringWriter();
                Program.Show(new ShowOptions { File = target, Path = "header.seed", Depth = 2, Items = 20 }, shown, new StringWriter());

                Assert.AreEqual(0, exitCode);
                Assert.AreEqual("header.seed: 79993303", shown.ToString().Trim());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void RefusesAPathThatSelectsSeveralParts()
        {
            (int exitCode, _, string errors) = Extract(ThetaPassage, "props[0..1]", Path.Combine(Path.GetTempPath(), "unused"));

            Assert.AreEqual(1, exitCode);
            StringAssert.Contains(errors, "selects 2 parts; extract writes one");
        }
    }
}
