using System.Text.Json.Nodes;
using FAForever.MapEditor.App.Commands;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.App.ViewModels;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// The render command (user story M-12) as far as the headless window goes: the request it makes from the
    /// arguments, the 3D tab shown meanwhile and the progress. What the card draws is checked in a running editor.
    /// </summary>
    [TestClass]
    public class RenderCommandTest
    {
        private const string HardFfa = "assets/maps/HardFFA.v0001";

        private sealed class FakeRenderer : IMapRenderer
        {
            public RenderRequest? Request { get; private set; }

            public string? Stem { get; private set; }

            public bool IsReady { get; set; } = true;

            public TaskCompletionSource Release { get; } = new TaskCompletionSource();

            public Task<RenderResult> RenderMapAsync(RenderRequest request, string stem, IProgress<RenderProgress>? progress, CancellationToken cancel)
            {
                Request = request;
                Stem = stem;
                progress?.Report(new RenderProgress("drawing", 1, 4));
                return Release.Task.ContinueWith(_ => new RenderResult(
                    [new RenderFile(stem + "-2048.png", request.Width, request.Height, "png", 10)],
                    TimeSpan.FromSeconds(2), 4, 1024, true, TimeSpan.FromSeconds(0.5), 123_000_000), cancel);
            }
        }

        private static async Task<(MainViewModel Model, FakeRenderer Renderer)> OpenAsync()
        {
            MainViewModel model = new MainViewModel(new MainViewModelTest.Answers());
            await model.OpenAsync(HardFfa);
            FakeRenderer renderer = new FakeRenderer();
            model.MapRenderer = renderer;
            return (model, renderer);
        }

        [TestMethod]
        public async Task MakesTheRequestFromTheArgumentsAndTheCameraAndAnswersTheFiles()
        {
            (MainViewModel model, FakeRenderer renderer) = await OpenAsync();
            model.Camera.Look(100, 200, 300, 40, 50);
            renderer.Release.SetResult();

            CommandRun run = await model.Commands.TryRunAsync("view.render", new JsonObject
            {
                ["size"] = 2048,
                ["path"] = "out/view.png",
                ["frame"] = "A",
                ["portrait"] = true,
                ["include"] = "water, props",
                ["background"] = "transparent",
                ["yaw"] = 10,
            }, interactive: false);

            Assert.IsTrue(run.Ran, run.Why);
            RenderRequest request = renderer.Request!;
            Assert.AreEqual((100f, 200f, 300f, 10f, 50f, 60f), (request.X, request.Z, request.Distance, request.Yaw, request.Pitch, request.FieldOfView));
            Assert.AreEqual(1 / MathF.Sqrt(2), request.Aspect, 1e-5f);
            Assert.AreEqual(RenderLayers.Water | RenderLayers.Props, request.Include);
            Assert.AreEqual(RenderBackground.Transparent, request.Background);
            Assert.AreEqual((1448, 2048), (request.Width, request.Height));
            Assert.IsTrue(renderer.Stem!.EndsWith("view"), "the extension is dropped");
            RenderedMap answer = (RenderedMap)run.Result!;
            Assert.AreEqual(1, answer.Files.Count);
            Assert.AreEqual((2.0, 4, 117L), (answer.Seconds, answer.Tiles, answer.PeakMemoryMegabytes));
            Assert.IsFalse(model.IsRendering);
            Assert.IsNotNull(model.LastRender);
        }

        [TestMethod]
        public async Task ShowsThe3DTabWhileItRunsAndPutsTheOldOneBack()
        {
            (MainViewModel model, FakeRenderer renderer) = await OpenAsync();
            model.View = MapViewTab.Top;

            Task<CommandRun> running = model.Commands.TryRunAsync("view.render", new JsonObject { ["size"] = 1024, ["path"] = "out/x" }, interactive: false);
            // progress reaches the model through the UI thread's queue, after the render has started
            RenderProgress drawing = new RenderProgress("drawing", 1, 4);
            for (int wait = 0; wait < 1000 && model.RenderProgress != drawing; wait++)
            {
                await Task.Delay(10);
            }

            Assert.AreEqual(MapViewTab.ThreeD, model.View);
            Assert.IsTrue(model.IsRendering);
            Assert.AreEqual(drawing, model.RenderProgress);
            renderer.Release.SetResult();
            CommandRun run = await running;

            Assert.IsTrue(run.Ran, run.Why);
            Assert.AreEqual(MapViewTab.Top, model.View);
        }

        [TestMethod]
        public async Task SaysClearlyWhyTheViewCannotRender()
        {
            (MainViewModel model, FakeRenderer renderer) = await OpenAsync();
            renderer.IsReady = false;
            model.MapRenderer = null;

            CommandRun run = await model.Commands.TryRunAsync("view.render", new JsonObject { ["size"] = 1024, ["path"] = "out/x" }, interactive: false);

            Assert.IsFalse(run.Ran);
            StringAssert.Contains(run.Why, "graphics context");
        }

        [TestMethod]
        public async Task RefusesWhatIsOutOfRange()
        {
            (MainViewModel model, FakeRenderer _) = await OpenAsync();

            CommandRun tooLarge = await model.Commands.TryRunAsync("view.render", new JsonObject { ["size"] = 20000, ["path"] = "out/x" }, interactive: false);
            CommandRun badFrame = await model.Commands.TryRunAsync("view.render", new JsonObject { ["size"] = 1024, ["path"] = "out/x", ["frame"] = "5:4" }, interactive: false);

            Assert.IsFalse(tooLarge.Ran);
            StringAssert.Contains(tooLarge.Why, "16384");
            Assert.IsFalse(badFrame.Ran);
            StringAssert.Contains(badFrame.Why, "frame");
        }
    }
}
