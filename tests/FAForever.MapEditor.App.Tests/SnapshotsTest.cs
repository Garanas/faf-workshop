using System.Text.Json.Nodes;
using FAForever.MapEditor.App.Commands;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// The map's snapshots (user story V-6): the commands that make, change, look through, update and
    /// remove them, their selection, move and turn as things of the map, and the overlay.
    /// </summary>
    [TestClass]
    public sealed class SnapshotsTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001";

        private static async Task<MainViewModel> Open()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            model.SelectMode("map");
            model.SelectTool("map.select");
            return model;
        }

        private static Task<CommandRun> Run(MainViewModel model, string id, JsonObject? arguments = null) =>
            model.Commands.RunAsync(id, arguments ?? [], false);

        private static Snapshot Only(MainViewModel model) => model.ShownDocument!.Snapshots.Single();

        [TestMethod]
        public async Task ASnapshotIsMadeFromTheCameraAsItIsAndSelected()
        {
            MainViewModel model = await Open();
            model.Camera.Look(100, 80, 150, 30, 40);

            CommandRun run = await Run(model, "snapshot.add");

            Assert.AreEqual(1, run.Result);
            Snapshot snapshot = Only(model);
            Assert.AreEqual(("Snapshot 1", 100.0, 80.0, 150.0, 30.0, 40.0), (snapshot.Name, snapshot.X, snapshot.Z, snapshot.Distance, snapshot.Yaw, snapshot.Pitch));
            Assert.AreEqual((SnapshotFrame.ThreeByTwo, false, 60.0), (snapshot.Frame, snapshot.Portrait, snapshot.FieldOfView));
            CollectionAssert.AreEqual(new[] { ObjectRef.Snapshot(1) }, model.Selection.Items.ToArray());
            Assert.AreEqual("Add the snapshot Snapshot 1", model.Map!.Session.History.Last().Description);

            Assert.IsTrue((await Run(model, "edit.undo")).Ran);
            Assert.IsTrue(model.ShownDocument!.Snapshots.IsEmpty);
            Assert.IsTrue(model.Selection.IsEmpty, "a snapshot that went away is no longer selected");
        }

        [TestMethod]
        public async Task TheFrameOfANewSnapshotIsTheLastChosenInTheSession()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add", new JsonObject { ["frame"] = "16:9", ["portrait"] = true, ["name"] = "Cliffs" });
            await Run(model, "snapshot.add");
            Assert.AreEqual((SnapshotFrame.SixteenByNine, true), (model.ShownDocument!.Snapshots[1].Frame, model.ShownDocument.Snapshots[1].Portrait));
            Assert.AreEqual("Cliffs", model.ShownDocument.Snapshots[0].Name);

            await Run(model, "snapshot.set", new JsonObject { ["id"] = 2, ["frame"] = "a", ["portrait"] = false });
            await Run(model, "snapshot.add");

            Assert.AreEqual((SnapshotFrame.A, false), (model.ShownDocument.Snapshots[2].Frame, model.ShownDocument.Snapshots[2].Portrait));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.add", new JsonObject { ["frame"] = "5:4" }));
        }

        [TestMethod]
        public async Task EachFieldIsSetByACommandAsOneStepOfUndoAndARefusedValueIsNoStep()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");

            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["pitch"] = 25, ["distance"] = 300, ["fieldOfView"] = 40, ["yaw"] = 90, ["name"] = "Valley" });
            Snapshot snapshot = Only(model);
            Assert.AreEqual(("Valley", 25.0, 300.0, 40.0, 90.0), (snapshot.Name, snapshot.Pitch, snapshot.Distance, snapshot.FieldOfView, snapshot.Yaw));
            Assert.AreEqual("Change the snapshot Snapshot 1", model.Map!.Session.History.Last().Description);

            int steps = model.Map.Session.History.Count;
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["pitch"] = 5 }));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["pitch"] = 91 }));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["fieldOfView"] = 130 }));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["name"] = " " }));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.set", new JsonObject { ["id"] = 9, ["pitch"] = 30 }));
            Assert.AreEqual(steps, model.Map.Session.History.Count);

            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["pitch"] = 30 });
            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["pitch"] = 35 });
            Assert.AreEqual(steps + 1, model.Map.Session.History.Count, "the same field typed again is one step");
            await Run(model, "edit.undo");
            Assert.AreEqual(25, Only(model).Pitch);
        }

        [TestMethod]
        public async Task LookingThroughPutsTheCameraThereUntilItMoves()
        {
            MainViewModel model = await Open();
            model.Camera.Look(100, 80, 150, 30, 40);
            await Run(model, "snapshot.add");
            model.Camera.Look(10, 10, 500, 0, 90);
            Assert.IsNull(model.LookedSnapshot);

            await Run(model, "snapshot.look", new JsonObject { ["id"] = 1 });

            (float x, float z, float distance, float yaw, float pitch) = model.Camera.Now;
            Assert.AreEqual((100f, 80f, 150f, 30f, 40f), (x, z, distance, yaw, pitch));
            Assert.AreEqual(1, model.LookedSnapshot?.Id);
            model.Camera.Look(x: 120);
            Assert.IsNull(model.LookedSnapshot, "the bars go once the camera moves");
            await Run(model, "snapshot.look");
            Assert.AreEqual(1, model.LookedSnapshot?.Id, "none named, the selected one");
        }

        [TestMethod]
        public async Task LookingThroughUsesTheSnapshotsFieldOfViewUntilTheCameraMoves()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add", new JsonObject { ["frame"] = "2:1" });
            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["fieldOfView"] = 30 });
            model.Camera.Aspect = 2;

            await Run(model, "snapshot.look");
            model.SyncLookFieldOfView();

            Assert.AreEqual(30, model.Camera.ViewFieldOfView, 1e-3, "a view as wide as the frame has the snapshot's field of view");
            model.Camera.Aspect = 1;
            model.SyncLookFieldOfView();
            Assert.AreEqual(2 * Math.Atan(Math.Tan(Math.PI * 30 / 360) * 2) * 180 / Math.PI, model.Camera.ViewFieldOfView, 1e-3,
                "a narrower view shows the frame's whole width");
            model.Camera.Look(x: 5);
            model.SyncLookFieldOfView();
            Assert.AreEqual(60, model.Camera.ViewFieldOfView, "back to 60 once the camera moved away");
        }

        [TestMethod]
        public async Task UpdatingFromTheViewWritesTheCameraIntoTheSnapshotAndKeepsItsFrame()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add", new JsonObject { ["frame"] = "2:1" });
            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["fieldOfView"] = 35 });
            model.Camera.Look(55, 66, 222, 120, 33);

            await Run(model, "snapshot.fromView", new JsonObject { ["id"] = 1 });

            Snapshot snapshot = Only(model);
            Assert.AreEqual((55.0, 66.0, 222.0, 120.0, 33.0), (snapshot.X, snapshot.Z, snapshot.Distance, snapshot.Yaw, snapshot.Pitch));
            Assert.AreEqual((SnapshotFrame.TwoByOne, 35.0), (snapshot.Frame, snapshot.FieldOfView));
        }

        [TestMethod]
        public async Task RemovingASnapshotIsOneStepOfUndo()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");
            await Run(model, "snapshot.add");

            await Run(model, "snapshot.remove", new JsonObject { ["id"] = 1 });
            Assert.AreEqual(2, Only(model).Id);

            await Run(model, "edit.undo");
            Assert.AreEqual(2, model.ShownDocument!.Snapshots.Length);
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => Run(model, "snapshot.remove", new JsonObject { ["id"] = 7 }));
        }

        [TestMethod]
        public async Task SelectedSnapshotsMoveAndTurnLikeOtherThingsEachInOneStep()
        {
            MainViewModel model = await Open();
            model.Camera.Look(100, 80, 150, 30, 40);
            await Run(model, "snapshot.add");
            await Run(model, "select.set", new JsonObject { ["refs"] = new JsonArray("snapshot:1") });
            int steps = model.Map!.Session.History.Count;

            await Run(model, "edit.nudge", new JsonObject { ["dx"] = 8, ["dz"] = -2 });
            Assert.AreEqual((108.0, 78.0), (Only(model).X, Only(model).Z), "the pivot shifts over the ground");
            Assert.AreEqual(30, Only(model).Yaw);

            await Run(model, "edit.rotate", new JsonObject { ["degrees"] = 90 });
            Assert.AreEqual(108.0, Only(model).X, 1e-9, "about its own pivot the pivot stays");
            Assert.AreEqual(300, Only(model).Yaw, 1e-3, "clockwise in the top view turns the yaw down");

            await Run(model, "edit.place", new JsonObject { ["x"] = 50, ["z"] = 60 });
            Assert.AreEqual((50.0, 60.0), (Only(model).X, Only(model).Z));
            Assert.AreEqual(3, model.Map.Session.History.Count - steps, "each change is a step");

            await Run(model, "edit.undo");
            Assert.AreEqual((108.0, 78.0), (Only(model).X, Only(model).Z));
            await Run(model, "edit.undo");
            Assert.AreEqual(30, Only(model).Yaw, 1e-3);
            Assert.AreEqual("snapshot:1", model.Selection.Items.Single().ToString());
        }


        [TestMethod]
        public async Task ANewSnapshotTakesTheShapeOfTheOneEditedLastWholeAndTypedValuesOutOfRangeClampToTheirEnds()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");
            await Run(model, "snapshot.add");
            await Run(model, "snapshot.set", new JsonObject { ["id"] = 1, ["frame"] = "A", ["portrait"] = true });
            await Run(model, "snapshot.set", new JsonObject { ["id"] = 2, ["frame"] = "2:1" });

            Assert.AreEqual((SnapshotFrame.TwoByOne, false), (model.LastSnapshotFrame, model.LastSnapshotPortrait), "snapshot 2 is landscape");

            await Run(model, "select.set", new JsonObject { ["refs"] = new JsonArray("snapshot:1") });
            SnapshotSelection section = model.Selection.Inspector.Sections.OfType<SnapshotSelection>().Single();
            NumberSetting Field(string label) => (NumberSetting)section.Fields.Settings.Single(setting => setting.Label == label);
            Field("Pitch").Text = "5";
            Field("Field of view").Text = "200";
            Field("Distance").Text = "-20";
            Snapshot typed = model.ShownDocument!.FindSnapshot(1)!;
            Assert.AreEqual((Snapshot.MinPitch, Snapshot.MaxFieldOfView, Snapshot.MinDistance), (typed.Pitch, typed.FieldOfView, typed.Distance));
        }

        [TestMethod]
        public async Task HidingTheSnapshotsOverlayDeselectsThem()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");
            Assert.AreEqual(1, model.Selection.Items.Length);

            await Run(model, "view.overlay.snapshots", new JsonObject { ["on"] = false });

            Assert.IsTrue(model.Selection.IsEmpty);
        }

        [TestMethod]
        public async Task APastedSnapshotLiesApartFromItsOriginal()
        {
            MainViewModel model = await Open();
            model.Camera.Look(100, 80, 150, 30, 40);
            await Run(model, "snapshot.add");
            await Run(model, "edit.copy");

            await Run(model, "edit.paste");

            Snapshot[] both = [.. model.ShownDocument!.Snapshots];
            Assert.AreEqual(2, both.Length);
            Assert.IsTrue(Math.Abs(both[1].X - both[0].X) + Math.Abs(both[1].Z - both[0].Z) > 1);
        }
        [TestMethod]
        public async Task ASelectedSnapshotShowsItsFieldsInTheInspectorAndAFieldTypedChangesIt()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");

            SelectionInspector inspector = model.Selection.Inspector;
            SnapshotSelection section = inspector.Sections.OfType<SnapshotSelection>().Single();

            Assert.IsTrue(section.IsSingle);
            Assert.AreEqual("Snapshot 1", inspector.Title);
            Assert.AreEqual("1 snapshot", section.Title);
            Setting pitch = section.Fields.Settings.Single(setting => setting.Label == "Pitch");
            ((NumberSetting)pitch).Text = "20";
            Assert.AreEqual(20, Only(model).Pitch);
            ((ChoiceSetting)section.Fields.Settings.Single(setting => setting.Label == "Frame")).Chosen = "4:3";
            Assert.AreEqual(SnapshotFrame.FourByThree, Only(model).Frame);
            ((BoolSetting)section.Fields.Settings.Single(setting => setting.Label == "Portrait")).IsOn = true;
            Assert.IsTrue(Only(model).Portrait);
        }

        [TestMethod]
        public async Task TheSnapshotsOverlayIsOnAndAHiddenSnapshotIsNotPicked()
        {
            MainViewModel model = await Open();
            Assert.IsTrue(model.Overlays.Single(overlay => overlay.Id == "snapshots").IsOn, "on by default");
            model.Camera.Look(100, 80, 150, 30, 40);
            await Run(model, "snapshot.add");
            await Run(model, "select.none");

            Assert.IsTrue(model.SelectableKinds.HasFlag(ObjectKinds.Snapshots));
            Assert.AreEqual(ObjectRef.Snapshot(1), model.PickAt(102, 81, 1));

            await Run(model, "view.overlay.snapshots", new JsonObject { ["on"] = false });
            Assert.IsFalse(model.SelectableKinds.HasFlag(ObjectKinds.Snapshots));
            Assert.IsNull(model.PickAt(102, 81, 1));
            await Run(model, "view.overlay.snapshots");
            Assert.IsTrue(model.ShowSnapshots);
        }

        [TestMethod]
        public async Task DeletingTheSelectionRemovesSnapshotsAndTheSymmetryNeverMirrorsThem()
        {
            MainViewModel model = await Open();
            await Run(model, "snapshot.add");
            await Run(model, "snapshot.add");
            Assert.IsTrue(model.PartnersOf(model.ShownDocument!, [ObjectRef.Snapshot(1)]).IsEmpty);

            await Run(model, "select.set", new JsonObject { ["refs"] = new JsonArray("snapshot:1") });
            await Run(model, "edit.delete");

            Assert.AreEqual(2, Only(model).Id);
            await Run(model, "edit.undo");
            Assert.AreEqual(2, model.ShownDocument.Snapshots.Length);
        }

        [TestMethod]
        public async Task TheMapsSnapshotsAreInTheMenusAndAnotherMapEndsLookingThroughOne()
        {
            MainViewModel model = await Open();
            Assert.IsTrue(Menus.Bar.Single(menu => menu.Title == "View").Items.Contains("snapshot.add"));
            Assert.AreEqual("Ctrl+Shift+N", model.Commands.All.Single(command => command.Id == "snapshot.add").Gesture);
            await Run(model, "snapshot.add");
            await Run(model, "snapshot.look");
            Assert.IsNotNull(model.LookedSnapshot);

            await model.OpenAsync(HardFfa);

            Assert.IsNull(model.LookedSnapshotId);
            Assert.IsTrue(model.ShownDocument!.Snapshots.IsEmpty);
        }
    }
}
