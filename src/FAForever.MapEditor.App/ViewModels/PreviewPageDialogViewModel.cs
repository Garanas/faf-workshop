using System.Collections.Immutable;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.ViewModels;

/// <summary>
/// A snapshot in the preview page's dialog: a check box, its name and what its frame and tilt are.
/// </summary>
public sealed partial class PreviewSnapshotChoice(Snapshot snapshot, bool chosen, bool seesNoGround, Action changed) : ObservableObject
{
    /// <summary>
    /// Whether the snapshot's picture holds none of the map's ground (an eye far outside the map looking away): its
    /// picture is sky alone.
    /// </summary>
    public bool SeesNoGround { get; } = seesNoGround;

    /// <summary>
    /// The warning beside a snapshot that sees no ground; empty otherwise.
    /// </summary>
    public string Warning => SeesNoGround ? "sees no ground" : "";

    public int Id { get; } = snapshot.Id;

    public string Name { get; } = snapshot.Name;

    /// <summary>
    /// The frame and the tilt, <c>3:2, landscape · pitch 34°</c>.
    /// </summary>
    public string Description { get; } =
        $"{SnapshotFrames.Text(snapshot.Frame)}{(snapshot.Portrait ? ", portrait" : "")} · pitch {snapshot.Pitch:0}°";

    /// <summary>
    /// The snapshot's picture shape, width over height.
    /// </summary>
    public double Aspect { get; } = snapshot.Aspect;

    [ObservableProperty]
    public partial bool IsChosen { get; set; } = chosen;

    partial void OnIsChosenChanged(bool value) => changed();
}

/// <summary>
/// What the preview page's pictures cost, as the dialog tells it before the page is generated.
/// </summary>
/// <param name="Files">How many files go into <c>assets/views</c>.</param>
/// <param name="Bytes">Their size on disk, a rough figure from the measured 1 byte a pixel of the print PNG
/// and 0.055 of a WebP.</param>
/// <param name="Tiles">The tiles drawn in all.</param>
/// <param name="Seconds">How long the drawing takes, from the measured half a second a tile.</param>
public sealed record PreviewPageEstimate(int Files, long Bytes, int Tiles, double Seconds)
{
    /// <summary>
    /// The long side of the largest WebP of a view, in pixels: larger sizes are a PNG only.
    /// </summary>
    private const int WebPLargest = 8192;

    /// <summary>
    /// The long side of the smallest WebP of a view, in pixels.
    /// </summary>
    private const int WebPSmallest = 1024;

    /// <summary>
    /// The files, size and time of rendering pictures of the shapes <paramref name="aspects"/> (width over
    /// height) with the long side <paramref name="maxSize"/>.
    /// </summary>
    public static PreviewPageEstimate Of(IEnumerable<double> aspects, int maxSize)
    {
        int files = 0;
        long bytes = 0;
        int tiles = 0;
        foreach (double aspect in aspects)
        {
            int width = aspect >= 1 ? maxSize : Math.Max(1, (int)Math.Round(maxSize * aspect));
            int height = aspect >= 1 ? Math.Max(1, (int)Math.Round(maxSize / aspect)) : maxSize;
            // the PNG at the largest size, and a WebP at every halving from 1024 up to the largest or 8192,
            // whichever is smaller (so the largest size has both when it is 8192 or less)
            files++;
            bytes += (long)(width * (double)height);
            for (int shift = 0; (Math.Min(maxSize, WebPLargest) >> shift) >= WebPSmallest; shift++)
            {
                int longSide = Math.Min(maxSize, WebPLargest) >> shift;
                double scale = (double)longSide / maxSize;
                files++;
                bytes += (long)(width * scale * height * scale * 0.055);
            }
            int tile = RenderRequest.DefaultTileSize;
            tiles += (width + tile - 1) / tile * ((height + tile - 1) / tile);
        }
        return new PreviewPageEstimate(files, bytes, tiles, tiles * 0.5);
    }

