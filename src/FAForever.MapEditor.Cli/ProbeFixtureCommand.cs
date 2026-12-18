using System.Text.Json.Nodes;
using FAForever.FileFormats.Mesh;
using ImageMagick;

namespace FAForever.MapEditor.Cli
{
    /// <summary>
    /// <c>faf-map dev probe-fixture</c>: writes converted assets (blueprints, glTF meshes, textures) of the
    /// meshes the Mesh tests hold, with textures made here, so a build without the game can check the 3D view's
    /// model shading with <see cref="ProbeCompareCommand"/>. The textures are synthetic: they exercise every
    /// shader and every texture slot, not the look of the game's.
    /// </summary>
    public static class ProbeFixtureCommand
    {
        /// <summary>
        /// The blueprints the fixture writes, in the form <see cref="ProbeCompareCommand"/> takes them.
        /// </summary>
        public static readonly string[] Blueprints =
        [
            "uel0401",
            "ual0101",
            "url0302",
            "xsl0001",
            "env/fixture/props/rocks/fieldstone_prop.bp",
            "env/fixture/props/trees/tree_prop.bp",
            "env/fixture/props/rocks/farrock_prop.bp",
        ];

        private const int TextureSize = 256;

        /// <param name="assetsFolder">The assets folder of a workspace; its units and env folders are written.</param>
        /// <param name="meshesFolder">The Mesh tests' <c>assets/meshes</c> folder.</param>
        public static int Run(string assetsFolder, string meshesFolder)
        {
            string Mesh(string path) => Path.Combine(meshesFolder, path);
            Unit(assetsFolder, "uel0401", Mesh("forged-alliance/uel0401_lod1.scm"), "Unit");
            Unit(assetsFolder, "ual0101", Mesh("forged-alliance/ual0101_lod0.scm"), "Aeon");
            Unit(assetsFolder, "url0302", Mesh("blender/url0302_lod1.scm"), "Insect");
            Unit(assetsFolder, "xsl0001", Mesh("forged-alliance/xsl0001_lod1.scm"), "Seraphim");
            Prop(assetsFolder, "rocks/fieldstone", Mesh("forged-alliance/ual0101_lod1.scm"), "NormalMapped", normals: true);
            Prop(assetsFolder, "trees/tree", Mesh("forged-alliance/xsl0001_lod1.scm"), "NormalMappedAlpha", normals: true);
            Prop(assetsFolder, "rocks/farrock", Mesh("3dsmax/srl0310_lod3.scm"), "VertexNormal", normals: false);
            Console.WriteLine($"Wrote {Blueprints.Length} blueprints into {assetsFolder}");
            return 0;
        }

        private static void Unit(string assets, string id, string meshFile, string shader)
        {
            string folder = Path.Combine(assets, "units", id);
            Directory.CreateDirectory(folder);
            WriteMesh(meshFile, Path.Combine(folder, $"{id}_lod0.glb"));
            WriteTexture(Path.Combine(folder, $"{id}_albedo.png"), Albedo);
            WriteTexture(Path.Combine(folder, $"{id}_normalsts.png"), Normals);
            WriteTexture(Path.Combine(folder, $"{id}_specteam.png"), Specular);
            JsonObject blueprint = new JsonObject
            {
                ["id"] = id,
                ["name"] = id,
                ["faction"] = shader switch { "Aeon" => "Aeon", "Insect" => "Cybran", "Seraphim" => "Seraphim", _ => "Uef" },
                ["techLevel"] = 1,
                ["categories"] = new JsonArray("LAND"),
                ["lods"] = new JsonArray(new JsonObject
                {
                    ["cutoff"] = 400,
                    ["mesh"] = $"/units/{id}/{id}_lod0.glb",
                    ["shader"] = shader,
                    ["albedo"] = $"/units/{id}/{id}_albedo.png",
                    ["normals"] = $"/units/{id}/{id}_normalsts.png",
                    ["specular"] = $"/units/{id}/{id}_specteam.png",
                }),
            };
            File.WriteAllText(Path.Combine(folder, $"{id}_unit.json"), blueprint.ToJsonString(new() { WriteIndented = true }));
        }

