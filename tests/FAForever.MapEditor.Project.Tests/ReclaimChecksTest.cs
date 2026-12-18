using System.Numerics;
using FAForever.MapEditor.Project.Checks;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.Project.Tests
{
    [TestClass]
    public class ReclaimChecksTest
    {
        private const string Rock = "/env/evergreen/props/rocks/rock_prop.bp";

        private static AssetCatalog CatalogOf(double mass) => AssetCatalog.Of([new AssetEntry
        {
            Kind = AssetKind.Prop,
            Key = AssetCatalog.KeyOf(Rock),
            Keys = [AssetCatalog.KeyOf(Rock)],
            Name = "rock",
            Code = "rock",
            Group = "evergreen",
            Category = "rocks",
            Family = "rock",
            File = "",
            ReclaimMass = mass,
            ReclaimEnergy = 2 * mass,
        }]);

        private static MapDocument MapOf(int[] propsPerSpawn)
        {
            // spawns 100 ogrids apart on a line; a prop lies 10 ogrids beside its spawn
            List<Spawn> spawns = [];
            List<Prop> props = [];
            for (int i = 0; i < propsPerSpawn.Length; i++)
            {
                float x = 100 * i;
                spawns.Add(new Spawn { Id = i + 1, Name = $"ARMY_{i + 1}", Position = new Vector3(x, 0, 0) });
                for (int n = 0; n < propsPerSpawn[i]; n++)
                {
                    props.Add(new Prop { Id = props.Count + 1, Blueprint = Rock, Position = new Vector3(x + 10, 0, 5) });
                }
            }
            MapDocument document = MapImporter.ImportFolder(ProjectFolders.HardFfa);
            return document with { Props = [.. props], Markers = document.Markers with { Spawns = [.. spawns] } };
        }

        private static IReadOnlyList<Problem> Run(MapDocument document, AssetCatalog? catalog) =>
            [.. ReclaimChecks.Check.Check(new ProblemContext(document, catalog))];

        [TestMethod]
        public void FindsNothingWhenEveryArmyHasTheSame()
        {
            Assert.AreEqual(0, Run(MapOf([10, 10, 10]), CatalogOf(10)).Count);
        }

        [TestMethod]
        public void WarnsOfAnArmyFarAboveTheAverage()
        {
            // eleven armies of 100 mass and one of 400: the average is 125
            Problem problem = Run(MapOf([10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 40]), CatalogOf(10)).Single();

            Assert.AreEqual(ProblemSeverity.Warning, problem.Severity);
            Assert.AreEqual(ObjectRef.Marker(12), problem.Thing);
            StringAssert.Contains(problem.Message, "ARMY_12");
            StringAssert.Contains(problem.Message, "400 mass");
            StringAssert.Contains(problem.Message, "220% above the average of 125");
        }

        [TestMethod]
        public void WarnsOfAnArmyFarBelowTheAverageToo()
        {
            Problem problem = Run(MapOf([40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 10]), CatalogOf(10)).Single();

            StringAssert.Contains(problem.Message, "ARMY_12");
            StringAssert.Contains(problem.Message, "73% below the average of 375");
        }

        [TestMethod]
        public void LeavesAlonePercentagesThatAreFewRocks()
        {
            // 10, 10 and 40 mass: the third is 100% above the average of 20 but only 20 mass
            Assert.AreEqual(0, Run(MapOf([1, 1, 4]), CatalogOf(10)).Count);
            Assert.AreEqual(3, ReclaimChecks.Uneven(ReclaimChecks.PerArmy(MapOf([1, 1, 4]), CatalogOf(10)), leastDifference: 0).Count());
        }

        [TestMethod]
        public void FindsNothingWithoutTwoSpawnsMassOrACatalogue()
        {
            Assert.AreEqual(0, Run(MapOf([]), CatalogOf(10)).Count);
            Assert.AreEqual(0, Run(MapOf([50]), CatalogOf(10)).Count);
            Assert.AreEqual(0, Run(MapOf([10, 40]), CatalogOf(0)).Count);
            Assert.AreEqual(0, Run(MapOf([10, 40]), null).Count);
        }

        [TestMethod]
        public void CountsEveryPropForTheSpawnNearestToIt()
        {
            MapDocument document = MapOf([3, 5]);
            // one more prop, beside the second spawn, with the first spawn's army further away
            document = document with { Props = document.Props.Add(new Prop { Id = 99, Blueprint = Rock, Position = new Vector3(140, 0, 0) }) };

            IReadOnlyList<ArmyReclaim> armies = ReclaimChecks.PerArmy(document, CatalogOf(10));

            CollectionAssert.AreEqual(new[] { 3, 6 }, armies.Select(army => army.Props).ToArray());
            CollectionAssert.AreEqual(new[] { 30d, 60d }, armies.Select(army => army.Mass).ToArray());
            CollectionAssert.AreEqual(new[] { 60d, 120d }, armies.Select(army => army.Energy).ToArray());
        }

        [TestMethod]
        public void KeepsWhatItCountedWhileTheThingsItReadsStayTheSame()
        {
            MapDocument document = MapOf([3, 5]);
            AssetCatalog catalog = CatalogOf(10);

            Assert.AreSame(ReclaimChecks.PerArmy(document, catalog), ReclaimChecks.PerArmy(document with { Name = document.Name + " again" }, catalog));
            Assert.AreNotSame(ReclaimChecks.PerArmy(document, catalog), ReclaimChecks.PerArmy(document, CatalogOf(10)));
        }

        [TestMethod]
        public void IsOneOfTheEditorsChecks()
        {
            Assert.IsTrue(MapChecks.All.Any(check => check.Id == ReclaimChecks.Id));
        }
    }
}