    /// <summary>
    /// The estimate in a sentence, <c>6 files, about 190 MB, about 25 s</c>; empty without files.
    /// </summary>
    public string Text => Files == 0
        ? ""
        : $"{Files} picture files, about {(Bytes >= 1_000_000_000 ? $"{Bytes / 1e9:0.0} GB" : $"{Math.Max(1, Bytes / 1_000_000)} MB")} on disk, "
            + (Seconds < 90 ? $"about {Math.Max(1, Math.Round(Seconds)):0} s" : $"about {Seconds / 60:0} min") + " to draw";
}

/// <summary>
/// The dialog Generate, Preview page opens (user story M-11): the folder, the snapshots to picture, what
/// the pictures draw, the background and the largest size, with what that costs. Its choices are kept in
/// the map (<see cref="PreviewPageChoices"/>, as one step of undo that merges while the map maker keeps
/// generating), so the next time it opens as it was left.
/// </summary>
public sealed partial class PreviewPageDialogViewModel(MainViewModel editor) : ObservableObject
{
    private bool _loading;

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>
    /// The folder the page goes into.
    /// </summary>
    [ObservableProperty]
    public partial string Folder { get; set; } = "";

    /// <summary>
    /// The map's snapshots, each with a check box; empty for a map without.
    /// </summary>
    public ObservableCollection<PreviewSnapshotChoice> Snapshots { get; } = [];

    public bool HasSnapshots => Snapshots.Count > 0;

    public bool HasNoSnapshots => Snapshots.Count == 0;

    [ObservableProperty]
    public partial bool Water { get; set; } = true;

    [ObservableProperty]
    public partial bool Decals { get; set; } = true;

    [ObservableProperty]
    public partial bool MapWideDecals { get; set; } = true;

    [ObservableProperty]
    public partial bool Props { get; set; } = true;

    [ObservableProperty]
    public partial bool UnitsAndWrecks { get; set; } = true;

    [ObservableProperty]
    public partial bool Sky { get; set; } = true;

    /// <summary>
    /// Whether the background is transparent rather than the map's sky.
    /// </summary>
    [ObservableProperty]
    public partial bool TransparentBackground { get; set; }

    public bool SkyBackground
    {
        get => !TransparentBackground;
        set => TransparentBackground = !value;
    }

    /// <summary>
    /// The largest size's long side: 2048, 4096, 8192 or 16384 pixels.
    /// </summary>
    [ObservableProperty]
    public partial int MaxSize { get; set; } = PreviewPageChoices.DefaultMaxSize;

    public bool Is2K { get => MaxSize == 2048; set => Pick(value, 2048); }

    public bool Is4K { get => MaxSize == 4096; set => Pick(value, 4096); }

    public bool Is8K { get => MaxSize == 8192; set => Pick(value, 8192); }

    public bool Is16K { get => MaxSize == 16384; set => Pick(value, 16384); }