        private static void Prop(string assets, string name, string meshFile, string shader, bool normals)
        {
            string path = $"env/fixture/props/{name}";
            string folder = Path.Combine(assets, Path.GetDirectoryName(path)!);
            string stem = Path.GetFileName(path);
            Directory.CreateDirectory(folder);
            WriteMesh(meshFile, Path.Combine(folder, $"{stem}_lod0.glb"));
            WriteTexture(Path.Combine(folder, $"{stem}_albedo.png"), shader.EndsWith("Alpha", StringComparison.Ordinal) ? AlbedoCutOut : Albedo);
            JsonObject lod = new JsonObject
            {
                ["cutoff"] = 1000,
                ["mesh"] = $"/{path}_lod0.glb",
                ["shader"] = shader,
                ["albedo"] = $"/{path}_albedo.png",
            };
            if (normals)
            {
                WriteTexture(Path.Combine(folder, $"{stem}_normalsts.png"), Normals);
                lod["normals"] = $"/{path}_normalsts.png";
            }
            JsonObject blueprint = new JsonObject
            {
                ["id"] = $"/{path}_prop.bp",
                ["categories"] = new JsonArray("RECLAIMABLE"),
                ["uniformScale"] = 1,
                ["lods"] = new JsonArray(lod),
            };
            File.WriteAllText(Path.Combine(folder, $"{stem}_prop.json"), blueprint.ToJsonString(new() { WriteIndented = true }));
        }

        private static void WriteMesh(string scmFile, string glbFile) =>
            File.WriteAllBytes(glbFile, GlbWriter.Write(ScmParser.Parse(File.ReadAllBytes(scmFile))));

        private static void WriteTexture(string file, Func<int, int, (byte R, byte G, byte B, byte A)> pixel)
        {
            byte[] pixels = new byte[TextureSize * TextureSize * 4];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    (byte r, byte g, byte b, byte a) = pixel(x, y);
                    int at = (y * TextureSize + x) * 4;
                    pixels[at] = r;
                    pixels[at + 1] = g;
                    pixels[at + 2] = b;
                    pixels[at + 3] = a;
                }
            }
            using MagickImage image = new MagickImage(pixels,
                new PixelReadSettings((uint)TextureSize, (uint)TextureSize, StorageType.Char, PixelMapping.RGBA));
            File.WriteAllBytes(file, image.ToByteArray(MagickFormat.Png));
        }

        // a warm, soft checker over a gradient, so that a wrong coordinate shows; the edges are smooth because the
        // preview samples without mipmaps and the card with them, which a hard edge seen small turns into a difference
        private static (byte, byte, byte, byte) Albedo(int x, int y)
        {
            double dark = 0.5 + 0.5 * Math.Sin(x * Math.PI / 32) * Math.Sin(y * Math.PI / 32);
            return ((byte)(190 - dark * 100), (byte)(60 + y / 2), (byte)(150 - dark * 80), 255);
        }

        // as Albedo, with holes the alpha test cuts out
        private static (byte, byte, byte, byte) AlbedoCutOut(int x, int y)
        {
            (byte r, byte g, byte b, _) = Albedo(x, y);
            bool hole = ((x / 16) + (y / 16)) % 3 == 0;
            return (r, g, b, (byte)(hole ? 0 : 255));
        }

        // a tangent-space normal map of ridges; the game's units keep a texture's blue as the normal's, so the alpha is 255
        private static (byte, byte, byte, byte) Normals(int x, int y)
        {
            double slope = Math.Cos(x * Math.PI / 16) * 0.5;
            double slopeY = Math.Cos(y * Math.PI / 24) * 0.3;
            double z = Math.Sqrt(Math.Max(0, 1 - slope * slope - slopeY * slopeY));
            return ((byte)(127.5 + slope * 127.5), (byte)(127.5 + slopeY * 127.5), (byte)(127.5 + z * 127.5), 255);
        }

        // specular in red, green and blue, the team colour mask in alpha
        private static (byte, byte, byte, byte) Specular(int x, int y) =>
            ((byte)(x), (byte)(y), (byte)((x + y) / 2), (byte)(((x / 40) + (y / 40)) % 2 == 0 ? 255 : 0));
    }
}
