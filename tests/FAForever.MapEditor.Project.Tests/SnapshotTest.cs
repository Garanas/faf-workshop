using FAForever.FileFormats.Map;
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

            // clockwise in the top view: what lies east of the point goes south (larger z), and the yaw falls
            MapDocument turned = document.TurnSnapshots(new HashSet<int> { 2 }, 0, 0, Math.PI / 2);
            Assert.AreEqual(0, turned.Snapshots[1].X, 1e-9);
            Assert.AreEqual(10, turned.Snapshots[1].Z, 1e-9);
            Assert.AreEqual(300, turned.Snapshots[1].Yaw, 1e-9);

            MapDocument spun = document.TurnSnapshots(new HashSet<int> { 1 }, 100, 80, Math.PI / 4);
            Assert.AreEqual(100, spun.Snapshots[0].X, 1e-9, "about its own pivot the pivot stays");
            Assert.AreEqual(345, spun.Snapshots[0].Yaw, 1e-9);
            Assert.AreEqual(Camera().Heading + Math.PI / 4, spun.Snapshots[0].Heading, 1e-9, "the heading grows as a thing's does");
        }

        [TestMethod]
        [DataRow(0.0)]
        [DataRow(90.0)]
        [DataRow(200.0)]
        [DataRow(359.0)]
        public void TheHeadingAndTheYawAreEachOthersInverse(double yaw)
        {
            Snapshot snapshot = Camera() with { Yaw = yaw };

            Assert.AreEqual(yaw, Snapshot.YawOf(snapshot.Heading), 1e-9);
            Assert.AreEqual(-Math.PI / 2, (Camera() with { Yaw = 0 }).Heading, 1e-9, "yaw 0 looks north, towards smaller z");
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
        public void PlacesAreWrittenToAHundredthAndAnglesToATenth()
        {
            MapDocument document = With(Map(), Camera() with { X = 676.3858642578125, Z = 702.5601196289062, Distance = 150.123456, Yaw = 33.33333, Pitch = 41.96, FieldOfView = 35.04 });
            string project = ProjectFolders.New("snapshots");

            MapProjectStore.Save(document, project);

            string text = File.ReadAllText(Path.Combine(project, "snapshots", "snapshots.json"));
            StringAssert.Contains(text, "\"x\": 676.39");
            StringAssert.Contains(text, "\"z\": 702.56");
            StringAssert.Contains(text, "\"distance\": 150.12,");
            StringAssert.Contains(text, "\"yaw\": 33.3,");
            StringAssert.Contains(text, "\"pitch\": 42,");
            StringAssert.Contains(text, "\"fieldOfView\": 35,");
        }

        [TestMethod]
        public void ACameraPastedWhereItWasMovesApartAndOneGivenAPlaceGoesThere()
        {
            MapDocument document = With(Map(), Camera());
            ObjectClipboard clipboard = document.CopyObjects([ObjectRef.Snapshot(1)]);

            MapDocument inPlace = document.Paste(clipboard, 0, 0, out _);
            MapDocument moved = document.Paste(clipboard, 20, 10, out _);

            Assert.AreEqual((115.0, 95.0), (inPlace.Snapshots[1].X, inPlace.Snapshots[1].Z), "a tenth of the distance aside");
            Assert.AreEqual((120.0, 90.0), (moved.Snapshots[1].X, moved.Snapshots[1].Z));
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
        public void ThePreviewPageChoicesRoundTripAndDefaultWhenAbsent()
        {
            PreviewPageChoices choices = new PreviewPageChoices
            {
                Folder = @"D:\previews\one",
                Snapshots = [2, 5],
                Include = PreviewLayers.Props | PreviewLayers.Water,
                Background = PreviewBackground.Transparent,
                MaxSize = 4096,
            };
            MapDocument document = With(Map(), Camera()) with { PreviewPage = choices };
            string project = ProjectFolders.New("snapshots-choices-round");

            MapProjectStore.Save(document, project);
            PreviewPageChoices read = MapProjectStore.Load(project).PreviewPage!;

            Assert.AreEqual(choices.Folder, read.Folder);
            CollectionAssert.AreEqual(new[] { 2, 5 }, read.Snapshots!.Value.ToArray());
            Assert.AreEqual(PreviewLayers.Props | PreviewLayers.Water, read.Include);
            Assert.AreEqual(PreviewBackground.Transparent, read.Background);
            Assert.AreEqual(4096, read.MaxSize);

            // only the folder: everything else is the default and not written
            MapProjectStore.Save(document with { PreviewPage = new PreviewPageChoices { Folder = "x" } }, project);
            string text = File.ReadAllText(Path.Combine(project, "snapshots", "snapshots.json"));
            Assert.IsFalse(text.Contains("maxSize", StringComparison.Ordinal) || text.Contains("include", StringComparison.Ordinal), text);
            PreviewPageChoices defaults = MapProjectStore.Load(project).PreviewPage!;
            Assert.IsNull(defaults.Snapshots);
            Assert.AreEqual(PreviewLayers.All, defaults.Include);
            Assert.AreEqual(PreviewBackground.Sky, defaults.Background);
            Assert.AreEqual(16384, defaults.MaxSize);
            Assert.AreEqual(1, defaults.ChosenOf(document).Count, "every snapshot when none is chosen");
        }

        [TestMethod]
        public void ChoicesAloneKeepTheFileAndAnUnknownSizeFallsBack()
        {
            MapDocument document = Map() with { PreviewPage = new PreviewPageChoices { Folder = "f", MaxSize = 4096 } };
            string project = ProjectFolders.New("snapshots-choices-alone");
            MapProjectStore.Save(document, project);
            string file = Path.Combine(project, "snapshots", "snapshots.json");
            Assert.IsTrue(File.Exists(file), "a map without snapshots keeps its choices");

            File.WriteAllText(file, File.ReadAllText(file).Replace("4096", "3000"));
            Assert.AreEqual(16384, MapProjectStore.Load(project).PreviewPage!.MaxSize);

            MapProjectStore.Save(Map(), project);
            Assert.IsFalse(File.Exists(file), "no snapshots and no choices: no file");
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
        public void ASnapshotIsAThingOnTheMapLikeAProp()
        {
            MapDocument document = With(With(Map(), Camera()), Camera() with { X = 200, Z = 200 });
            ObjectRef first = ObjectRef.Snapshot(1);

            Assert.AreEqual("snapshot:1", first.ToString());
            Assert.AreEqual(first, ObjectRef.Parse("snapshot:1"));
            Assert.IsTrue(first.IsIn(ObjectKinds.Snapshots));
            Assert.IsFalse(first.IsIn(ObjectKinds.Props));
            Assert.IsTrue(document.Exists(first));
            Assert.IsFalse(document.Exists(ObjectRef.Snapshot(9)));
            CollectionAssert.AreEqual(new[] { first, ObjectRef.Snapshot(2) }, document.All(ObjectKinds.Snapshots).ToArray());
            Assert.AreEqual(2, document.All(ObjectKinds.All).Count(thing => thing.Kind == ObjectKind.Snapshot));
            Assert.IsFalse(document.All(ObjectKinds.All & ~ObjectKinds.Snapshots).Any(thing => thing.Kind == ObjectKind.Snapshot));
            Assert.AreEqual(100f, document.PlaceOf(first)!.Value.X);
            Assert.AreEqual(80f, document.PlaceOf(first)!.Value.Z);
            Assert.AreEqual((float)Camera().Heading, document.HeadingOf(first)!.Value, 1e-6);
            Assert.AreEqual(first, document.Nearest(103, 81, 1, ObjectKinds.Snapshots));
            Assert.IsNull(document.Nearest(103, 81, 1, ObjectKinds.Props), "not among the kinds");
            Assert.IsNull(document.Nearest(150, 150, 1, ObjectKinds.Snapshots));
            CollectionAssert.AreEqual(new[] { ObjectRef.Snapshot(2) }, document.Inside(150, 150, 250, 250, ObjectKinds.Snapshots).ToArray());
        }

        [TestMethod]
        public void ThingsEditsMoveTurnPlaceAndRemoveSnapshots()
        {
            MapDocument document = With(With(Map(), Camera()), Camera() with { X = 10, Z = 0 });
            ObjectRef[] first = [ObjectRef.Snapshot(1)];

            MapDocument moved = document.MoveObjects(first, 4, 6);
            Assert.AreEqual(104, moved.Snapshots[0].X);
            Assert.AreEqual(86, moved.Snapshots[0].Z);

            MapDocument turned = document.RotateObjects(first, MathF.PI / 2);
            Assert.AreEqual(100, turned.Snapshots[0].X, "about its own pivot");
            Assert.AreEqual(300, turned.Snapshots[0].Yaw, 1e-4, "clockwise in the top view is a smaller yaw");

            MapDocument orbited = document.RotateObjectsAbout([ObjectRef.Snapshot(2)], MathF.PI / 2, System.Numerics.Vector2.Zero);
            Assert.AreEqual(0, orbited.Snapshots[1].X, 1e-4);
            Assert.AreEqual(10, orbited.Snapshots[1].Z, 1e-4);

            MapDocument placed = document.PlaceObjects(first, 7, null);
            Assert.AreEqual(7, placed.Snapshots[0].X);
            Assert.AreEqual(80, placed.Snapshots[0].Z, "what is left out stays");

            MapDocument faced = document.SetHeading(first, MathF.PI / 2);
            Assert.AreEqual(MathF.PI / 2, (float)faced.Snapshots[0].Heading, 1e-4, "facing +z, south");
            Assert.AreEqual(180, faced.Snapshots[0].Yaw, 1e-4);

            MapDocument removed = document.RemoveObjects(first);
            Assert.AreEqual(1, removed.Snapshots.Length);
            Assert.AreEqual(2, removed.Snapshots[0].Id);

            MapDocument scaled = document.ScaleObjects(first, 2, 2);
            Assert.AreEqual(document.Snapshots[0], scaled.Snapshots[0], "a camera does not scale");
        }

        [TestMethod]
        public void ACopiedSnapshotIsANewOneBesideTheOriginal()
        {
            MapDocument document = With(Map(), Camera("Cliffs"));

            MapDocument pasted = document.Paste(document.CopyObjects([ObjectRef.Snapshot(1)]), 5, 5, out System.Collections.Immutable.ImmutableArray<ObjectRef> added);

            Assert.AreEqual(2, pasted.Snapshots.Length);
            CollectionAssert.AreEqual(new[] { ObjectRef.Snapshot(2) }, added.ToArray());
            Assert.AreEqual(105, pasted.Snapshots[1].X);
            Assert.AreEqual("Snapshot 2", pasted.Snapshots[1].Name);
            Assert.AreEqual(150, pasted.Snapshots[1].Distance);
        }

        [TestMethod]
        public void SymmetryDoesNotMirrorASnapshot()
        {
            MapDocument document = With(Map(), Camera());
            IReadOnlyList<MapSymmetryTransform> transforms = MapSymmetry.Transforms(MapSymmetryKind.Rotational, 2, document.Width, document.Height);

            Assert.IsNull(document.PartnerOf(ObjectRef.Snapshot(1), transforms[1]));
            MapDocument mirrored = document.MirrorObjects([ObjectRef.Snapshot(1)], transforms, out System.Collections.Immutable.ImmutableArray<ObjectRef> added);
            Assert.AreEqual(1, mirrored.Snapshots.Length);
            Assert.AreEqual(0, added.Length);
        }

        [TestMethod]
        public void TheEyeSitsBehindThePivotAndTheFootprintLiesAheadOfIt()
        {
            // looking north (yaw 0) down at 45 degrees from 100 ogrids: the eye is south and above the pivot
            Snapshot north = Camera() with { X = 50, Z = 50, Yaw = 0, Pitch = 45, Distance = 100, FieldOfView = 60, Frame = SnapshotFrame.Square };

            System.Numerics.Vector3 eye = SnapshotGeometry.Eye(north, 10);
            Assert.AreEqual(50, eye.X, 1e-3);
            Assert.AreEqual(50 + 100 * Math.Cos(Math.PI / 4), eye.Z, 1e-3);
            Assert.AreEqual(10 + 100 * Math.Sin(Math.PI / 4), eye.Y, 1e-3);

            System.Numerics.Vector2[] footprint = SnapshotGeometry.Footprint(north, 10);
            Assert.IsTrue(footprint[0].Y < footprint[3].Y, "the top of the picture lies farther north than its bottom");
            Assert.IsTrue(footprint[0].X < 50 && footprint[1].X > 50 && footprint[2].X > 50 && footprint[3].X < 50);
            Assert.AreEqual(footprint[0].X, -footprint[1].X + 100, 1e-3, "symmetric about the pivot's line");

            // straight down the picture lies under the camera and its up is the direction the yaw faces
            Snapshot down = north with { Pitch = 90, Yaw = 90 };
            System.Numerics.Vector2[] below = SnapshotGeometry.Footprint(down, 10);
            Assert.IsTrue(below.All(corner => Math.Abs(corner.X - 50) <= 100 && Math.Abs(corner.Y - 50) <= 100));
            Assert.IsTrue(below[0].Y > below[1].Y, "facing west, the right of the picture is north");
            Assert.IsTrue(below[0].X < 50 && below[1].X < 50, "yaw 90 faces west: the top edge is west of the pivot");
        }

        [TestMethod]
        public void TheFrameIsARectangleInFrontOfTheEyeAndTheFootprintClipsToTheMap()
        {
            Snapshot north = Camera() with { X = 50, Z = 50, Yaw = 0, Pitch = 45, Distance = 100, FieldOfView = 60, Frame = SnapshotFrame.Square };
            System.Numerics.Vector3 eye = SnapshotGeometry.Eye(north, 0);
            System.Numerics.Vector3 forward = SnapshotGeometry.Forward(north);

            System.Numerics.Vector3[] frame = SnapshotGeometry.FrameCorners(north, 0, 30);

            foreach (System.Numerics.Vector3 corner in frame)
            {
                Assert.AreEqual(30, System.Numerics.Vector3.Dot(corner - eye, forward), 1e-3, "in a plane across the view, 30 ogrids ahead");
            }
            Assert.AreEqual(30 * Math.Tan(Math.PI / 6) * 2, System.Numerics.Vector3.Distance(frame[0], frame[1]), 1e-2, "as wide as the field of view says");

            System.Numerics.Vector2[] square = [new(-50, -50), new(150, -50), new(150, 150), new(-50, 150)];
            System.Numerics.Vector2[] clipped = SnapshotGeometry.ClipToMap(square, 100, 100);
            Assert.AreEqual(4, clipped.Length);
            Assert.IsTrue(clipped.All(p => p.X >= -1e-3 && p.X <= 100.001 && p.Y >= -1e-3 && p.Y <= 100.001));
            Assert.AreEqual(0, SnapshotGeometry.ClipToMap([new(200, 200), new(300, 200), new(300, 300)], 100, 100).Length, "wholly outside");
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
