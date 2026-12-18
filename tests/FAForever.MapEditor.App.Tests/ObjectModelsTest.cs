using System.Numerics;
using System.Text.Json;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Rendering;
using FAForever.MapEditor.App.Rendering.Gpu;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// The levels of detail of the 3D view's props and units (<c>ObjectModels</c>, <see cref="ObjectLods"/>),
    /// chosen as the engine chooses them (faf-re, Draiget/faf-re commit 2ba55b2: <c>Mesh::ComputeLOD</c>
    /// in <c>src/sdk/moho/mesh/Mesh.cpp</c>, the default cutoff in <c>RMeshBlueprint.cpp</c>).
    /// </summary>
    [TestClass]
    public sealed class ObjectModelsTest
    {
        [TestMethod]
        [DataRow(0f, 0)]
        [DataRow(130f, 0)]
        [DataRow(130.5f, 1)]
        [DataRow(260f, 1)]
        [DataRow(261f, 2)]
        [DataRow(5000f, 2)]
        public void ShowsTheFirstLevelWhoseCutoffReachesTheDepth(float depth, int level)
        {
            // the last level stays in sight beyond its cutoff (the game fades it out)
            Assert.AreEqual(level, ObjectLods.LevelAt([130, 260, 520], depth));
        }

        [TestMethod]
        [DataRow(0f)]
        [DataRow(-5f)]
        public void ShowsALevelWithACutoffOfZeroOrLessAtEveryDepth(float cutoff)
        {
            float[] cutoffs = [cutoff, 260, 520];

            Assert.AreEqual(0, ObjectLods.LevelAt(cutoffs, 10));
            Assert.AreEqual(0, ObjectLods.LevelAt(cutoffs, 400));
            Assert.AreEqual(0, ObjectLods.LevelAt(cutoffs, 10_000));
            Assert.AreEqual(1, ObjectLods.LevelAt([100, cutoff, 520], 10_000), "after a level that ends");
        }

        [TestMethod]
        public void ShowsTheOnlyLevelEverywhere()
        {
            Assert.AreEqual(0, ObjectLods.LevelAt([ObjectLods.DefaultCutoff], 50_000));
        }

        [TestMethod]
        [DataRow("""{"mesh": "a_lod0.glb"}""", 1000f)]
        [DataRow("""{"mesh": "a_lod0.glb", "cutoff": null}""", 1000f)]
        [DataRow("""{"mesh": "a_lod0.glb", "cutoff": 215}""", 215f)]
        [DataRow("""{"mesh": "a_lod0.glb", "cutoff": 0}""", 0f)]
        public void ALevelWithoutACutoffShowsUpTo1000(string lod, float cutoff)
        {
            using JsonDocument json = JsonDocument.Parse(lod);

            Assert.AreEqual(cutoff, ObjectLods.CutoffOf(json.RootElement));
        }

        [TestMethod]
        [DataRow(PreviewShader.NormalMapped, 0.5f, 0.1f, true)]
        [DataRow(PreviewShader.VertexNormal, 0.0118f, 0.0118f, true)]
        [DataRow(PreviewShader.VertexNormal, 0.137f, 0.137f, false)]
        [DataRow(PreviewShader.NormalMapped, null, null, false)]
        public void OnlyAModelWithLeavesIsFoliage(PreviewShader shader, float? firstCut, float? secondCut, bool foliage)
        {
            ObjectModels.Lod Level(float? cut) => new ObjectModels.Lod(0, [], [], null, null, null, cut, shader);
            ObjectModels.Model model = new ObjectModels.Model("m", [Level(firstCut), Level(secondCut)], default);

            Assert.AreEqual(foliage, model.IsFoliage);
        }

        [TestMethod]
        public void AVertexHasSixteenFloatsInTheOrderTheShaderReadsThem()
        {
            Scm mesh = new Scm
            {
                Bones = [],
                Vertices =
                [
                    new ScmVertex(new Vector3(1, 2, 3), new Vector3(0, 2, 0), new Vector3(4, 5, 6), new Vector3(7, 8, 9), new Vector2(0.1f, 0.2f), new Vector2(0.3f, 0.4f), 0),
                    new ScmVertex(new Vector3(-1, 0, 0), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector2.Zero, Vector2.Zero, 0),
                ],
                Indices = [0, 1, 0],
                Information = [],
            };

            (float[] vertices, ObjectBounds bounds) = ObjectModels.VerticesOf(mesh, 0.5f);

            Assert.AreEqual(2 * ObjectModels.VertexFloats, vertices.Length);
            CollectionAssert.AreEqual(
                new float[] { 0.5f, 1, 1.5f, 0, 1, 0, 4, 5, 6, 7, 8, 9, 0.1f, 0.2f, 0.3f, 0.4f },
                vertices[..16], "position scaled, normal normalized, tangent and binormal as they are, both texture coordinates");
            CollectionAssert.AreEqual(new float[] { 0, 0, 0 }, vertices[22..25], "a zero tangent stays zero: the shader uses the normal there");
            Assert.AreEqual(new Vector3(-0.5f, 0, 0), bounds.Min);
        }

        [TestMethod]
        public async Task EveryLevelHasItsOwnNormalAndSpecularMaps()
        {
            AssetCatalog catalog = TestAssets.Catalog(unitModel: true);
            ObjectModels models = new ObjectModels(() => { });
            ObjectModels.Model? model = null;
            for (int wait = 0; wait < 200 && model is null; wait++)
            {
                model = models.Get("uec1901", catalog, out bool missing);
                Assert.IsFalse(missing);
                await Task.Delay(25);
            }

            Assert.IsNotNull(model, models.LastError);
            Assert.AreEqual(2, model.Lods.Length);
            ObjectModels.Lod first = model.Lods[0];
            ObjectModels.Lod far = model.Lods[1];
            Assert.AreEqual(PreviewShader.Uef, first.Shader);
            Assert.IsTrue(first.Normals?.Key.EndsWith("uec1901_normalsts.png") == true, first.Normals?.Key);
            Assert.IsTrue(first.Specular?.Key.EndsWith("uec1901_specteam.png") == true, first.Specular?.Key);
            Assert.IsNotNull(first.Albedo);
            Assert.AreEqual(PreviewShader.VertexNormal, far.Shader);
            Assert.IsNotNull(far.Albedo);
            Assert.IsNull(far.Normals, "a level without maps has none: the renderer binds a flat normal");
            Assert.IsNull(far.Specular);
            Assert.AreEqual(0, first.Vertices.Length % ObjectModels.VertexFloats);
            Assert.AreEqual(24 * ObjectModels.VertexFloats, first.Vertices.Length, "a box is 24 vertices");
            Assert.AreEqual(1f, first.Vertices[6] * first.Vertices[6] + first.Vertices[7] * first.Vertices[7] + first.Vertices[8] * first.Vertices[8], 1e-5f,
                "the box's tangent comes through");
        }

        [TestMethod]
        public void TheShaderFindsAnArmyByItsPlaceInTheMapsList()
        {
            Army Named(string name) => new Army { Name = name, Units = new UnitGroup { Name = name } };
            MapDocument document = TestMaps.Slope() with { Armies = [Named("ARMY_1"), Named("ARMY_2"), Named("NEUTRAL_CIVILIAN")] };

            Assert.AreEqual(1, ObjectRenderer.ArmyIndexOf(document, 0));
            Assert.AreEqual(2, ObjectRenderer.ArmyIndexOf(document, 1));
            Assert.AreEqual(17, ObjectRenderer.ArmyIndexOf(document, 2), "the civilians have their own");
            Assert.AreEqual(0, ObjectRenderer.ArmyIndexOf(document, 3), "no such army");
            Assert.AreEqual(2, ObjectRenderer.ArmyIndexOf(document, "ARMY_2"));
            Assert.AreEqual(17, ObjectRenderer.ArmyIndexOf(document, "NEUTRAL_CIVILIAN"));
            Assert.AreEqual(0, ObjectRenderer.ArmyIndexOf(document, (string?)null), "a prop, or a ghost without an army");
            Assert.AreEqual(0, ObjectRenderer.ArmyIndexOf(document, "ARMY_9"));
        }

        [TestMethod]
        public void ChoosesTheLevelByTheDepthInTheView()
        {
            // a prop off to the side is as deep in the view as one straight ahead at the same depth
            Vector3 eye = new Vector3(100, 80, 100);
            Vector3 target = new Vector3(100, 0, 300);
            Matrix4x4 viewProjection = Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY)
                * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, 16 / 9f, 1, 4000);

            Vector3 forward = ObjectLods.ForwardOf(viewProjection);

            Assert.IsTrue(Vector3.Distance(Vector3.Normalize(target - eye), forward) < 1e-5f, $"{forward}");
            Vector3 ahead = eye + 200 * forward;
            Vector3 aside = ahead + 150 * Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            Assert.AreEqual(200, ObjectLods.ViewDepth(forward, eye, ahead), 1e-3);
            Assert.AreEqual(200, ObjectLods.ViewDepth(forward, eye, aside), 1e-3);
            Assert.AreEqual(0, ObjectLods.LevelAt([220, 1000], ObjectLods.ViewDepth(forward, eye, aside)), "250 ogrids away, 200 deep");
        }
    }
}
