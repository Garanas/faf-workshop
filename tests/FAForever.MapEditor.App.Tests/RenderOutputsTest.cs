using FAForever.MapEditor.App.Rendering.Snapshots;
using ImageMagick;

namespace FAForever.MapEditor.App.Tests
{
    [TestClass]
    public sealed class RenderOutputsTest
    {
        private static string Scratch([System.Runtime.CompilerServices.CallerMemberName] string name = "") =>
            Path.Combine(Path.GetTempPath(), "faf-render-tests", name);

        private static bool ContainsChunk(byte[] png, string type) => IndexOfChunk(png, type) >= 0;

        private static int IndexOfChunk(byte[] png, string type)
        {
            byte[] name = System.Text.Encoding.ASCII.GetBytes(type);
            int at = 8;
            while (at + 8 <= png.Length)
            {
                int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
                if (png.AsSpan(at + 4, 4).SequenceEqual(name))
                {
                    return at + 8;
                }
                at += 12 + length;
            }
            return -1;
        }

        private static int PhysicalPixelsPerMetre(byte[] png) =>
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(IndexOfChunk(png, "pHYs")));

        private static byte[] Picture(int width, int height, bool transparentCorner = false)
        {
            byte[] rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;
                    rgba[at] = (byte)(x * 7 + y);
                    rgba[at + 1] = (byte)(y * 5 + x / 3);
                    rgba[at + 2] = (byte)((x ^ y) * 3);
                    rgba[at + 3] = transparentCorner && x < width / 4 && y < height / 4 ? (byte)0 : (byte)255;
                }
            }
            return rgba;
        }

        [TestMethod]
        public void APngWrittenInStripsReadsBackWithEveryPixelAndTheStatedResolution()
        {
            const int width = 301;
            const int height = 177;
            byte[] rgba = Picture(width, height);
            using MemoryStream file = new MemoryStream();
            using (PngStreamWriter writer = new PngStreamWriter(file, width, height, alpha: false, leaveOpen: true))
            {
                int stride = width * 4;
                writer.WriteRows(rgba.AsSpan(0, 50 * stride));
                writer.WriteRows(rgba.AsSpan(50 * stride, 127 * stride));
                writer.Finish();
            }
            byte[] png = file.ToArray();

            using MagickImage read = new MagickImage(png);
            Assert.AreEqual(((uint)width, (uint)height), (read.Width, read.Height));
            Assert.AreEqual(118.11, read.Density.X, 0.05);
            Assert.AreEqual(DensityUnit.PixelsPerCentimeter, read.Density.Units);
            Assert.IsFalse(read.HasAlpha);
            read.Depth = 8;
            byte[] back = read.ToByteArray(MagickFormat.Rgba);
            for (int i = 0; i < width * height; i++)
            {
                Assert.AreEqual(rgba[i * 4], back[i * 4], $"red of pixel {i}");
                Assert.AreEqual(rgba[i * 4 + 1], back[i * 4 + 1], $"green of pixel {i}");
                Assert.AreEqual(rgba[i * 4 + 2], back[i * 4 + 2], $"blue of pixel {i}");
            }
            Assert.IsTrue(ContainsChunk(png, "sRGB"), "the sRGB chunk");
            Assert.IsTrue(ContainsChunk(png, "pHYs"), "the pHYs chunk");
            Assert.AreEqual(11811, PhysicalPixelsPerMetre(png));
        }

        [TestMethod]
        public void APngWithAlphaKeepsTheTransparentPixels()
        {
            const int width = 64;
            const int height = 40;
            byte[] rgba = Picture(width, height, transparentCorner: true);
            using MemoryStream file = new MemoryStream();
            using (PngStreamWriter writer = new PngStreamWriter(file, width, height, alpha: true, leaveOpen: true))
            {
                writer.WriteRows(rgba);
                writer.Finish();
            }

            using MagickImage read = new MagickImage(file.ToArray());
            Assert.IsTrue(read.HasAlpha);
            read.Depth = 8;
            byte[] back = read.ToByteArray(MagickFormat.Rgba);
            CollectionAssert.AreEqual(rgba, back);
        }

        [TestMethod]
        public void FinishingBeforeTheLastRowIsAnError()
        {
            using PngStreamWriter writer = new PngStreamWriter(new MemoryStream(), 4, 4, alpha: false, leaveOpen: true);
            writer.WriteRows(new byte[4 * 4 * 2]);

            Assert.ThrowsException<InvalidOperationException>(writer.Finish);
        }

        [TestMethod]
        [DataRow(16384, 10923, "16384x10923 8192x5461 4096x2730 2048x1365 1024x682")]
        [DataRow(2048, 2048, "2048x2048 1024x1024")]
        [DataRow(1024, 683, "1024x683")]
        [DataRow(1500, 1000, "1500x1000")]
        [DataRow(4096, 1000, "4096x1000 2048x500 1024x250")]
        public void EveryHalvingBelowTheLargestSizeIsMadeDownToOneThousandAndTwentyFour(int width, int height, string expected)
        {
            string sizes = string.Join(' ', RenderSizes.Of(width, height).Select(size => $"{size.Width}x{size.Height}"));

            Assert.AreEqual(expected, sizes);
        }

        [TestMethod]
        [DataRow(16384, 10923, "8192x5461 4096x2730 2048x1365 1024x682")]
        [DataRow(8192, 4096, "8192x4096 4096x2048 2048x1024 1024x512")]
        [DataRow(4096, 2731, "4096x2731 2048x1365 1024x682")]
        [DataRow(1024, 683, "1024x683")]
        [DataRow(1000, 600, "")]
        public void EverySizeFromOneThousandAndTwentyFourToEightThousandOneHundredAndNinetyTwoHasAWebP(int width, int height, string expected)
        {
            string sizes = string.Join(' ', RenderSizes.WebOf(width, height).Select(size => $"{size.Width}x{size.Height}"));

            Assert.AreEqual(expected, sizes);
        }

        [TestMethod]
        public void FilesAreNamedAfterTheStemAndTheLongSide()
        {
            Assert.AreEqual("d/view-16384.png", RenderSizes.FileName("d/view", 16384, 10923, print: true));
            Assert.AreEqual("d/view-8192.webp", RenderSizes.FileName("d/view", 8192, 5461, print: false));
            Assert.AreEqual("d/view-2000.webp", RenderSizes.FileName("d/view", 1200, 2000, print: false));
            Assert.AreEqual("d/view", RenderSizes.StemOf("d/view.PNG"));
            Assert.AreEqual("d/view", RenderSizes.StemOf("d/view"));
        }

        [TestMethod]
        public void HalvingAveragesTwoByTwoPixelsAndWeighsColoursByAlpha()
        {
            byte[] upper = [10, 20, 30, 255, 30, 40, 50, 255, 200, 0, 0, 255, 0, 0, 0, 0];
            byte[] lower = [20, 30, 40, 255, 40, 50, 60, 255, 100, 0, 0, 255, 0, 0, 0, 0];
            byte[] half = new byte[8];

            RenderSink.HalveInto(upper, lower, half);

            CollectionAssert.AreEqual(new byte[] { 25, 35, 45, 255 }, half[..4]);
            // two opaque pixels and two transparent ones: the transparent ones add no black
            CollectionAssert.AreEqual(new byte[] { 150, 0, 0, 128 }, half[4..]);
        }

        [TestMethod]
        public void ASinkWritesThePngAndEveryWebPFromTheSameRows()
        {
            string stem = Path.Combine(Scratch(), "view");
            if (Directory.Exists(Scratch()))
            {
                Directory.Delete(Scratch(), true);
            }
            const int width = 2050;
            const int height = 2050;
            byte[] rgba = Picture(width, height, transparentCorner: true);
            using RenderSink sink = new RenderSink(stem, width, height, alpha: true);

            // tile rows of an odd height, as the last row of tiles may be
            for (int at = 0; at < height; at += 700)
            {
                int rows = Math.Min(700, height - at);
                sink.AddRows(rgba.AsSpan(at * width * 4, rows * width * 4));
            }
            IReadOnlyList<RenderFile> files = sink.Complete();

            CollectionAssert.AreEqual(
                new[] { "png:2050x2050", "webp:2050x2050", "webp:1025x1025" },
                files.Select(file => $"{file.Format}:{file.Width}x{file.Height}").ToArray());
            Assert.IsTrue(files.All(file => File.Exists(file.Path) && file.Bytes > 0));
            Assert.IsTrue(files[0].Path.EndsWith("view-2050.png"));
            using MagickImage png = new MagickImage(files[0].Path);
            using MagickImage full = new MagickImage(files[1].Path);
            using MagickImage web = new MagickImage(files[2].Path);
            Assert.AreEqual((2050u, 2050u), (png.Width, png.Height));
            Assert.AreEqual((2050u, 2050u), (full.Width, full.Height), "the largest size has a WebP too");
            Assert.AreEqual((1025u, 1025u), (web.Width, web.Height));
            Assert.IsTrue(web.HasAlpha);
            using IPixelCollection<ushort> pixels = web.GetPixels();
            Assert.AreEqual(0, pixels.GetPixel(10, 10).ToColor()!.A, "the transparent corner stays transparent");
            Assert.AreEqual(255, pixels.GetPixel(900, 900).ToColor()!.A / 257);
        }
    }

}
