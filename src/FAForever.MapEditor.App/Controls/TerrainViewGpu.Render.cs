using System.Diagnostics;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.Threading;
using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.App.Rendering;
using FAForever.MapEditor.App.Rendering.Gpu;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Workspaces;
using Microsoft.Extensions.Logging;
using Silk.NET.OpenGL;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// Renders of the map from any camera at sizes up to 16384 pixels (<see cref="IMapRenderer"/>, user story
/// M-12): a picture of the 3D view's own drawing without the editor's (no brush, hover, selection,
/// markers, path nodes, sketch, overlays, tool shapes or grids), cut into square tiles drawn one after the
/// other into framebuffers of their own, the frustum of each tile the matching part of the whole one
/// (<see cref="EditorCamera.ViewProjectionFor"/>) so that the tiles compose exactly. Each tile is drawn at
/// twice its pixels and averaged down by the card's linear blit (exactly 2 by 2 pixels), every model at its
/// first level of detail whatever its depth, so tiles never disagree. The textures and models of the whole
/// picture are read before the first tile. A frame draws tiles for a few tens of milliseconds and the next
/// frame goes on, so the window answers; the finished rows are encoded on the pool.
/// </summary>
public sealed partial class TerrainViewGpu : IMapRenderer
{
    // what a transparent picture is cleared to, in every channel: alpha 0, so premultiplied colour 0 too
    private const float Nothing = 0;

    // how long a frame spends on tiles before it lets the window answer
    private static readonly TimeSpan RenderSlice = TimeSpan.FromMilliseconds(60);

    // how long a render waits for the textures and models to be read
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(120);

    private sealed class RenderJob(RenderRequest request, string stem, IProgress<RenderProgress>? progress, CancellationToken cancel)
    {
        public RenderRequest Request { get; } = request;
        public string Stem { get; } = stem;
        public IProgress<RenderProgress>? Progress { get; } = progress;
        public CancellationToken Cancel { get; } = cancel;
        public TaskCompletionSource<RenderResult> Done { get; } = new TaskCompletionSource<RenderResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        public Stopwatch Clock { get; } = Stopwatch.StartNew();
        public int Width { get; } = request.Width;
        public int Height { get; } = request.Height;
        public MapDocument Document { get; set; } = null!;
        public MapDocument Drawn { get; set; } = null!;
        public bool ShowDecals { get; set; }
        public Func<string, TextureSource?> FindTexture { get; set; } = null!;
        public Func<string, TextureSource?> FindCubeMap { get; set; } = null!;
        public ObjectFrame? Frame { get; set; }
        public Vector3 Eye { get; set; }
        public Vector3 Backdrop { get; set; }
        public bool Transparent => Request.Background == RenderBackground.Transparent;
        public bool Opaque => !Transparent;

        public bool Settling { get; set; } = true;
        public int CleanPasses { get; set; }
        public TimeSpan SettleTime { get; set; }
        public bool Settled { get; set; } = true;

        public TileLayout Layout { get; set; } = null!;
        public int TileSize { get; set; }
        public int Next { get; set; }
        public RenderSink Sink { get; set; } = null!;
        public byte[][] Strips { get; } = new byte[2][];
        public Task[] StripTasks { get; } = [Task.CompletedTask, Task.CompletedTask];
        public Task Tail { get; set; } = Task.CompletedTask;
        public byte[] Tile { get; set; } = [];

        public uint SuperFrame, SuperColor, SuperDepth, ResolveFrame, ResolveColor;
        public bool HasTargets { get; set; }
    }

    private RenderJob? _renderJob;

    /// <inheritdoc/>
    public bool IsReady => _skyCubeReady && _gl is not null;

