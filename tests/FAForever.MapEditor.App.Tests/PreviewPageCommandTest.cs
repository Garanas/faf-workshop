using System.Text.Json.Nodes;
using FAForever.MapEditor.App.Commands;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// Generate, Preview page (user story M-11): the page and its pictures written into a folder the
    /// map maker chooses, the map itself unchanged.
    /// </summary>
    [TestClass]
    public class PreviewPageCommandTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001";

        private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "preview-page");

        [TestMethod]
        public async Task WritesThePageIntoTheFolderGivenAndLeavesTheMapAsItWas()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            int steps = model.History.Count;
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));

            CommandRun run = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder }, interactive: false);

            Assert.IsTrue(run.Ran, run.Why);
            string page = Path.Combine(folder, "index.html");
            Assert.AreEqual(Path.GetFullPath(page), run.Result);
            StringAssert.Contains(File.ReadAllText(page), "<h1>HardFFA");
            Assert.AreEqual(21, Directory.GetFiles(Path.Combine(folder, "assets")).Length, "seven pictures at three sizes");
            Assert.AreEqual(steps, model.History.Count, "no step of undo");
            Assert.IsFalse(model.Map!.Session.IsModified);
            Assert.AreEqual(Path.GetFullPath(folder), model.PreviewPageFolder, "the dialog starts there next time");
            StringAssert.StartsWith(model.Status, "Generated the preview page");
        }

        /// <summary>
        /// Writes the files a render makes (empty ones) as the renderer names them, and can stop after a number of renders.
        /// </summary>
        private sealed class ViewRenderer : IMapRenderer
        {
            public List<(RenderRequest Request, string Stem)> Renders { get; } = [];

            public bool IsReady => true;

            public Func<int, bool>? CancelAfter { get; init; }

            public Task<RenderResult> RenderMapAsync(RenderRequest request, string stem, IProgress<RenderProgress>? progress, CancellationToken cancel)
            {
                Renders.Add((request, stem));
                progress?.Report(new RenderProgress("drawing", 1, 4));
                List<RenderFile> files = [];
                Directory.CreateDirectory(Path.GetDirectoryName(stem)!);
                (int largestWidth, int largestHeight) = (request.Width, request.Height);
                string print = RenderSizes.FileName(stem, largestWidth, largestHeight, print: true);
                File.WriteAllBytes(print, new byte[100]);
                files.Add(new RenderFile(print, largestWidth, largestHeight, "png", 100));
                foreach ((int width, int height) in RenderSizes.WebOf(request.Width, request.Height))
                {
                    string path = RenderSizes.FileName(stem, width, height, print: false);
                    File.WriteAllBytes(path, new byte[100]);
                    files.Add(new RenderFile(path, width, height, "webp", 100));
                }
                if (CancelAfter?.Invoke(Renders.Count) == true)
                {
                    foreach (RenderFile file in files)
                    {
                        File.Delete(file.Path);
                    }
                    throw new OperationCanceledException();
                }
                return Task.FromResult(new RenderResult(files, TimeSpan.FromSeconds(1), 4, 1024, true, TimeSpan.Zero, 0));
            }
        }

        private static async Task<MainViewModel> OpenWithSnapshotsAsync(IMapRenderer renderer)
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            model.MapRenderer = renderer;
            await model.Commands.RunAsync("snapshot.add", new JsonObject { ["name"] = "Over the valley", ["frame"] = "16:9" }, false);
            await model.Commands.RunAsync("snapshot.add", new JsonObject { ["name"] = "Harbour & docks", ["frame"] = "A", ["portrait"] = true }, false);
            return model;
        }

        [TestMethod]
        public async Task EachChosenSnapshotIsRenderedIntoTheViewsFolderAndListedOnThePage()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            int steps = model.History.Count;

            CommandRun run = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject
            {
                ["folder"] = folder, ["maxSize"] = 4096, ["include"] = "water,props", ["background"] = "transparent",
            }, interactive: false);

            Assert.IsTrue(run.Ran, run.Why);
            Assert.AreEqual(2, renderer.Renders.Count);
            RenderRequest first = renderer.Renders[0].Request;
            Assert.AreEqual(4096, first.LongSide);
            Assert.AreEqual(16f / 9, first.Aspect, 1e-5f);
            Assert.AreEqual(RenderLayers.Water | RenderLayers.Props, first.Include);
            Assert.AreEqual(RenderBackground.Transparent, first.Background);
            Assert.IsTrue(renderer.Renders[1].Request.Aspect < 1, "the portrait frame stands");
            Assert.AreEqual(Path.Combine(folder, "assets", "views", "harbour-docks"), renderer.Renders[1].Stem);
            string page = File.ReadAllText(Path.Combine(folder, "index.html"));
            StringAssert.Contains(page, "<h2>Views</h2>");
            StringAssert.Contains(page, "assets/views/over-the-valley-4096.png");
            StringAssert.Contains(page, "assets/views/over-the-valley-2048.webp 2048w");
            StringAssert.Contains(page, "alt=\"Harbour &amp; docks\"");
            StringAssert.Contains(model.Status, "with 2 views");
            Assert.IsFalse(model.IsRendering);
            Assert.AreEqual(steps, model.History.Count, "the render and the page make no step");
        }

        [TestMethod]
        public async Task OnlyTheSnapshotsNamedGetPicturesAndAStalerLargerFileIsRemoved()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            string stale = Path.Combine(folder, "assets", "views", "harbour-docks-16384.png");
            Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
            File.WriteAllBytes(stale, [1]);

            await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["snapshots"] = "2", ["maxSize"] = 2048 }, false);

            Assert.AreEqual(1, renderer.Renders.Count);
            Assert.IsFalse(File.Exists(stale));
            string page = File.ReadAllText(Path.Combine(folder, "index.html"));
            Assert.IsFalse(page.Contains("over-the-valley", StringComparison.Ordinal));

            await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["snapshots"] = "" }, false);
            Assert.IsFalse(File.ReadAllText(Path.Combine(folder, "index.html")).Contains("<h2>Views</h2>", StringComparison.Ordinal), "none chosen: a page as without snapshots");
        }

        [TestMethod]
        public async Task RegeneratingRemovesThePicturesOfEarlierGenerationsTheNewPageDoesNotUse()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            string views = Path.Combine(folder, "assets", "views");

            await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["maxSize"] = 4096 }, false);
            string[] first = Directory.GetFiles(views).Select(Path.GetFileName).Order().ToArray()!;
            File.WriteAllText(Path.Combine(views, "notes.txt"), "mine");
            File.WriteAllText(Path.Combine(views, "logo.png"), "mine");
            await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["snapshots"] = "2", ["maxSize"] = 2048 }, false);

            string[] left = Directory.GetFiles(views).Select(Path.GetFileName).Order().ToArray()!;
            Assert.IsTrue(first.Length > left.Length - 2);
            CollectionAssert.IsSubsetOf(left.Where(name => name is not ("notes.txt" or "logo.png")).ToArray(), first.Concat(Directory.GetFiles(views).Select(Path.GetFileName)).ToArray());
            Assert.IsFalse(left.Any(name => name.Contains("4096", StringComparison.Ordinal)), "the earlier largest size is gone");
            Assert.IsTrue(left.Contains("notes.txt") && left.Contains("logo.png"), "files not named as pictures of a view stay");
            string page = File.ReadAllText(Path.Combine(folder, "index.html"));
            foreach (string name in left.Where(name => name.Contains("-2048", StringComparison.Ordinal) || name.Contains("-1024", StringComparison.Ordinal)))
            {
                StringAssert.Contains(page, name);
            }
        }

        [TestMethod]
        public async Task TheSnapshotsAreNamedAsAJsonListToo()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));

            CommandRun list = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject
            {
                ["folder"] = folder,
                ["snapshots"] = new JsonArray(2),
                ["maxSize"] = 2048,
            }, false);

            Assert.IsTrue(list.Ran, list.Why);
            Assert.AreEqual(1, renderer.Renders.Count, "only snapshot 2");
            Assert.AreEqual(Path.Combine(folder, "assets", "views", "harbour-docks"), renderer.Renders[0].Stem);

            CommandRun none = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["snapshots"] = new JsonArray() }, false);
            Assert.IsTrue(none.Ran, none.Why);
            Assert.AreEqual(1, renderer.Renders.Count, "an empty list: no pictures");
            CommandRun bad = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["snapshots"] = new JsonArray(true) }, false);
            Assert.IsFalse(bad.Ran, "a list of numbers");
        }

        [TestMethod]
        public async Task CancellingEndsTheWholeGenerationAndLeavesNoViewFileAndNoNewPage()
        {
            ViewRenderer renderer = new ViewRenderer { CancelAfter = count => count == 2 };
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));

            CommandRun run = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder, ["maxSize"] = 2048 }, false);

            Assert.IsTrue(run.Ran, run.Why);
            Assert.IsNull(run.Result);
            Assert.AreEqual(2, renderer.Renders.Count);
            Assert.IsFalse(File.Exists(Path.Combine(folder, "index.html")));
            Assert.AreEqual(0, Directory.GetFiles(Path.Combine(folder, "assets", "views")).Length, "the first snapshot's files go too");
            Assert.AreEqual("Generating the preview page was cancelled", model.Status);
            Assert.IsFalse(model.ShowsRenderProgress);
        }

        [TestMethod]
        public async Task ThePersonGetsTheDialogAndItsChoicesAreRememberedInTheMapWithoutAStepOfUndo()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = await OpenWithSnapshotsAsync(renderer);
            int steps = model.History.Count;

            Assert.IsTrue(await model.Commands.RunAsync("generate.previewPage"), "a person's run opens the dialog");
            PreviewPageDialogViewModel dialog = model.PreviewDialog;
            Assert.IsTrue(dialog.IsOpen);
            Assert.AreEqual("previewPage", model.OpenPageName);
            Assert.AreEqual(2, dialog.Snapshots.Count);
            Assert.IsTrue(dialog.Snapshots.All(snapshot => snapshot.IsChosen), "every snapshot at first");
            Assert.IsTrue(dialog.Is16K && dialog.Water && dialog.Sky && !dialog.TransparentBackground);
            StringAssert.Contains(dialog.Estimate, "picture files");

            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            dialog.Folder = folder;
            dialog.Snapshots[0].IsChosen = false;
            dialog.Is4K = true;
            dialog.Props = false;
            dialog.TransparentBackground = true;
            string? page = await dialog.GenerateAsync();

            Assert.IsNotNull(page);
            Assert.IsFalse(dialog.IsOpen);
            Assert.AreEqual(1, renderer.Renders.Count);
            Assert.AreEqual(4096, renderer.Renders[0].Request.LongSide);
            Assert.AreEqual(steps, model.History.Count, "remembering is no step of undo");
            Assert.IsTrue(model.Map!.Session.IsModified, "the map is saved with them");
            PreviewPageChoices kept = model.ShownDocument!.PreviewPage!;
            CollectionAssert.AreEqual(new[] { 2 }, kept.Snapshots!.Value.ToArray());
            Assert.AreEqual((4096, PreviewBackground.Transparent), (kept.MaxSize, kept.Background));
            Assert.IsFalse(kept.Include.HasFlag(PreviewLayers.Props));
            Assert.AreEqual(Path.GetFullPath(folder), kept.Folder is null ? null : Path.GetFullPath(kept.Folder));

            model.PreviewDialog.Open();
            Assert.IsTrue(dialog.Is4K && !dialog.Props && dialog.TransparentBackground && !dialog.Snapshots[0].IsChosen && dialog.Snapshots[1].IsChosen);
            Assert.AreEqual(folder, dialog.Folder, "the folder used last");
        }

        [TestMethod]
        public async Task TheDialogAsksForAFolderAndSaysWhenThereAreNoSnapshots()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            model.PreviewDialog.Open();

            Assert.IsTrue(model.PreviewDialog.HasNoSnapshots);
            Assert.AreEqual("", model.PreviewDialog.Estimate);
            Assert.IsNull(await model.PreviewDialog.GenerateAsync());
            StringAssert.Contains(model.PreviewDialog.Error, "folder");
            Assert.IsTrue(model.PreviewDialog.IsOpen, "it stays open to be corrected");
        }

        [TestMethod]
        public async Task TheDialogClearsItsErrorWithTheFolderTurnsTheSkyOffWithATransparentBackgroundAndFlagsASnapshotWithoutGround()
        {
            MainViewModel model = await OpenWithSnapshotsAsync(new ViewRenderer());
            await model.Commands.RunAsync("snapshot.add", new JsonObject { ["name"] = "Far away" }, false);
            int far = model.ShownDocument!.Snapshots.Single(snapshot => snapshot.Name == "Far away").Id;
            await model.Commands.RunAsync("snapshot.set", new JsonObject { ["id"] = far, ["x"] = -3000, ["z"] = 6000, ["distance"] = 40, ["pitch"] = 10 }, false);
            PreviewPageDialogViewModel dialog = model.PreviewDialog;
            dialog.Open();

            Assert.IsNull(await dialog.GenerateAsync());
            Assert.IsNotNull(dialog.Error);
            dialog.Folder = Path.Combine(Root, "typed");
            Assert.IsNull(dialog.Error, "the error is about the folder: it goes when the folder changes");

            Assert.IsTrue(dialog.ShowsSky);
            dialog.TransparentBackground = true;
            Assert.IsFalse(dialog.ShowsSky, "no sky is drawn behind a transparent map");
            Assert.IsFalse(dialog.SkyBackground);
            dialog.TransparentBackground = false;
            Assert.IsTrue(dialog.ShowsSky, "the choice comes back with the map's sky");

            Assert.IsTrue(dialog.Snapshots.Single(snapshot => snapshot.Id == far).SeesNoGround);
            Assert.IsFalse(dialog.Snapshots.Where(snapshot => snapshot.Id != far).Any(snapshot => snapshot.SeesNoGround));
        }

        [TestMethod]
        public void TheEstimateCountsFilesBytesAndTiles()
        {
            PreviewPageEstimate sixteenK = PreviewPageEstimate.Of([1.5], 16384);

            Assert.AreEqual(5, sixteenK.Files, "the PNG and the WebPs 8192 to 1024");
            Assert.AreEqual(48, sixteenK.Tiles);
            Assert.IsTrue(sixteenK.Bytes is > 150_000_000 and < 250_000_000, sixteenK.Bytes.ToString());
            Assert.AreEqual(0, PreviewPageEstimate.Of([], 4096).Files);
            Assert.AreEqual(4, PreviewPageEstimate.Of([1.5], 4096).Files, "the PNG and the WebPs 4096, 2048 and 1024: the largest size has both");
            Assert.AreEqual(3, PreviewPageEstimate.Of([1.5], 2048).Files, "the PNG and the WebPs 2048 and 1024");
        }

        [TestMethod]
        public void SlugsAreFileNamesAndStayUnique()
        {
            HashSet<string> taken = [];

            Assert.AreEqual("harbour-docks", PreviewViewNames.Slug("Harbour & docks", taken));
            Assert.AreEqual("harbour-docks-2", PreviewViewNames.Slug("harbour docks", taken));
            Assert.AreEqual("cafe", PreviewViewNames.Slug("Café", taken));
            Assert.AreEqual("view", PreviewViewNames.Slug("???", taken));
        }

        [TestMethod]
        public async Task RenderNowRendersTheCameraAsItIsToTheFileNamedAndRemembersTheSize()
        {
            ViewRenderer renderer = new ViewRenderer();
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            model.MapRenderer = renderer;
            model.Camera.Look(120, 90, 200, 20, 45);
            string stem = Path.Combine(Root, Guid.NewGuid().ToString("N"), "now");

            CommandRun run = await model.Commands.TryRunAsync("view.renderNow", new JsonObject { ["path"] = stem + ".png", ["size"] = 2048 }, false);

            Assert.IsTrue(run.Ran, run.Why);
            RenderRequest request = renderer.Renders.Single().Request;
            Assert.AreEqual((120f, 90f, 200f, 20f, 45f, 2048), (request.X, request.Z, request.Distance, request.Yaw, request.Pitch, request.LongSide));
            Assert.AreEqual(2048, model.LastRenderNowSize);
            Assert.IsTrue(File.Exists(stem + "-2048.png"));

            CommandRun quiet = await model.Commands.TryRunAsync("view.renderNow", [], false);
            Assert.IsFalse(quiet.Ran, "automation names the file");
            StringAssert.Contains(quiet.Why, "path");
        }

        /// <summary>
        /// Answers the size question with the texts given in turn and the save dialog with a file.
        /// </summary>
        private sealed class SizeAnswers(string saveTo, params string?[] sizes) : IEditorDialogs
        {
            private readonly Queue<string?> _sizes = new Queue<string?>(sizes);

            public List<string> Messages { get; } = [];

            public string? SaveTitle { get; private set; }

            public Task<string?> PickFolderAsync(string title, string? startIn = null) => Task.FromResult<string?>(null);

            public Task<SaveChoice> AskToSaveChangesAsync(string mapName) => Task.FromResult(SaveChoice.Cancel);

            public Task<(int Button, string Text)?> AskTextAsync(string title, string message, string label, string text, IReadOnlyList<string> buttons)
            {
                Messages.Add(message);
                return Task.FromResult<(int, string)?>(_sizes.Dequeue() is string answer ? (0, answer) : null);
            }

            public Task<string?> PickSaveFileAsync(string title, string suggestedName, IReadOnlyList<string> extensions, string? startIn = null)
            {
                SaveTitle = title;
                return Task.FromResult<string?>(saveTo);
            }
        }

        [TestMethod]
        public async Task RenderNowAsksAPersonForTheLongSideAndKeepsItForTheSession()
        {
            ViewRenderer renderer = new ViewRenderer();
            string stem = Path.Combine(Root, Guid.NewGuid().ToString("N"), "now");
            SizeAnswers answers = new SizeAnswers(stem + ".png", "banana", "8192", null);
            MainViewModel model = new MainViewModel(answers);
            await model.OpenAsync(HardFfa);
            model.MapRenderer = renderer;

            CommandRun run = await model.Commands.TryRunAsync("view.renderNow", [], interactive: true);

            Assert.IsTrue(run.Ran, run.Why);
            Assert.AreEqual(8192, renderer.Renders.Single().Request.LongSide);
            Assert.AreEqual(8192, model.LastRenderNowSize);
            StringAssert.Contains(answers.SaveTitle, "long side");
            StringAssert.Contains(answers.Messages[1], "whole number", "a wrong answer is asked again with why");

            await model.Commands.TryRunAsync("view.renderNow", [], interactive: true);
            Assert.AreEqual(1, renderer.Renders.Count, "cancelling the size renders nothing");
            Assert.AreEqual(8192, model.LastRenderNowSize);
        }

        [TestMethod]
        public async Task AsksForAFolderOnlyWithAPerson()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);

            CommandRun run = await model.Commands.TryRunAsync("generate.previewPage", [], interactive: false);

            Assert.IsFalse(run.Ran);
            StringAssert.Contains(run.Why, "folder");
        }

        [TestMethod]
        public async Task AutomationWithoutAFolderUsesTheFolderUsedLast()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            string folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
            await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["folder"] = folder }, interactive: false);

            CommandRun again = await model.Commands.TryRunAsync("generate.previewPage", new JsonObject { ["maxSize"] = 2048 }, interactive: false);

            Assert.IsTrue(again.Ran, again.Why);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(folder, "index.html")), again.Result);
        }
    }
}
