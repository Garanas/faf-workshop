using FAForever.MapEditor.App.Diagnostics;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.Project;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Generation;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.App.ViewModels;

/// <summary>
/// The map's preview page (user story M-11): generated into a folder the map maker chooses, from the
/// map as it is, with the workspace's textures and blueprints, and a picture of every chosen snapshot
/// rendered by the 3D view (<see cref="IMapRenderer"/>).
/// </summary>
public sealed partial class MainViewModel
{
    private PreviewPageDialogViewModel? _previewDialog;

    private CancellationTokenSource? _generationCancel;

    /// <summary>
    /// The dialog that asks what the preview page holds before it is generated.
    /// </summary>
    public PreviewPageDialogViewModel PreviewDialog => _previewDialog ??= new PreviewPageDialogViewModel(this);

    /// <summary>
    /// The folder the preview page was generated into last: in this session, else the one the map
    /// remembers; the dialog starts there.
    /// </summary>
    public string? PreviewPageFolder
    {
        get => field ?? ShownDocument?.PreviewPage?.Folder;
        private set;
    }

    /// <summary>
    /// Which snapshot of the preview page is being rendered ("Snapshot 2 of 3: Harbour"), or what else the
    /// render is for; null while no page is generated.
    /// </summary>
    public string? RenderJob { get; private set; }

    internal Task<string?> PickFolderAsync(string title, string? startIn) => _dialogs.PickFolderAsync(title, startIn);

    /// <summary>
    /// Keeps the dialog's choices in the map (saved with the project, next to the snapshots). They are a setting
    /// of the page, not an edit of the map, so they make no step of undo (as other derived settings do); the map
    /// counts as modified, so a save writes them.
    /// </summary>
    public void RememberPreviewChoices(PreviewPageChoices choices) =>
        RequireMap().Session.Derive("Remember the preview page's choices", document => document with { PreviewPage = choices });

    /// <summary>
    /// Makes the page and, for each chosen snapshot, its pictures. The pictures are rendered first
    /// (<see cref="RenderMapAsync"/>, one snapshot after the other, the 3D tab showing throughout); the page
    /// follows and lists them. The choices are remembered in the map by the dialog, not here.
    /// </summary>
    /// <param name="choices">What to render and draw; the map's remembered choices when left out, else every
    /// snapshot with everything drawn.</param>
    /// <returns>The page's file; null when the generation was cancelled (no file of it is left).</returns>
    public async Task<string?> GeneratePreviewPageAsync(string folder, PreviewPageChoices? choices = null)
    {
        MapDocument document = RequireMap().Document;
        choices ??= document.PreviewPage ?? new PreviewPageChoices();
        Workspace? workspace = Setup.Workspace;
        AssetCatalog catalog = Assets.Catalog;
        EditorStamp stamp = EditorStamp.Now();
        IReadOnlyList<Snapshot> chosen = choices.ChosenOf(document);
        IReadOnlyList<PreviewView> views = [];
        if (chosen.Count > 0)
        {
            IReadOnlyList<PreviewView>? rendered = await RenderViewsAsync(folder, chosen, choices);
            if (rendered is null)
            {
                return null;
            }
            views = rendered;
        }
        string page = "";
        await BusyAsync("previewPage", "Generating the preview page...", async () =>
        {
            page = await Task.Run(() =>
            {
                using Performance.Span measure = Performance.Measure("model.preview-page");
                return PreviewPageFiles.Write(document, folder, workspace, catalog, stamp, views: views);
            });
        });
        HashSet<string> kept = new HashSet<string>(
            views.SelectMany(view => view.Files).Select(file => Path.GetFileName(file.Path)),
            StringComparer.OrdinalIgnoreCase);
        PreviewViewNames.DeleteUnused(Path.Combine(Path.GetFullPath(folder), "assets", "views"), kept);
        PreviewPageFolder = Path.GetFullPath(folder);
        string withViews = views.Count > 0 ? $" with {views.Count} view{(views.Count == 1 ? "" : "s")}" : "";
        Status = catalog.Entries.Count == 0
            ? $"Generated the preview page {page}{withViews}, without reclaim: the workspace has no assets"
            : $"Generated the preview page {page}{withViews}";
        return page;
    }

    /// <summary>
    /// Renders the chosen snapshots into <c>assets/views</c> of the folder; null when cancelled, then with
    /// the files of this run removed.
    /// </summary>
    private async Task<IReadOnlyList<PreviewView>?> RenderViewsAsync(string folder, IReadOnlyList<Snapshot> chosen, PreviewPageChoices choices)
    {
        string viewsFolder = Path.Combine(Path.GetFullPath(folder), "assets", "views");
        Directory.CreateDirectory(viewsFolder);
        List<string> written = [];
        List<PreviewView> views = [];
        HashSet<string> slugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        MapViewTab before = View;
        using CancellationTokenSource generation = new CancellationTokenSource();
        _generationCancel = generation;
        RenderChanged();
        try
        {
            // the 3D tab stays up between snapshots instead of flickering back to the tab that showed
            View = MapViewTab.ThreeD;
            for (int index = 0; index < chosen.Count; index++)
            {
                generation.Token.ThrowIfCancellationRequested();
                Snapshot snapshot = chosen[index];
                string slug = PreviewViewNames.Slug(snapshot.Name, slugs);
                RenderJob = $"Snapshot {index + 1} of {chosen.Count}: {snapshot.Name}";
                RenderChanged();
                PreviewViewNames.DeleteFilesOf(viewsFolder, slug);
                RenderResult result = await RenderMapAsync(PreviewViewNames.RequestOf(snapshot, choices), Path.Combine(viewsFolder, slug));
                written.AddRange(result.Files.Select(file => file.Path));
                views.Add(new PreviewView(snapshot.Name,
                    [.. result.Files.Select(file => new PreviewViewFile("assets/views/" + Path.GetFileName(file.Path), file.Width, file.Height, file.Bytes))]));
            }
            return views;
        }
        catch (OperationCanceledException)
        {
            foreach (string file in written.Where(File.Exists))
            {
                File.Delete(file);
            }
            Status = "Generating the preview page was cancelled";
            return null;
        }
        finally
        {
            _generationCancel = null;
            RenderJob = null;
            RenderChanged();
            if (View != before)
            {
                View = before;
            }
        }
    }
}