    /// <summary>
    /// What the pictures cost; empty without snapshots.
    /// </summary>
    [ObservableProperty]
    public partial string Estimate { get; private set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>
    /// How many snapshots are chosen.
    /// </summary>
    public int ChosenCount => Snapshots.Count(snapshot => snapshot.IsChosen);

    /// <summary>
    /// Whether the sky is drawn: it is not while the background is transparent, so the box shows unchecked
    /// then (and disabled); the choice itself is kept for when the map's sky comes back.
    /// </summary>
    public bool ShowsSky
    {
        get => Sky && !TransparentBackground;
        set => Sky = value;
    }

    partial void OnSkyChanged(bool value) => OnPropertyChanged(nameof(ShowsSky));

    partial void OnFolderChanged(string value)
    {
        if (!_loading)
        {
            Error = null;
        }
    }

    partial void OnTransparentBackgroundChanged(bool value)
    {
        OnPropertyChanged(nameof(SkyBackground));
        OnPropertyChanged(nameof(ShowsSky));
    }

    partial void OnMaxSizeChanged(int value)
    {
        OnPropertyChanged(nameof(Is2K));
        OnPropertyChanged(nameof(Is4K));
        OnPropertyChanged(nameof(Is8K));
        OnPropertyChanged(nameof(Is16K));
        Recount();
    }

    private void Pick(bool value, int size)
    {
        if (value)
        {
            MaxSize = size;
        }
    }

    /// <summary>
    /// Opens the dialog with the map's remembered choices (the defaults before the first time): every
    /// snapshot, everything drawn, the map's sky and 16384 pixels.
    /// </summary>
    public void Open()
    {
        Project.Files.InMemory.MapDocument document = editor.ShownDocument ?? throw new InvalidOperationException("No map is open");
        PreviewPageChoices choices = document.PreviewPage ?? new PreviewPageChoices();
        _loading = true;
        Error = null;
        Folder = editor.PreviewPageFolder ?? "";
        Snapshots.Clear();
        foreach (Snapshot snapshot in document.Snapshots)
        {
            float ground = document.Terrain.Heightmap.HeightAt((float)snapshot.X, (float)snapshot.Z);
            bool seesNoGround = SnapshotGeometry.ClipToMap(SnapshotGeometry.Footprint(snapshot, ground), document.Width, document.Height).Length < 3;
            Snapshots.Add(new PreviewSnapshotChoice(snapshot, choices.Snapshots is not { } ids || ids.Contains(snapshot.Id), seesNoGround, Recount));
        }
        Water = choices.Include.HasFlag(PreviewLayers.Water);
        Decals = choices.Include.HasFlag(PreviewLayers.Decals);
        MapWideDecals = choices.Include.HasFlag(PreviewLayers.MapWideDecals);
        Props = choices.Include.HasFlag(PreviewLayers.Props);
        UnitsAndWrecks = choices.Include.HasFlag(PreviewLayers.UnitsAndWrecks);
        Sky = choices.Include.HasFlag(PreviewLayers.Sky);
        TransparentBackground = choices.Background == PreviewBackground.Transparent;
        MaxSize = choices.MaxSize;
        _loading = false;
        OnPropertyChanged(nameof(HasSnapshots));
        OnPropertyChanged(nameof(HasNoSnapshots));
        Recount();
        IsOpen = true;
    }

    /// <summary>
    /// The choices as the dialog shows them.
    /// </summary>
    public PreviewPageChoices Choices => new PreviewPageChoices
    {
        Folder = string.IsNullOrWhiteSpace(Folder) ? null : Folder.Trim(),
        // every snapshot chosen is the default, so a snapshot made later is pictured too
        Snapshots = Snapshots.All(snapshot => snapshot.IsChosen) ? null : [.. Snapshots.Where(snapshot => snapshot.IsChosen).Select(snapshot => snapshot.Id)],
        Include = (Water ? PreviewLayers.Water : 0) | (Decals ? PreviewLayers.Decals : 0) | (MapWideDecals ? PreviewLayers.MapWideDecals : 0)
            | (Props ? PreviewLayers.Props : 0) | (UnitsAndWrecks ? PreviewLayers.UnitsAndWrecks : 0) | (Sky ? PreviewLayers.Sky : 0),
        Background = TransparentBackground ? PreviewBackground.Transparent : PreviewBackground.Sky,
        MaxSize = MaxSize,
    };

    private void Recount()
    {
        if (_loading)
        {
            return;
        }
        OnPropertyChanged(nameof(ChosenCount));
        Estimate = PreviewPageEstimate.Of(Snapshots.Where(snapshot => snapshot.IsChosen).Select(snapshot => snapshot.Aspect), MaxSize).Text;
    }

    /// <summary>
    /// Remembers the choices in the map and generates the page, closing the dialog.
    /// </summary>
    /// <returns>The page's file; null when the generation was cancelled.</returns>
    public async Task<string?> GenerateAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Folder))
        {
            Error = "Choose the folder the page goes into";
            return null;
        }
        PreviewPageChoices choices = Choices;
        editor.RememberPreviewChoices(choices);
        IsOpen = false;
        return await editor.GeneratePreviewPageAsync(Folder.Trim(), choices);
    }

    [RelayCommand]
    private Task Browse() => editor.TryAsync(async () =>
    {
        if (await editor.PickFolderAsync("Generate the preview page into a folder", string.IsNullOrWhiteSpace(Folder) ? null : Folder) is string picked)
        {
            Folder = picked;
        }
    });

    [RelayCommand]
    private Task Generate() => editor.TryAsync(async () => await GenerateAsync());

    [RelayCommand]
    private void Cancel() => IsOpen = false;
}
