using System.Diagnostics;
using System.Numerics;
using Avalonia.Threading;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Rendering;
using ImageMagick;
using Microsoft.Extensions.Logging;
using Silk.NET.OpenGL;

namespace FAForever.MapEditor.App.Controls;

/// <summary>
/// The model probe (automation's <c>3d.probe</c>): one model drawn alone with the 3D view's model program, in
/// <see cref="MeshPreview"/>'s camera and light, so that what the view draws can be compared with what
/// <see cref="MeshPreview.Render"/> draws (<c>faf-map dev compare-probe</c>). A probe is taken in a frame of the
/// view, while it shows, before the view's own picture.
/// </summary>
public sealed partial class TerrainViewGpu
{
    // how long a probe waits for the model and its textures to be read
    private static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(60);

    private sealed class ProbeJob(ModelProbeRequest request)
    {
        public ModelProbeRequest Request { get; } = request;
        public Stopwatch Clock { get; } = Stopwatch.StartNew();
        public TaskCompletionSource<ModelProbeResult> Done { get; } = new TaskCompletionSource<ModelProbeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private ProbeJob? _probe;

    /// <summary>
    /// Draws one level of a blueprint's model as the probe does and answers it; fails when the 3D view is not
    /// showing, the workspace has no model, or the model or a texture is not read within a minute.
    /// </summary>
    internal Task<ModelProbeResult> ProbeAsync(ModelProbeRequest request)
    {
        if (_noOpenGl)
        {
            return Task.FromException<ModelProbeResult>(new InvalidOperationException($"The 3D view cannot draw: {Error}"));
        }
        ProbeJob job = new ProbeJob(request);
        if (_probe is not null)
        {
            return Task.FromException<ModelProbeResult>(new InvalidOperationException("A probe is already running"));
        }
        _probe = job;
        RequestNextFrameRendering();
        return job.Done.Task;
    }

    /// <summary>
    /// Takes the running probe one step in the frame being drawn: the card draws it when the model and its textures
    /// are there, else the next frame asks again.
    /// </summary>
    private void StepProbe()
    {
        if (_probe is not ProbeJob job)
        {
            return;
        }
        if (_objects is null || _model is null)
        {
            Finish(job, new InvalidOperationException("The 3D view has no objects to draw"));
            return;
        }
        try
        {
            ModelProbeOutcome outcome = _objects.Probe(job.Request, _model.Assets.Catalog);
            if (outcome.Result is { } result)
            {
                _probe = null;
                job.Done.TrySetResult(result);
            }
            else if (outcome.Failure is string failure)
            {
                Finish(job, new InvalidOperationException(failure));
            }
            else if (job.Clock.Elapsed > ProbeLimit)
            {
                Finish(job, new TimeoutException($"The model or its textures of {job.Request.Blueprint} were not read within {ProbeLimit.TotalSeconds:0} seconds"));
            }
            else
            {
                Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Background);
            }
        }
        catch (InvalidOperationException exception)
        {
            Log.LogError(exception, "The probe of {Blueprint} failed: {Reason}", job.Request.Blueprint, exception.Message);
            Finish(job, exception);
        }
    }

    private void Finish(ProbeJob job, Exception failure)
    {
        _probe = null;
        job.Done.TrySetException(failure);
    }

    /// <summary>
    /// Saves a probe's picture as a PNG with its colours straight and its alpha.
    /// </summary>
    internal static void SaveProbe(RgbaImage image, string path)
    {
        using MagickImage picture = new MagickImage(image.Pixels, new PixelReadSettings((uint)image.Width, (uint)image.Height, StorageType.Char, PixelMapping.RGBA));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, picture.ToByteArray(MagickFormat.Png));
    }
}