    /// <inheritdoc/>
    public Task<RenderResult> RenderMapAsync(RenderRequest request, string stem, IProgress<RenderProgress>? progress, CancellationToken cancel)
    {
        if (request.Problem() is string problem)
        {
            return Task.FromException<RenderResult>(new ArgumentException(problem));
        }
        RenderJob job = new RenderJob(request, stem, progress, cancel);
        TaskCompletionSource<bool> accepted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() =>
        {
            if (_renderJob is not null)
            {
                job.Done.TrySetException(new InvalidOperationException("A render is already running"));
            }
            else if (!IsVisible || _renderer is null || _gl is null || _model?.ViewDocument is null)
            {
                job.Done.TrySetException(new InvalidOperationException(
                    _noOpenGl ? $"The 3D view cannot draw: {Error}" : "The 3D view draws only while it shows: show the 3D tab first"));
            }
            else
            {
                _renderJob = job;
                RequestNextFrameRendering();
            }
        });
        return job.Done.Task;
    }

    /// <summary>
    /// Takes one slice of the render in the frame being drawn instead of the view's own picture; true when the
    /// frame belongs to a render.
    /// </summary>
    private bool StepRender(int frameBuffer, int width, int height)
    {
        if (_renderJob is not RenderJob job)
        {
            return false;
        }
        _skyCubeReady = true;
        try
        {
            if (job.Cancel.IsCancellationRequested)
            {
                Abandon(job, new OperationCanceledException(job.Cancel));
            }
            else if (job.Settling)
            {
                Settle(job);
            }
            else
            {
                DrawTiles(job);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or OutOfMemoryException or IOException or ArgumentException)
        {
            Log.LogError(exception, "The render failed: {Reason}", exception.Message);
            Abandon(job, exception);
        }
        finally
        {
            _gl!.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)frameBuffer);
            _gl.Viewport(0, 0, (uint)width, (uint)height);
            Avalonia.Media.Color canvas = this.TryFindResource("CanvasBrush", ActualThemeVariant, out object? token) && token is Avalonia.Media.ISolidColorBrush brush
                ? brush.Color
                : default;
            _gl.ClearColor(canvas.R / 255f, canvas.G / 255f, canvas.B / 255f, 1);
            _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            if (_renderJob is not null)
            {
                // the next slice comes after the window has answered
                Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Background);
            }
        }
        return true;
    }

    /// <summary>
    /// Draws the whole picture small, again and again, until nothing is left to read: every texture and model
    /// the tiles will need is asked for by a draw, and a draw that finds one still being read asks again next time.
    /// </summary>
    private void Settle(RenderJob job)
    {
        using Performance.Span measure = Performance.Measure("render.settle");
        if (job.Document is null)
        {
            Prepare(job);
        }
        job.Progress?.Report(new RenderProgress("settling", 0, 0));
        MakeTargets(job);
        // the whole frustum into a small corner of the framebuffer: the same draws, a fraction of the pixels
        int longSide = 512;
        float aspect = (float)job.Width / job.Height;
        int viewWidth = aspect >= 1 ? longSide : Math.Max(1, (int)(longSide * aspect));
        int viewHeight = aspect >= 1 ? Math.Max(1, (int)(longSide / aspect)) : longSide;
        DrawScene(job, FrustumWindow.Whole, viewWidth, viewHeight);
        bool loading = _renderer!.TexturesLoading + (_objects?.TexturesLoading ?? 0) + _models.Loading + LabelsLoading > 0;
        job.CleanPasses = loading ? 0 : job.CleanPasses + 1;
        // a draw that asked for something may find it a pass later: two clean passes in a row are settled
        if (job.CleanPasses >= 2 || job.Clock.Elapsed > SettleLimit)
        {
            job.Settled = job.CleanPasses >= 2;
            job.SettleTime = job.Clock.Elapsed;
            job.Settling = false;
            if (!job.Settled)
            {
                Log.LogWarning("The render started before every texture and model was read: {Textures} textures and {Models} models were still loading",
                    _renderer.TexturesLoading + (_objects?.TexturesLoading ?? 0), _models.Loading);
            }
            job.Layout = new TileLayout(job.Width, job.Height, job.TileSize);
            job.Sink = new RenderSink(job.Stem, job.Width, job.Height, job.Transparent);
            Log.LogInformation("Rendering {Width} by {Height} pixels in {Tiles} tiles of {TileSize} ({Supersample}x supersampled); the textures took {Seconds:0.0} s",
                job.Width, job.Height, job.Layout.Count, job.TileSize, job.Request.Supersample, job.SettleTime.TotalSeconds);
        }
    }

    /// <summary>
    /// What the render draws, worked out once: the document with the layers asked for, the objects' frame.
    /// </summary>
    private void Prepare(RenderJob job)
    {
        RenderRequest request = job.Request;
        MapDocument document = _model!.ViewDocument!;
        Workspace? workspace = _model.Setup.Workspace;
        MapDocument drawn = document;
        if (!request.Include.HasFlag(RenderLayers.Water))
        {
            drawn = drawn with { Water = drawn.Water with { HasWater = false } };
        }
        bool decals = request.Include.HasFlag(RenderLayers.Decals);
        bool wide = request.Include.HasFlag(RenderLayers.MapWideDecals);
        // the map-wide decals are the ones the document does not hold: the views add them under its decals
        MapDocument withWide = _model.WideDecals.Shown(drawn);
        if (wide)
        {
            drawn = decals ? withWide : withWide with { Decals = [.. withWide.Decals.Where(decal => decal.Id < 0)] };
        }
        else if (!decals)
        {
            drawn = drawn with { Decals = [] };
        }
        job.Document = document;
        job.Drawn = drawn;
        job.ShowDecals = decals || wide;
        job.FindTexture = path => _model.WideDecals.TextureOf(path) ?? FindTexture(path, document, workspace);
        job.FindCubeMap = path => FindCube(path, document, workspace);
        job.Eye = _model.Camera.EyeFor(request.X, request.Z, request.Distance, request.Yaw, request.Pitch);
        job.Backdrop = ThemeColor("CanvasBrush");
        job.Frame = _objects is null ? null : new ObjectFrame(_model.Assets.Catalog,
            request.Include.HasFlag(RenderLayers.Props), request.Include.HasFlag(RenderLayers.UnitsAndWrecks), false, false,
            null, job.Eye, ThemeColor("SelectedStrokeBrush"), ThemeColor("WarningBrush"), EffectColor: ThemeColor("MapEffectPropBrush"), HighestDetail: true, FindCube: job.FindCubeMap);

        _gl!.GetInteger(GetPName.MaxRenderbufferSize, out int maxRenderbuffer);
        _gl.GetInteger(GetPName.MaxTextureSize, out int maxTexture);
        int limit = Math.Min(maxRenderbuffer, maxTexture);
        int tile = TileLayout.FitTileSize(request.TileSize, request.Supersample, limit);
        job.TileSize = Math.Min(tile, Math.Max(job.Width, job.Height));
    }

    /// <summary>
    /// The framebuffers: one the tile is drawn into at its supersampled size with its depth, one at the tile's
    /// size that the card averages it into. The tile size shrinks until the card accepts them.
    /// </summary>
    private void MakeTargets(RenderJob job)
    {
        if (job.HasTargets)
        {
            return;
        }
        GL gl = _gl!;
        int supersample = job.Request.Supersample;
        while (true)
        {
            int size = job.TileSize;
            int big = size * supersample;
            ReleaseTargets(job);
            job.SuperFrame = gl.GenFramebuffer();
            job.SuperColor = gl.GenRenderbuffer();
            job.SuperDepth = gl.GenRenderbuffer();
            job.ResolveFrame = gl.GenFramebuffer();
            job.ResolveColor = gl.GenRenderbuffer();
            gl.GetError();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, job.SuperColor);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Rgba8, (uint)big, (uint)big);
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, job.SuperDepth);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)big, (uint)big);
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, job.ResolveColor);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Rgba8, (uint)size, (uint)size);
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
            gl.BindFramebuffer(FramebufferTarget.Framebuffer, job.SuperFrame);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, job.SuperColor);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, job.SuperDepth);
            bool superOk = gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete;
            gl.BindFramebuffer(FramebufferTarget.Framebuffer, job.ResolveFrame);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, job.ResolveColor);
            bool resolveOk = gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete;
            GLEnum error = gl.GetError();
            if (superOk && resolveOk && error == GLEnum.NoError)
            {
                job.HasTargets = true;
                job.Tile = new byte[size * size * 4];
                return;
            }
            Log.LogWarning("The card refused a tile framebuffer of {Size} pixels ({Error}); trying smaller tiles", big, error);
            ReleaseTargets(job);
            if (size <= 256)
            {
                throw new InvalidOperationException($"The graphics card refused a framebuffer of {big} pixels and smaller ones ({error})");
            }
            job.TileSize = size / 2;
        }
    }

    private void ReleaseTargets(RenderJob job)
    {
        GL gl = _gl!;
        if (job.SuperFrame != 0)
        {
            gl.DeleteFramebuffer(job.SuperFrame);
            gl.DeleteFramebuffer(job.ResolveFrame);
            gl.DeleteRenderbuffer(job.SuperColor);
            gl.DeleteRenderbuffer(job.SuperDepth);
            gl.DeleteRenderbuffer(job.ResolveColor);
        }
        job.SuperFrame = job.SuperColor = job.SuperDepth = job.ResolveFrame = job.ResolveColor = 0;
        job.HasTargets = false;
    }

    /// <summary>
    /// Draws the scene as the 3D view does, from the request's camera through the part <paramref name="window"/>
    /// of its frustum, into the top left corner of the supersampled framebuffer, <paramref name="width"/> by
    /// <paramref name="height"/> pixels.
    /// </summary>
    private void DrawScene(RenderJob job, FrustumWindow window, int width, int height)
    {
        GL gl = _gl!;
        RenderRequest request = job.Request;
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, job.SuperFrame);
        gl.Viewport(0, 0, (uint)width, (uint)height);
        if (GlVersion.Type != GlProfileType.OpenGLES)
        {
            gl.Enable(EnableCap.TextureCubeMapSeamless);
        }
        gl.Disable(EnableCap.ScissorTest);
        gl.DepthMask(true);
        gl.ColorMask(true, true, true, true);
        // premultiplied: what the geometry leaves uncovered is alpha 0; an opaque picture has the backdrop
        if (job.Transparent)
        {
            gl.ClearColor(Nothing, Nothing, Nothing, Nothing);
        }
        else
        {
            gl.ClearColor(job.Backdrop.X, job.Backdrop.Y, job.Backdrop.Z, 1);
        }
        gl.ClearDepth(1);
        gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        float aspect = (float)job.Width / job.Height;
        Matrix4x4 viewProjection = _model!.Camera.ViewProjectionFor(
            request.X, request.Z, request.Distance, request.Yaw, request.Pitch, request.FieldOfView, aspect, window);
        _renderer!.Debug = 0;
        bool sky = request.Include.HasFlag(RenderLayers.Sky) && job.Opaque;
        _renderer.Render(job.Drawn, viewProjection, job.FindTexture, objects: job.Frame is null ? null : (_objects!, job.Frame),
            decals: (_model.HiddenDecalIds, null, Vector3.One), findCube: job.FindCubeMap, eye: job.Eye, showDecals: job.ShowDecals,
            sweep: false, drawSky: sky, fillWaterAlpha: job.Transparent);
        CheckRenderError(gl, "a tile");
    }

    private void CheckRenderError(GL gl, string what)
    {
        GLEnum error;
        while ((error = gl.GetError()) != GLEnum.NoError)
        {
            Log.LogWarning("The card reported {Error} drawing {What} of the render", error, what);
        }
    }

    private void DrawTiles(RenderJob job)
    {
        GL gl = _gl!;
        Stopwatch slice = Stopwatch.StartNew();
        int size = job.TileSize;
        int supersample = job.Request.Supersample;
        while (job.Next < job.Layout.Count && (slice.Elapsed < RenderSlice || job.Next == 0))
        {
            Tile tile = job.Layout[job.Next];
            int buffer = tile.Row & 1;
            if (tile.Column == 0 && !job.StripTasks[buffer].IsCompleted)
            {
                // the encoder still holds the strip two tile rows up
                return;
            }
            if (job.Strips[buffer] is null || job.Strips[buffer].Length < job.Width * size * 4)
            {
                job.Strips[buffer] = new byte[(long)job.Width * size * 4];
            }

            using (Performance.Span measure = Performance.Measure("render.tile"))
            {
                // every tile is drawn whole, its frustum reaching past the picture's edge where the last tiles
                // are cut: one size of framebuffer and normal buffer for all of them
                FrustumWindow window = FrustumWindow.OfPixels(tile.X, tile.Y, size, size, job.Width, job.Height);
                int big = size * supersample;
                DrawScene(job, window, big, big);

                // the card averages 2 by 2 pixels as it scales the used part, the top of the window, down
                int top = (size - tile.Height) * supersample;
                gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, job.SuperFrame);
                gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, job.ResolveFrame);
                gl.Disable(EnableCap.ScissorTest);
                gl.BlitFramebuffer(0, top, tile.Width * supersample, big, 0, size - tile.Height, tile.Width, size,
                    ClearBufferMask.ColorBufferBit, supersample == 1 ? BlitFramebufferFilter.Nearest : BlitFramebufferFilter.Linear);
                gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, job.ResolveFrame);
                using (Performance.Measure("render.read"))
                {
                    ReadTile(gl, job, tile, buffer);
                }
                CheckRenderError(gl, "the tile's average");
            }

            job.Next++;
            job.Progress?.Report(new RenderProgress("drawing", job.Next, job.Layout.Count));
            if (tile.Column == job.Layout.Columns - 1)
            {
                byte[] strip = job.Strips[buffer];
                int length = job.Width * tile.Height * 4;
                bool last = job.Next == job.Layout.Count;
                Task encoding = job.Tail.ContinueWith(_ => job.Sink.AddRows(strip.AsSpan(0, length)), TaskScheduler.Default);
                job.StripTasks[buffer] = encoding;
                job.Tail = encoding;
                if (last)
                {
                    Finish(job);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Reads the tile's averaged pixels into its place in the strip of its tile row, top row first, as a picture
    /// with its colours straight (an alpha under 255 has them multiplied by it from the average).
    /// </summary>
    private unsafe void ReadTile(GL gl, RenderJob job, Tile tile, int buffer)
    {
        int size = job.TileSize;
        gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        fixed (byte* data = job.Tile)
        {
            gl.ReadPixels(0, size - tile.Height, (uint)tile.Width, (uint)tile.Height, PixelFormat.Rgba, PixelType.UnsignedByte, data);
        }
        byte[] strip = job.Strips[buffer];
        byte[] read = job.Tile;
        for (int row = 0; row < tile.Height; row++)
        {
            // OpenGL's first row is the bottom one
            ReadOnlySpan<byte> source = read.AsSpan((tile.Height - 1 - row) * tile.Width * 4, tile.Width * 4);
            Span<byte> target = strip.AsSpan((row * job.Width + tile.X) * 4, tile.Width * 4);
            if (job.Opaque)
            {
                for (int i = 0; i < source.Length; i += 4)
                {
                    target[i] = source[i];
                    target[i + 1] = source[i + 1];
                    target[i + 2] = source[i + 2];
                    target[i + 3] = 255;
                }
            }
            else
            {
                for (int i = 0; i < source.Length; i += 4)
                {
                    int alpha = source[i + 3];
                    target[i + 3] = (byte)alpha;
                    if (alpha == 255)
                    {
                        target[i] = source[i];
                        target[i + 1] = source[i + 1];
                        target[i + 2] = source[i + 2];
                    }
                    else if (alpha == 0)
                    {
                        target[i] = target[i + 1] = target[i + 2] = 0;
                    }
                    else
                    {
                        target[i] = (byte)Math.Min(255, (source[i] * 255 + alpha / 2) / alpha);
                        target[i + 1] = (byte)Math.Min(255, (source[i + 1] * 255 + alpha / 2) / alpha);
                        target[i + 2] = (byte)Math.Min(255, (source[i + 2] * 255 + alpha / 2) / alpha);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The last tile is drawn: the card's buffers go, the view draws as before, and the pool finishes the files.
    /// </summary>
    private void Finish(RenderJob job)
    {
        ReleaseTargets(job);
        _renderJob = null;
        job.Progress?.Report(new RenderProgress("encoding", job.Layout.Count, job.Layout.Count));
        Task tail = job.Tail;
        _ = Task.Run(async () =>
        {
            try
            {
                await tail;
                IReadOnlyList<RenderFile> files = job.Sink.Complete();
                job.Sink.Dispose();
                job.Done.TrySetResult(new RenderResult(files, job.Clock.Elapsed, job.Layout.Count, job.TileSize, job.Settled, job.SettleTime,
                    Process.GetCurrentProcess().PeakWorkingSet64));
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException or ArgumentException or ImageMagick.MagickException or OutOfMemoryException)
            {
                Log.LogError(exception, "The render's files could not be written: {Reason}", exception.Message);
                job.Done.TrySetException(exception);
            }
        });
    }

    /// <summary>
    /// Ends a render that was cancelled or failed: nothing is left on the card, the files started are removed.
    /// </summary>
    private void Abandon(RenderJob job, Exception reason)
    {
        _renderJob = null;
        ReleaseTargets(job);
        Task tail = job.Tail;
        _ = Task.Run(async () =>
        {
            try
            {
                await tail;
            }
            catch (Exception)
            {
                // the files are removed below either way
            }
            if (job.Sink is not null)
            {
                job.Sink.Dispose();
                foreach ((int width, int height) in RenderSizes.Of(job.Width, job.Height))
                {
                    foreach (bool print in new[] { true, false })
                    {
                        string file = RenderSizes.FileName(job.Stem, width, height, print);
                        if (File.Exists(file))
                        {
                            File.Delete(file);
                        }
                    }
                }
            }
            if (reason is OperationCanceledException)
            {
                job.Done.TrySetCanceled(job.Cancel);
            }
            else
            {
                job.Done.TrySetException(reason);
            }
        });
    }
}
