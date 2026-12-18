using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.Cli.Tests
{
    /// <summary>
    /// The comparison of <c>faf-map dev compare-probe</c> and the assets of <c>dev probe-fixture</c> it runs on in CI.
    /// </summary>
    [TestClass]
    public sealed class ProbeCompareTest
    {
        private static RgbaImage Solid(int size, byte red, byte alpha = 255)
        {
            byte[] pixels = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
            {
                pixels[i * 4] = red;
                pixels[i * 4 + 3] = alpha;
            }
            return new RgbaImage(size, size, pixels);
        }

        [TestMethod]
        public void TheMeanDifferenceIsPerChannel()
        {
            (double red, double green, double blue, int pixels) =
                ProbeCompareCommand.Difference(Solid(16, 100), Solid(16, 110), erode: 0);

            Assert.AreEqual(10, red, 1e-9);
            Assert.AreEqual(0, green, 1e-9);
            Assert.AreEqual(0, blue, 1e-9);
            Assert.AreEqual(256, pixels);
        }

        [TestMethod]
        public void OnlyPixelsOpaqueInBothAndAwayFromTheEdgeCount()
        {
            RgbaImage first = Solid(16, 0);
            RgbaImage second = Solid(16, 200);
            // a hole in the second picture: the pixels around it are an edge and stay out, however different
            second.Pixels[(8 * 16 + 8) * 4 + 3] = 0;

            (double red, _, _, int pixels) = ProbeCompareCommand.Difference(first, second, erode: 2);

            // the 12 by 12 pixels inside the border of 2, less the 5 by 5 around the hole
            Assert.AreEqual(12 * 12 - 25, pixels);
            Assert.AreEqual(200, red, 1e-9);
        }

        [TestMethod]
        public void PicturesWithoutACommonModelHaveNoPixelsToCompare()
        {
            (_, _, _, int pixels) = ProbeCompareCommand.Difference(Solid(8, 0, alpha: 0), Solid(8, 0), erode: 2);

            Assert.AreEqual(0, pixels);
        }

        [TestMethod]
        public void TheFixtureIsAWorkspaceWhoseModelsTheCatalogFinds()
        {
            string meshes = FindMeshes();
            string assets = Path.Combine(Path.GetTempPath(), "probe-fixture-" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.AreEqual(0, ProbeFixtureCommand.Run(assets, meshes));

                AssetCatalog catalog = AssetCatalog.Load(assets);
                foreach (string id in new[] { "uel0401", "ual0101", "url0302", "xsl0001" })
                {
                    Assert.IsTrue(File.Exists(Path.Combine(assets, "units", id, $"{id}_lod0.glb")), id);
                    Assert.IsTrue(File.Exists(Path.Combine(assets, "units", id, $"{id}_specteam.png")), id);
                }
                Assert.AreEqual(4, catalog.Entries.Count(e => e.Kind == AssetKind.Unit && e.Model is not null), "the units with a model");
                Assert.AreEqual(3, catalog.Entries.Count(e => e.Kind == AssetKind.Prop && e.Model is not null), "the props with a model");
            }
            finally
            {
                Directory.Delete(assets, recursive: true);
            }
        }

        private static string FindMeshes([System.Runtime.CompilerServices.CallerFilePath] string source = "")
        {
            for (DirectoryInfo? folder = new DirectoryInfo(Path.GetDirectoryName(source)!); folder is not null; folder = folder.Parent)
            {
                string candidate = Path.Combine(folder.FullName, "tests", "FAForever.FileFormats.Mesh.Tests", "assets", "meshes");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
            throw new DirectoryNotFoundException("The Mesh tests' meshes folder is not above this source file");
        }
    }
}
