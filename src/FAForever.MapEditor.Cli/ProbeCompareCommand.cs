using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.Project.Workspaces;
using ImageMagick;

namespace FAForever.MapEditor.Cli
{
    /// <summary>
    /// <c>faf-map dev compare-probe</c>: draws each blueprint with a running editor's 3D view (automation's
    /// <c>3d.probe</c>) and with <see cref="MeshPreview"/> from the same level's files, and says how far the two
    /// pictures differ, so the 3D view's model shading can be checked against the preview's.
    /// </summary>
    public static class ProbeCompareCommand
    {
        /// <summary>
        /// How many pixels the opaque area is eroded by before comparing: a silhouette's edge is covered
        /// differently by the two renderers, and only the shading is of interest.
        /// </summary>
        public const int ErodePixels = 2;

        /// <summary>
        /// The least alpha, 0 to 255, at which a pixel of either picture counts as covered.
        /// </summary>
        public const int OpaqueAlpha = 250;

        /// <summary>
        /// The mean absolute difference per colour channel, 0 to 255, over the pixels that are opaque in both
        /// pictures and have only opaque pixels within <paramref name="erode"/> pixels of them in both.
        /// </summary>
        /// <returns>The three means and how many pixels counted; the means are 0 when none did.</returns>
        public static (double Red, double Green, double Blue, int Pixels) Difference(
            RgbaImage first, RgbaImage second, int erode, byte[]? differenceOut = null)
        {
            int width = first.Width;
            int height = first.Height;
            bool[] opaque = new bool[width * height];
            for (int i = 0; i < opaque.Length; i++)
            {
                opaque[i] = first.Pixels[i * 4 + 3] >= OpaqueAlpha && second.Pixels[i * 4 + 3] >= OpaqueAlpha;
            }
            double[] sums = new double[3];
            int counted = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    bool inside = opaque[index];
                    for (int dy = -erode; dy <= erode && inside; dy++)
                    {
                        for (int dx = -erode; dx <= erode && inside; dx++)
                        {
                            int nx = x + dx;
                            int ny = y + dy;
                            inside = nx >= 0 && ny >= 0 && nx < width && ny < height && opaque[ny * width + nx];
                        }
                    }
                    if (differenceOut is not null)
                    {
                        differenceOut[index * 4 + 3] = 255;
                    }
                    if (!inside)
                    {
                        continue;
                    }
                    counted++;
                    for (int channel = 0; channel < 3; channel++)
                    {
                        int difference = Math.Abs(first.Pixels[index * 4 + channel] - second.Pixels[index * 4 + channel]);
                        sums[channel] += difference;
                        if (differenceOut is not null)
                        {
                            // amplified four times so that a small difference shows
                            differenceOut[index * 4 + channel] = (byte)Math.Min(255, difference * 4);
                        }
                    }
                }
            }
            return counted == 0 ? (0, 0, 0, 0) : (sums[0] / counted, sums[1] / counted, sums[2] / counted, counted);
        }

        /// <param name="blueprints">Blueprint ids or paths, each optionally followed by <c>:lod</c>.</param>
        /// <param name="threshold">A blueprint fails when a channel's mean difference exceeds it, 0 to 255.</param>
        /// <returns>0 when every blueprint is within the threshold, 1 when one is not or could not be drawn.</returns>
        public static int Run(IReadOnlyList<string> blueprints, int port, string folder, double threshold, int size)
        {
            Directory.CreateDirectory(folder);
            using HttpClient client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            int failed = 0;
            foreach (string entry in blueprints)
            {
                (string blueprint, int lod) = SplitLod(entry);
                string name = Safe(blueprint) + (lod > 0 ? $"-lod{lod}" : "");
                try
                {
                    JsonObject answer = Probe(client, port, blueprint, lod, size, Path.GetFullPath(Path.Combine(folder, name + "-probe.png")));
                    RgbaImage probe = ReadPng(answer["file"]!.GetValue<string>());
                    RgbaImage preview = AssetPreview.Render(
                        answer["mesh"]!.GetValue<string>(),
                        answer["albedo"]?.GetValue<string>(),
                        answer["normals"]?.GetValue<string>(),
                        answer["specular"]?.GetValue<string>(),
                        answer["shaderName"]?.GetValue<string>(),
                        new MeshPreviewOptions
                        {
                            Size = size,
                            Yaw = answer["yaw"]!.GetValue<float>(),
                            Pitch = answer["pitch"]!.GetValue<float>(),
                        });
                    WritePng(preview, Path.Combine(folder, name + "-preview.png"));
                    byte[] differences = new byte[size * size * 4];
                    (double red, double green, double blue, int pixels) = Difference(probe, preview, ErodePixels, differences);
                    WritePng(new RgbaImage(size, size, differences), Path.Combine(folder, name + "-diff.png"));
                    double worst = Math.Max(red, Math.Max(green, blue));
                    bool within = pixels > 0 && worst <= threshold;
                    failed += within ? 0 : 1;
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{(within ? "ok  " : "FAIL")} {entry,-52} {answer["shader"],-24} lod {answer["lod"]}  R {red,5:0.0}  G {green,5:0.0}  B {blue,5:0.0}  ({pixels} px)"));
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException or NullReferenceException or MagickException)
                {
                    failed++;
                    Console.WriteLine($"FAIL {entry}: {exception.Message}");
                }
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{blueprints.Count - failed} of {blueprints.Count} within {threshold:0.#}/255; pictures in {Path.GetFullPath(folder)}"));
            return failed == 0 ? 0 : 1;
        }

        private static (string Blueprint, int Lod) SplitLod(string entry)
        {
            int colon = entry.LastIndexOf(':');
            return colon > 0 && int.TryParse(entry.AsSpan(colon + 1), out int lod) ? (entry[..colon], lod) : (entry, 0);
        }

        private static string Safe(string blueprint) =>
            new string(blueprint.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()).Trim('_');

        private static JsonObject Probe(HttpClient client, int port, string blueprint, int lod, int size, string path)
        {
            JsonObject body = new JsonObject { ["blueprint"] = blueprint, ["lod"] = lod, ["size"] = size, ["path"] = path };
            using StringContent content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using HttpResponseMessage response = client.PostAsync($"http://localhost:{port}/3d.probe", content).GetAwaiter().GetResult();
            string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            JsonObject answer = JsonNode.Parse(text)?.AsObject() ?? throw new InvalidOperationException("The editor sent no answer");
            if (!response.IsSuccessStatusCode || answer["ok"]?.GetValue<bool>() == false)
            {
                throw new InvalidOperationException(answer["error"]?.ToString() ?? $"The editor answered {(int)response.StatusCode}");
            }
            return answer;
        }

        private static RgbaImage ReadPng(string file)
        {
            using MagickImage image = new MagickImage(file);
            image.ColorSpace = ColorSpace.sRGB;
            byte[] pixels = image.GetPixels().ToByteArray(PixelMapping.RGBA) ?? throw new InvalidOperationException($"{file} has no pixels");
            return new RgbaImage((int)image.Width, (int)image.Height, pixels);
        }

        private static void WritePng(RgbaImage image, string file)
        {
            using MagickImage picture = new MagickImage(image.Pixels,
                new PixelReadSettings((uint)image.Width, (uint)image.Height, StorageType.Char, PixelMapping.RGBA));
            File.WriteAllBytes(file, picture.ToByteArray(MagickFormat.Png));
        }
    }
}
