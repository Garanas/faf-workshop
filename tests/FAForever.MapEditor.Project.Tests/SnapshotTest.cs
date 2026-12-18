using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.Project.Tests
{
    /// <summary>
    /// The map's snapshots (user story V-6): cameras on the map as edits of the document, kept in
    /// <c>snapshots/snapshots.json</c> and never exported.
    /// </summary>
    [TestClass]
    public class SnapshotTest
    {
        [ClassCleanup]
        public static void Cleanup() => ProjectFolders.Clean();

        private static MapDocument Map() => NewMap.Create(new NewMapSettings { Size = 256, Height = 20, Water = false });

        private static MapDocument With(MapDocument document, Snapshot snapshot) => document.AddSnapshot(snapshot, out _);

        private static Snapshot Camera(string name = "") => new Snapshot { Id = 0, Name = name, X = 100, Z = 80, Distance = 150, Yaw = 30, Pitch = 40 };

        [TestMethod]
        public void AddingGivesTheNextIdAndAFreeName()
        {
            MapDocument document = With(With(Map(), Camera()), Camera());

            CollectionAssert.AreEqual(new[] { 1, 2 }, document.Snapshots.Select(snapshot => snapshot.Id).ToArray());
            CollectionAssert.AreEqual(new[] { "Snapshot 1", "Snapshot 2" }, document.Snapshots.Select(snapshot => snapshot.Name).ToArray());

            MapDocument removed = document.RemoveSnapshot(1);
            Assert.AreEqual(3, With(removed, Camera()).Snapshots[1].Id, "an id is one more than the highest in use");
            Assert.AreEqual("Snapshot 3", removed.FreeSnapshotName(), "a name no snapshot has");
            Assert.IsNull(removed.FindSnapshot(1));
            Assert.ThrowsException<KeyNotFoundException>(() => removed.RemoveSnapshot(1));
        }

        [TestMethod]
        public void ValuesStayInTheirRanges()
        {
            MapDocument document = With(Map(), Camera() with { Pitch = 5, Distance = 1, FieldOfView = 170, Yaw = -90 });

            Snapshot snapshot = document.Snapshots[0];
            Assert.AreEqual(Snapshot.MinPitch, snapshot.Pitch);
            Assert.AreEqual(Snapshot.MinDistance, snapshot.Distance);
            Assert.AreEqual(Snapshot.MaxFieldOfView, snapshot.FieldOfView);
            Assert.AreEqual(270, snapshot.Yaw, 1e-9);
            Assert.AreEqual(Snapshot.MaxPitch, document.UpdateSnapshot(1, s => s with { Pitch = 120 }).Snapshots[0].Pitch);
        }

        [TestMethod]
        [DataRow(SnapshotFrame.ThreeByTwo, false, 1.5)]
        [DataRow(SnapshotFrame.ThreeByTwo, true, 2.0 / 3)]
        [DataRow(SnapshotFrame.FourByThree, false, 4.0 / 3)]
        [DataRow(SnapshotFrame.SixteenByNine, false, 16.0 / 9)]
        [DataRow(SnapshotFrame.TwoByOne, true, 0.5)]
        [DataRow(SnapshotFrame.Square, true, 1)]
        [DataRow(SnapshotFrame.A, false, 1.4142135623730951)]
        [DataRow(SnapshotFrame.A, true, 0.7071067811865475)]
        public void AFramesAspectIsItsRatioTurnedByPortrait(SnapshotFrame frame, bool portrait, double aspect)
        {
            Assert.AreEqual(aspect, SnapshotFrames.Aspect(frame, portrait), 1e-12);
            Assert.AreEqual(aspect, (Camera() with { Frame = frame, Portrait = portrait }).Aspect, 1e-12);
        }

        [TestMethod]
        public void EveryFrameHasATextThatParsesBack()
        {
            foreach (SnapshotFrame frame in SnapshotFrames.All)
            {
                Assert.IsTrue(SnapshotFrames.TryParse(SnapshotFrames.Text(frame), out SnapshotFrame parsed));
                Assert.AreEqual(frame, parsed);
            }
            Assert.IsTrue(SnapshotFrames.TryParse("a", out SnapshotFrame a));
            Assert.AreEqual(SnapshotFrame.A, a);
            Assert.IsFalse(SnapshotFrames.TryParse("5:4", out _));
        }

        [TestMethod]
        public void MovingShiftsThePivotAndTurningGoesRoundThePoint()
        {
            MapDocument document = With(With(Map(), Camera()), Camera() with { X = 10, Z = 0 });

            MapDocument moved = document.MoveSnapshots(new HashSet<int> { 1 }, 5, -3);
            Assert.AreEqual(105, moved.Snapshots[0].X);
            Assert.AreEqual(77, moved.Snapshots[0].Z);
            Assert.AreEqual(10, moved.Snapshots[1].X, "the other does not move");

            // counterclockwise in the top view: what lies east of the point goes north (smaller z), and the yaw grows
            MapDocument turned = document.TurnSnapshots(new HashSet<int> { 2 }, 0, 0, 90);
            Assert.AreEqual(0, turned.Snapshots[1].X, 1e-9);
            Assert.AreEqual(-10, turned.Snapshots[1].Z, 1e-9);
            Assert.AreEqual(120, turned.Snapshots[1].Yaw, 1e-9);

            MapDocument spun = document.TurnSnapshots(new HashSet<int> { 1 }, 100, 80, 45);
            Assert.AreEqual(100, spun.Snapshots[0].X, 1e-9, "about its own pivot the pivot stays");
            Assert.AreEqual(75, spun.Snapshots[0].Yaw, 1e-9);
        }

        [TestMethod]
        public void TheFileHoldsTheSnapshotsAndIsAbsentWithoutThem()
        {
            MapDocument plain = Map();
            MapDocument document = With(With(plain, Camera("North cliffs") with { Frame = SnapshotFrame.SixteenByNine, Portrait = true, FieldOfView = 35 }), Camera("A4") with { Frame = SnapshotFrame.A });
            string project = ProjectFolders.New("snapshots");
            string file = Path.Combine(project, "snapshots", "snapshots.json");

            MapProjectStore.Save(document, project);

            Assert.IsTrue(File.Exists(file));
            string text = File.ReadAllText(file);
            StringAssert.Contains(text, "\"frame\": \"16:9\"");
            StringAssert.Contains(text, "\"fieldOfView\": 35");
            StringAssert.Contains(text, "\"portrait\": true");
            MapDocument loaded = MapProjectStore.Load(project);
            CollectionAssert.AreEqual(document.Snapshots.ToArray(), loaded.Snapshots.ToArray());

            MapProjectStore.Save(plain, project);
            Assert.IsFalse(File.Exists(file));
            Assert.IsFalse(Directory.Exists(Path.Combine(project, "snapshots")), "the empty folder goes");
            Assert.IsTrue(MapProjectStore.Load(project).Snapshots.IsEmpty);
        }

        [TestMethod]
        public void AFileWithADuplicateIdOrAnUnknownFrameDoesNotRead()
        {
            MapDocument document = With(With(Map(), Camera()), Camera());
            string project = ProjectFolders.New("snapshots-bad");
            MapProjectStore.Save(document, project);
            string file = Path.Combine(project, "snapshots", "snapshots.json");
            string good = File.ReadAllText(file);

            File.WriteAllText(file, good.Replace("\"id\": 2", "\"id\": 1"));
            Assert.ThrowsException<MapProjectException>(() => MapProjectStore.Load(project));

            File.WriteAllText(file, good.Replace("\"3:2\"", "\"5:4\""));
            Assert.ThrowsException<MapProjectException>(() => MapProjectStore.Load(project));
        }

        [TestMethod]
        public void TheFileIsReadAgainWhenItChangesAndTheEditorsOwnSaveIsNoEdit()
        {
            MapDocument document = With(Map(), Camera());
            string project = ProjectFolders.New("snapshots-reload");
            MapProjectStore.Save(document, project);
            MapDocument loaded = MapProjectStore.Load(project);
            string[] changed = ["snapshots/snapshots.json"];

            Assert.AreSame(loaded, MapProjectStore.Reload(loaded, project, changed));

            string file = Path.Combine(project, "snapshots", "snapshots.json");
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"pitch\": 40", "\"pitch\": 60"));
            MapDocument read = MapProjectStore.Reload(loaded, project, changed);
            Assert.AreEqual(60, read.Snapshots[0].Pitch);

            File.Delete(file);
            Assert.IsTrue(MapProjectStore.Reload(read, project, changed).Snapshots.IsEmpty, "a file taken away is no snapshots");
        }

        [TestMethod]
        public void ThePreviewPageChoicesFieldIsReadAndLeftOutWhenAbsent()
        {
            MapDocument document = With(Map(), Camera());
            string project = ProjectFolders.New("snapshots-choices");
            MapProjectStore.Save(document, project);
            string file = Path.Combine(project, "snapshots", "snapshots.json");
            Assert.IsFalse(File.ReadAllText(file).Contains("previewPage", StringComparison.Ordinal));

            File.WriteAllText(file, File.ReadAllText(file).TrimEnd().TrimEnd('}') + ", \"previewPage\": { \"later\": 1 } }");

            Assert.AreEqual(1, MapProjectStore.Load(project).Snapshots.Length);
        }

        [TestMethod]
        public void TheExportNeverHoldsTheSnapshots()
        {
            MapDocument plain = Map();
            MapDocument with = With(plain, Camera());

            IReadOnlyDictionary<string, byte[]> without = MapExporter.ToBytes(plain);
            IReadOnlyDictionary<string, byte[]> exported = MapExporter.ToBytes(with);

            CollectionAssert.AreEquivalent(without.Keys.ToList(), exported.Keys.ToList());
            foreach ((string path, byte[] bytes) in without)
            {
                CollectionAssert.AreEqual(bytes, exported[path], path);
            }
            Assert.IsFalse(with.Files.Keys.Any(path => path.Contains("snapshot", StringComparison.OrdinalIgnoreCase)));
        }

        [TestMethod]
        public void ResizingTheMapMovesThePivots()
        {
            MapDocument document = With(Map(), Camera());

            MapResizeResult result = MapResize.Resize(document, new MapResizeSettings { Width = 512, Height = 512, Anchor = MapAnchor.Centre });

            Assert.AreEqual(228, result.Document.Snapshots[0].X, "by the offset of the old map in the new one (128, 128)");
            Assert.AreEqual(208, result.Document.Snapshots[0].Z);
        }
    }
}
