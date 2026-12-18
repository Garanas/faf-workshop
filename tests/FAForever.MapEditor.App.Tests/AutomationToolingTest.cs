using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Threading;
using FAForever.MapEditor.App.Automation;
using FAForever.MapEditor.App.Tools;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.App.Views;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// Automation's tools for checking a change: <c>set</c> a control by its label, <c>focus</c>
    /// on things, read a <c>grid</c>, <c>screenshot</c> one part.
    /// </summary>
    [TestClass]
    public sealed class AutomationToolingTest
    {
        private static async Task<(MainWindow Window, MainViewModel Model, AutomationServer Automation)> Open()
        {
            MainWindow window = new MainWindow { Width = 1280, Height = 800 };
            MainViewModel model = new MainViewModel(new WindowDialogs(window));
            await model.OpenAsync("assets/maps/HardFFA.v0001");
            model.Assets.Use(TestAssets.Catalog());
            window.DataContext = model;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            return (window, model, new AutomationServer(window, model, port: 0));
        }

        private static async Task<JsonObject> Send(AutomationServer automation, string command, JsonObject? arguments = null)
        {
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            JsonObject answer = (JsonObject)await automation.HandleAsync(command, arguments ?? []);
            Dispatcher.UIThread.RunJobs();
            return answer;
        }

        [TestMethod]
        public Task SetChangesControlsByTheirLabelsAsAPersonWould() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            model.SelectTool("terrain.sculpt");
            SculptTool sculpt = model.Tool<SculptTool>();

            JsonObject strength = await Send(automation, "set", new JsonObject { ["label"] = "Height brush strength", ["value"] = 0.3 });
            Assert.AreEqual(0.3, sculpt.Strength, 1e-6, "a slider");
            Assert.IsTrue(strength["set"]!["revealed"]!.GetValue<bool>(), "at 1280 pixels the strength lies behind More, which set opens");

            await Send(automation, "set", new JsonObject { ["label"] = "Height brush mode", ["value"] = "flatten" });
            Assert.AreEqual(HeightBrushMode.Flatten, sculpt.Mode, "a combo box, by the item's text");

            await Send(automation, "set", new JsonObject { ["label"] = "Keep the heights within limits", ["value"] = true });
            Assert.IsTrue(sculpt.Limited, "a check box, clicked");
            JsonObject typed = await Send(automation, "set", new JsonObject { ["label"] = "Lowest height the brush makes", ["value"] = "12" });
            Assert.AreEqual(12, sculpt.MinHeight, 1e-6, $"a text field: typed, Enter and leaving it: {typed["set"]}");
            Assert.AreEqual("12", typed["set"]!["value"]!.GetValue<string>());

            await Send(automation, "set", new JsonObject { ["label"] = "Keep the heights within limits", ["value"] = false });
            Assert.IsFalse(sculpt.Limited);

            JsonObject wrong = (JsonObject)await automation.HandleAsync("set", new JsonObject { ["label"] = "Height brush mode", ["value"] = "dig" })
                .ContinueWith(task => task.IsFaulted ? new JsonObject { ["error"] = task.Exception!.GetBaseException().Message } : task.Result);
            StringAssert.Contains(wrong["error"]!.GetValue<string>(), "Raise", "a wrong item lists the items");
            window.Close();
        });

        [TestMethod]
        public Task GridReadsAnyGridOfTheMap() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            MapDocument document = model.ShownDocument!;

            JsonObject height = (JsonObject)(await Send(automation, "grid", new JsonObject { ["target"] = "heightmap", ["x"] = 100, ["z"] = 60 }))["grid"]!;
            Assert.AreEqual(document.Terrain.Heightmap.GetHeight(100, 60), height["value"]!.GetValue<double>(), 1e-3);

            JsonObject stratum = (JsonObject)(await Send(automation, "grid", new JsonObject { ["target"] = "stratum:1", ["x"] = 100, ["z"] = 60 }))["grid"]!;
            JsonObject mask = await Send(automation, "mask", new JsonObject { ["layer"] = 1, ["x"] = 100, ["z"] = 60 });
            Assert.AreEqual(double.Parse(mask["value"]!.ToJsonString()), stratum["value"]!.GetValue<double>(), "the same as mask");

            JsonObject region = (JsonObject)(await Send(automation, "grid", new JsonObject { ["target"] = "types", ["x0"] = 0, ["z0"] = 0, ["x1"] = 256, ["z1"] = 256, ["step"] = 32 }))["grid"]!;
            Assert.AreEqual(9, ((JsonArray)region["rows"]!).Count, "every 32 ogrids from 0 to 256");
            Assert.IsNotNull(region["mean"]);

            JsonObject water = (JsonObject)(await Send(automation, "grid", new JsonObject { ["target"] = "water:foam", ["x"] = 10, ["z"] = 10 }))["grid"]!;
            Assert.IsNotNull(water["value"]);
            window.Close();
        });

        [TestMethod]
        public Task FocusFramesTheSelectionInBothViews() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            model.View = MapViewTab.Top;
            Marker spawn = model.ShownDocument!.Markers.Spawns[0];
            model.Selection.Set([ObjectRef.Marker(spawn.Id)]);

            JsonObject answer = await Send(automation, "focus", new JsonObject { ["selection"] = true });

            Assert.IsTrue(answer["ran"]!.GetValue<bool>());
            Point centre = window.MapView.Centre;
            Assert.AreEqual(spawn.Position.X, centre.X, 0.5, "the top view centres on it");
            Assert.AreEqual(spawn.Position.Z, centre.Y, 0.5);
            Assert.IsTrue(window.MapView.Zoom > 5, "close enough to see it and its surroundings");
            model.Camera.Update(10);
            Assert.AreEqual(spawn.Position.X, model.Camera.Now.X, 0.5, "the 3D camera goes there");

            Marker other = model.ShownDocument.Markers.Spawns[1];
            await Send(automation, "focus", new JsonObject { ["refs"] = new JsonArray(ObjectRef.Marker(spawn.Id).ToString(), ObjectRef.Marker(other.Id).ToString()) });
            Assert.AreEqual((spawn.Position.X + other.Position.X) / 2, window.MapView.Centre.X, 0.5, "two things: between them");

            await Send(automation, "focus", new JsonObject { ["x"] = 50, ["z"] = 50 });
            Assert.AreEqual(50, model.Camera.Now.X, 0.5, "with a place, the camera's focus as before");
            window.Close();
        });

        [TestMethod]
        public Task AScreenshotOfOnePart() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            model.SelectTool("terrain.sculpt");
            string folder = Path.Combine(Path.GetTempPath(), "faf-map-editor-tests", Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string part in new[] { "options", "inspector", "panel", "dock", "rail", "top" })
                {
                    string file = (await Send(automation, "screenshot", new JsonObject { ["path"] = Path.Combine(folder, $"{part}.png"), ["part"] = part }))["file"]!.GetValue<string>();
                    using Avalonia.Media.Imaging.Bitmap picture = new Avalonia.Media.Imaging.Bitmap(file);
                    Assert.IsTrue(picture.PixelSize.Width > 20 && picture.PixelSize.Width < 1280, $"{part}: a part, not the window ({picture.PixelSize})");
                }
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
            window.Close();
        });

        [TestMethod]
        public Task TheDriverPaintsAStratumOnlyOnTheSlopeOfTheSlopeMap() => HeadlessApp.Run(async () =>
        {
            MainWindow window = new MainWindow { Width = 1280, Height = 800 };
            MainViewModel model = new MainViewModel(new WindowDialogs(window));
            await model.OpenAsync(TestMaps.SlopeProject(degrees: 30));
            window.DataContext = model;
            window.Show();
            EditorDriver editor = EditorDriver.InProcess(new AutomationServer(window, model, port: 0));

            await editor.Send("brush", new JsonObject { ["layer"] = 1, ["radius"] = 128, ["strength"] = 1 });
            await editor.Set("Paint only within a range of slopes", true);
            await editor.Set("Gentlest slope to paint, in degrees", "20");
            await editor.Set("Steepest slope to paint, in degrees", "40");
            await editor.Send("stroke", new JsonObject { ["points"] = new JsonArray(new JsonArray(128f, 64f), new JsonArray(128f, 192f)) });

            Assert.IsTrue(await editor.Grid("stratum:1", 128, 128) > 0, "the ramp (30 degrees) is painted");
            Assert.AreEqual(0, await editor.Grid("stratum:1", 40, 128), "the flat ground is not");
            Assert.AreEqual(0, await editor.Grid("stratum:1", 220, 128));
            window.Close();
        });

        [TestMethod]
        public Task AScreenshotOfTheTopViewShowsEverySpawnAndWhatIsDrawnAfterThem() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            await Send(automation, "run", new JsonObject { ["id"] = "markers.mode" });
            model.View = MapViewTab.Top;
            Dispatcher.UIThread.RunJobs();
            string folder = Path.Combine(Path.GetTempPath(), "faf-map-editor-tests", Guid.NewGuid().ToString("N"));
            try
            {
                int outlinesBefore = FAForever.MapEditor.App.Controls.LabelDrawing.OutlinesDrawn;
                string without = Path.Combine(folder, "without.png");
                await Send(automation, "screenshot", new JsonObject { ["path"] = without, ["map"] = true });

                // the snapshot is drawn after the spawns and their numbers; not selected, so it does not cover them
                await Send(automation, "run", new JsonObject { ["id"] = "snapshot.add" });
                await Send(automation, "run", new JsonObject { ["id"] = "select.none" });
                string with = Path.Combine(folder, "with.png");
                await Send(automation, "screenshot", new JsonObject { ["path"] = with, ["map"] = true });

                // the window's own drawing goes on with glyph runs; only the screenshot draws outlines
                Assert.IsTrue(FAForever.MapEditor.App.Controls.LabelDrawing.OutlinesDrawn > outlinesBefore, "the screenshot drew the army numbers as outlines");
                Assert.IsFalse(FAForever.MapEditor.App.Controls.LabelDrawing.AsOutlines, "and went back to glyph runs");
                using Avalonia.Media.Imaging.Bitmap before = new Avalonia.Media.Imaging.Bitmap(without);
                using Avalonia.Media.Imaging.Bitmap after = new Avalonia.Media.Imaging.Bitmap(with);
                IReadOnlyList<Spawn> spawns = model.ShownDocument!.Markers.Spawns;
                Assert.IsTrue(spawns.Count > 0, "a map with a spawn");
                foreach (Spawn spawn in spawns)
                {
                    Point at = window.MapView.MapToControl(spawn.Position.X, spawn.Position.Z);
                    // somewhere in the circle (radius 10) lies its fill, the spawn's purple
                    bool purple = false;
                    for (int dy = -8; dy <= 8 && !purple; dy += 2)
                    {
                        for (int dx = -8; dx <= 8 && !purple; dx += 2)
                        {
                            Color32 seen = PixelAt(after, (int)at.X + dx, (int)at.Y + dy);
                            purple = seen.Red > seen.Green + 60 && seen.Blue > seen.Green + 60;
                        }
                    }
                    Assert.IsTrue(purple, $"{spawn.Army} is drawn as a purple circle");
                }

                int changed = 0;
                for (int y = 0; y < before.PixelSize.Height; y += 2)
                {
                    for (int x = 0; x < before.PixelSize.Width; x += 2)
                    {
                        changed += PixelAt(before, x, y) != PixelAt(after, x, y) ? 1 : 0;
                    }
                }
                Assert.IsTrue(changed > 40, $"the snapshot's dashed outline and pivot are drawn after the spawns ({changed} pixels differ)");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
            window.Close();
        });

        [TestMethod]
        public Task TheStateShowsThePreviewPageDialogWhileItIsOpenWithItsChoices() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            await Send(automation, "run", new JsonObject { ["id"] = "snapshot.add" });
            await Send(automation, "run", new JsonObject { ["id"] = "snapshot.add" });
            Assert.IsNull((await Send(automation, "state"))["dialog"], "nothing is open");

            await Send(automation, "run", new JsonObject { ["id"] = "generate.previewPage", ["dialog"] = true });
            model.PreviewDialog.TransparentBackground = true;
            model.PreviewDialog.MaxSize = 8192;
            model.PreviewDialog.Snapshots[1].IsChosen = false;

            JsonObject dialog = (await Send(automation, "state"))["dialog"]!.AsObject();
            Assert.AreEqual("previewPage", dialog["kind"]!.GetValue<string>());
            Assert.AreEqual(2, dialog["snapshots"]!.AsArray().Count);
            Assert.IsTrue(dialog["snapshots"]![0]!["chosen"]!.GetValue<bool>());
            Assert.IsFalse(dialog["snapshots"]![1]!["chosen"]!.GetValue<bool>());
            Assert.AreEqual(1, dialog["chosenCount"]!.GetValue<int>());
            Assert.AreEqual("transparent", dialog["background"]!.GetValue<string>());
            Assert.AreEqual(8192, dialog["maxSize"]!.GetValue<int>());
            Assert.IsTrue(dialog["include"]!["water"]!.GetValue<bool>());
            Assert.AreEqual(model.PreviewDialog.Estimate, dialog["estimate"]!.GetValue<string>());

            await model.PreviewDialog.GenerateAsync();
            Assert.AreEqual("Choose the folder the page goes into", (await Send(automation, "state"))["dialog"]!["error"]!.GetValue<string>(), "the error line shows");
            model.ClosePage();
            window.Close();
        });

        [TestMethod]
        public Task TheSnapshotsChipStandsOnTheViewsRowWhileTheMapHasSnapshots() => HeadlessApp.Run(async () =>
        {
            (MainWindow window, MainViewModel model, AutomationServer automation) = await Open();
            Avalonia.Controls.Control Chip(string name) => UiTree.Find(window, name)!;

            Assert.IsTrue(FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(Chip("Show Snapshots")), "without snapshots it lies behind More");
            Assert.IsFalse(FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(Chip("Show 3D camera")));

            await Send(automation, "run", new JsonObject { ["id"] = "snapshot.add" });
            Dispatcher.UIThread.RunJobs();
            Avalonia.Controls.Control chip = Chip("Show Snapshots");
            Assert.IsFalse(FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(chip), "with one it stands on the row");
            Assert.IsFalse(FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(Chip("Show Sketch")) || FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(Chip("Show Markers")));

            await Send(automation, "run", new JsonObject { ["id"] = "snapshot.remove" });
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(FAForever.MapEditor.App.Controls.ToolRow.IsInOverflow(Chip("Show Snapshots")), "and goes back behind More with the last one");
            window.Close();
        });

        [TestMethod]
        public void ThePictureOfAPartIsCutInPixelsAtAnyRenderScaling()

        {
            Rect part = new Rect(100, 50, 200, 80);

            Assert.AreEqual(part, AutomationServer.PictureRect(part, 1));
            Assert.AreEqual(new Rect(300, 150, 600, 240), AutomationServer.PictureRect(part, 3), "300 percent: three pixels to a unit");
            Assert.AreEqual(new Rect(125, 62.5, 250, 100), AutomationServer.PictureRect(part, 1.25));
        }

        private static Color32 PixelAt(Avalonia.Media.Imaging.Bitmap picture, int x, int y)
        {
            // a bitmap reads back as BGRA whatever it was saved as
            byte[] pixel = new byte[4];
            System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                picture.CopyPixels(new PixelRect(x, y, 1, 1), pinned.AddrOfPinnedObject(), pixel.Length, 4);
            }
            finally
            {
                pinned.Free();
            }
            return new Color32(pixel[3], pixel[2], pixel[1], pixel[0]);
        }
    }
}
