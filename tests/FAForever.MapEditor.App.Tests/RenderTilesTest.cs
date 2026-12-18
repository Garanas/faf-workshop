using System.Numerics;
using FAForever.MapEditor.App.Rendering.Gpu;
using FAForever.MapEditor.App.Rendering.Snapshots;

namespace FAForever.MapEditor.App.Tests
{
    [TestClass]
    public sealed class RenderTilesTest
    {
        [TestMethod]
        [DataRow(16384, 10923, 2048)]
        [DataRow(4096, 4096, 1024)]
        [DataRow(1000, 700, 256)]
        [DataRow(5, 3, 2)]
        public void TheTilesCoverThePictureOnceWithoutGapsOrOverlap(int width, int height, int tileSize)
        {
            TileLayout layout = new TileLayout(width, height, tileSize);
            long area = 0;
            bool[,]? seen = width * (long)height <= 2_000_000 ? new bool[width, height] : null;

            for (int i = 0; i < layout.Count; i++)
            {
                Tile tile = layout[i];
                area += (long)tile.Width * tile.Height;
                Assert.IsTrue(tile.Width <= tileSize && tile.Height <= tileSize);
                Assert.IsTrue(tile.X + tile.Width <= width && tile.Y + tile.Height <= height);
                if (seen is not null)
                {
                    for (int y = tile.Y; y < tile.Y + tile.Height; y++)
                    {
                        for (int x = tile.X; x < tile.X + tile.Width; x++)
                        {
                            Assert.IsFalse(seen[x, y], $"pixel {x},{y} lies in two tiles");
                            seen[x, y] = true;
                        }
                    }
                }
            }

            Assert.AreEqual((long)width * height, area);
        }

        [TestMethod]
        public void TheTilesGoAlongEachRowFromTheTop()
        {
            TileLayout layout = new TileLayout(5000, 3000, 2048);

            Assert.AreEqual((3, 2), (layout.Columns, layout.Rows));
            Assert.AreEqual(new Tile(0, 0, 0, 0, 2048, 2048), layout[0]);
            Assert.AreEqual(new Tile(2, 0, 4096, 0, 904, 2048), layout[2]);
            Assert.AreEqual(new Tile(0, 1, 0, 2048, 2048, 952), layout[3]);
        }

        [TestMethod]
        public void TheTileSizeFitsWhatTheCardAllowsForTheSupersampledFramebuffer()
        {
            Assert.AreEqual(2048, TileLayout.FitTileSize(2048, 2, 8192));
            Assert.AreEqual(1024, TileLayout.FitTileSize(2048, 2, 2048));
            Assert.AreEqual(4096, TileLayout.FitTileSize(4096, 1, 16384));
        }

        [TestMethod]
        [DataRow(60f, 1.5f, 90f)]
        [DataRow(30f, 2f, 40f)]
        [DataRow(75f, 1f, 90f)]
        public void EveryTilesProjectionPutsAPointWhereTheWholePicturesDoes(float fieldOfView, float aspect, float pitch)
        {
            EditorCamera camera = new EditorCamera((_, _, _) => 0, (_, _) => 0);
            const int width = 1500;
            const int height = 1000;
            Matrix4x4 whole = camera.ViewProjectionFor(500, 600, 800, 30, pitch, fieldOfView, aspect);
            TileLayout layout = new TileLayout(width, height, 400);

            for (int i = 0; i < layout.Count; i++)
            {
                Tile tile = layout[i];
                Matrix4x4 part = camera.ViewProjectionFor(500, 600, 800, 30, pitch, fieldOfView, aspect, tile.Window(width, height));
                foreach (Vector3 place in new[] { new Vector3(500, 0, 600), new Vector3(560, 3, 640), new Vector3(430, 20, 590), new Vector3(520, 0, 700) })
                {
                    Vector4 full = Vector4.Transform(new Vector4(place, 1), whole);
                    Vector4 inTile = Vector4.Transform(new Vector4(place, 1), part);
                    // the picture's pixel the point falls in, from the whole frustum and from the tile's
                    float pixelX = (full.X / full.W * 0.5f + 0.5f) * width;
                    float pixelY = (0.5f - full.Y / full.W * 0.5f) * height;
                    float tileX = tile.X + (inTile.X / inTile.W * 0.5f + 0.5f) * tile.Width;
                    float tileY = tile.Y + (0.5f - inTile.Y / inTile.W * 0.5f) * tile.Height;

                    Assert.AreEqual(pixelX, tileX, 0.05f, $"x in tile {i}");
                    Assert.AreEqual(pixelY, tileY, 0.05f, $"y in tile {i}");
                    Assert.AreEqual(full.Z / full.W, inTile.Z / inTile.W, 1e-4f, "the depth is the whole picture's");
                    Assert.AreEqual(full.W, inTile.W, 1e-3f, "the depth in the view, which the decals fade by, is the whole picture's");
                }
            }
        }

        [TestMethod]
        public void TheEdgesOfNeighbouringTilesMeetOnTheSameRay()
        {
            EditorCamera camera = new EditorCamera((_, _, _) => 0, (_, _) => 0);
            Matrix4x4 left = camera.ViewProjectionFor(0, 0, 500, 0, 50, 45, 2, new FrustumWindow(0, 0, 0.4f, 1));
            Matrix4x4 right = camera.ViewProjectionFor(0, 0, 500, 0, 50, 45, 2, new FrustumWindow(0.4f, 0, 1, 1));
            Matrix4x4.Invert(left, out Matrix4x4 inverseLeft);
            Matrix4x4.Invert(right, out Matrix4x4 inverseRight);

            // the left tile's right edge and the right tile's left edge are one plane through the eye
            Vector4 a = Vector4.Transform(new Vector4(1, 0, -1, 1), inverseLeft);
            Vector4 b = Vector4.Transform(new Vector4(-1, 0, -1, 1), inverseRight);

            Assert.AreEqual(a.X / a.W, b.X / b.W, 0.05f);
            Assert.AreEqual(a.Z / a.W, b.Z / b.W, 0.05f);
        }

        [TestMethod]
        public void AWiderFieldOfViewSeesMoreOfTheGround()
        {
            EditorCamera camera = new EditorCamera((_, _, _) => 0, (_, _) => 0);
            Matrix4x4 narrow = camera.ViewProjectionFor(0, 0, 500, 0, 90, 30, 1);
            Matrix4x4 wide = camera.ViewProjectionFor(0, 0, 500, 0, 90, 90, 1);

            float Spread(Matrix4x4 matrix)
            {
                Vector4 clip = Vector4.Transform(new Vector4(100, 0, 0, 1), matrix);
                return Math.Abs(clip.X / clip.W);
            }

            Assert.IsTrue(Spread(narrow) > Spread(wide) * 2);
        }

        [TestMethod]
        public void ARequestsSizeFollowsItsAspect()
        {
            RenderRequest landscape = new RenderRequest(0, 0, 100, 0, 45, 60, 1.5f, 4096);
            RenderRequest portrait = landscape with { Aspect = 2f / 3, LongSide = 3000 };

            Assert.AreEqual((4096, 2731), (landscape.Width, landscape.Height));
            Assert.AreEqual((2000, 3000), (portrait.Width, portrait.Height));
            Assert.IsNull(landscape.Problem());
            Assert.IsNotNull((landscape with { LongSide = 20000 }).Problem());
        }
    }
}
