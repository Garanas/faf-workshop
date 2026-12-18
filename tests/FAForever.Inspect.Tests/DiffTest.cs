using System.Buffers.Binary;
using System.Text.Json;

namespace FAForever.Inspect.Tests
{
    [TestClass]
    public class DiffTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001/HardFFA.scmap";
        private const string ThetaPassage = "assets/maps/theta_passage_-_faf_version.v0001/theta_passage_-_faf_version.scmap";
        private const string ScfaReplay = "assets/replays/22338092.scfareplay";
        private const string Mesh = "assets/meshes/xsa0402_lod1.scm";

        /// <summary>Where Theta Passage keeps <c>lighting.bloom</c>, a float of 0.08.</summary>
        private const int BloomOffset = 0x60590;

        /// <summary>Where Theta Passage keeps <c>heightmap.samples[0]</c>.</summary>
        private const int FirstSampleOffset = 0x400b2;

        private static (int ExitCode, string Output, string Errors) Diff(
            string a, string b, string? path = null, bool layout = false, double tolerance = 0, bool json = false)
        {
            DiffOptions options = new DiffOptions
            {
                A = a,
                B = b,
                Path = path,
                Layout = layout,
                Tolerance = tolerance,
                Json = json,
                Items = 30,
            };
            StringWriter output = new StringWriter();
            StringWriter errors = new StringWriter();
            int exitCode = DiffCommand.Run(options, output, errors);
            return (exitCode, output.ToString(), errors.ToString());
        }

        /// <summary>
        /// Writes a copy of Theta Passage with the bloom set to <paramref name="bloom"/> and the first
        /// <paramref name="samplesRaised"/> heights raised by one.
        /// </summary>
        private static string EditedTheta(string folder, float bloom, int samplesRaised)
        {
            byte[] bytes = File.ReadAllBytes(ThetaPassage);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(BloomOffset), bloom);
            for (int i = 0; i < samplesRaised; i++)
            {
                Span<byte> sample = bytes.AsSpan(FirstSampleOffset + i * 2, 2);
                BinaryPrimitives.WriteUInt16LittleEndian(sample, (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(sample) + 1));
            }
            string path = Path.Combine(folder, "edited.scmap");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static string NewFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "faf-inspect-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [TestMethod]
        [DataRow(ThetaPassage)]
        [DataRow(Mesh)]
        [DataRow(ScfaReplay)]
        public void FindsNoDifferenceBetweenAFileAndItself(string file)
        {
            (int exitCode, string output, _) = Diff(file, file);
            (int layoutExitCode, string layout, _) = Diff(file, file, layout: true);

            Assert.AreEqual(0, exitCode);
            StringAssert.StartsWith(output, "No differences");
            Assert.AreEqual(0, layoutExitCode);
            StringAssert.StartsWith(layout, "No differences");
        }

        [TestMethod]
        public void NamesTheFieldsThatChanged()
        {
            string folder = NewFolder();
            try
            {
                string edited = EditedTheta(folder, 0.25f, 1);

                (int exitCode, string output, _) = Diff(ThetaPassage, edited);

                Assert.AreEqual(0, exitCode);
                StringAssert.Contains(output, "2 differences between");
                StringAssert.Contains(output, "  heightmap.samples[0]: 766 → 767");
                StringAssert.Contains(output, "  lighting.bloom: 0.08 → 0.25");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void SummarisesManyDifferingNumbers()
        {
            string folder = NewFolder();
            try
            {
                string edited = EditedTheta(folder, 0.08f, 100);

                (_, string output, _) = Diff(ThetaPassage, edited, "heightmap");

                StringAssert.Contains(output, "heightmap.samples: 100 of 66,049 elements differ, by at most 1: [0] 766 → 767");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void IgnoresDifferencesWithinTheTolerance()
        {
            string folder = NewFolder();
            try
            {
                string edited = EditedTheta(folder, 0.0800001f, 0);

                (_, string exact, _) = Diff(ThetaPassage, edited);
                (_, string tolerant, _) = Diff(ThetaPassage, edited, tolerance: 1e-6);

                StringAssert.Contains(exact, "lighting.bloom");
                StringAssert.StartsWith(tolerant, "No differences");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void ComparesTheBytesOfEachPartWithLayout()
        {
            string folder = NewFolder();
            try
            {
                string edited = EditedTheta(folder, 0.25f, 0);

                (int exitCode, string output, _) = Diff(ThetaPassage, edited, layout: true);

                Assert.AreEqual(0, exitCode);
                StringAssert.Contains(output, "1 difference between");
                StringAssert.Contains(output, "  lighting.bloom: 4 bytes at 0x00060590, from byte 0: 0ad7a33d → 0000803e");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void NarrowsToAPathAndReportsWhatOnlyOneSideHas()
        {
            (int exitCode, string output, _) = Diff(ThetaPassage, HardFfa, "skybox");
            (_, string lighting, _) = Diff(ThetaPassage, HardFfa, "lighting", json: true);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "skybox: ");
            StringAssert.Contains(output, "→ null");
            using JsonDocument json = JsonDocument.Parse(lighting);
            Assert.AreEqual(8, json.RootElement.GetProperty("count").GetInt32());
            JsonElement first = json.RootElement.GetProperty("differences")[0];
            Assert.AreEqual("lighting.lightingMultiplier", first.GetProperty("path").GetString());
            Assert.AreEqual("changed", first.GetProperty("change").GetString());
            Assert.AreEqual("1.36", first.GetProperty("a").GetString());
            Assert.AreEqual("1", first.GetProperty("b").GetString());
        }

        [TestMethod]
        public void FindsOnlyTheMetadataBetweenTheTwoFormsOfAReplay()
        {
            (int exitCode, string output, _) = Diff("assets/replays/22338092.fafreplay", ScfaReplay);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output, "1 difference between");
            StringAssert.Contains(output, "  metadata: ");
        }

        [TestMethod]
        public void ReportsAMissingFile()
        {
            (int exitCode, _, string errors) = Diff(ThetaPassage, "assets/maps/missing.scmap");

            Assert.AreEqual(1, exitCode);
            Assert.IsTrue(errors.Length > 0);
        }
    }
}
