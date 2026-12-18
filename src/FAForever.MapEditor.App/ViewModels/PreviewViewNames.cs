using System.Text;
using FAForever.MapEditor.App.Rendering.Snapshots;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.ViewModels;

/// <summary>
/// How a snapshot becomes the files of its picture on the preview page: its file name and the render
/// request the choices of the dialog make of it.
/// </summary>
public static class PreviewViewNames
{
    /// <summary>
    /// The snapshot's name as a file name, in lower case with dashes, unique among <paramref name="taken"/>
    /// (which gets it): <c>Harbour &amp; docks</c> is <c>harbour-docks</c>, a second one <c>harbour-docks-2</c>.
    /// A name without a letter or digit is <c>view</c>.
    /// </summary>
    public static string Slug(string name, ISet<string> taken)
    {
        StringBuilder slug = new StringBuilder();
        foreach (char letter in name.Normalize(NormalizationForm.FormKD))
        {
            if (char.IsAsciiLetterOrDigit(letter))
            {
                slug.Append(char.ToLowerInvariant(letter));
            }
            else if (slug.Length > 0 && slug[^1] != '-' && char.GetUnicodeCategory(letter) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                slug.Append('-');
            }
        }
        string text = slug.ToString().Trim('-');
        string slugText = text.Length == 0 ? "view" : text.Length > 60 ? text[..60].TrimEnd('-') : text;
        string unique = slugText;
        for (int number = 2; !taken.Add(unique); number++)
        {
            unique = $"{slugText}-{number}";
        }
        return unique;
    }

    /// <summary>
    /// Removes the pictures of an earlier generation that the new page does not list: the files of
    /// <paramref name="viewsFolder"/> named <c>name-number.png</c> or <c>name-number.webp</c> (the names this
    /// editor writes) that are not in <paramref name="kept"/>. Any other file stays.
    /// </summary>
    /// <param name="kept">The file names, without a folder, that the new page uses.</param>
    public static void DeleteUnused(string viewsFolder, IReadOnlySet<string> kept)
    {
        if (!Directory.Exists(viewsFolder))
        {
            return;
        }
        foreach (string file in Directory.EnumerateFiles(viewsFolder).ToList())
        {
            string extension = Path.GetExtension(file);
            if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".webp", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string stem = Path.GetFileNameWithoutExtension(file);
            int dash = stem.LastIndexOf('-');
            if (dash > 0 && int.TryParse(stem[(dash + 1)..], System.Globalization.NumberStyles.None, null, out _) && !kept.Contains(Path.GetFileName(file)))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>
    /// Removes the files an earlier generation made for the slug (<c>harbour-4096.png</c>, <c>harbour-1024.webp</c>),
    /// so a smaller largest size leaves no larger file behind.
    /// </summary>
    public static void DeleteFilesOf(string viewsFolder, string slug)
    {
        foreach (string file in Directory.EnumerateFiles(viewsFolder, slug + "-*").ToList())
        {
            string rest = Path.GetFileNameWithoutExtension(file)[(slug.Length + 1)..];
            string extension = Path.GetExtension(file);
            if (int.TryParse(rest, out _) && (extension.Equals(".png", StringComparison.OrdinalIgnoreCase) || extension.Equals(".webp", StringComparison.OrdinalIgnoreCase)))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>
    /// The render of a snapshot: its camera and frame, the layers and background chosen, the largest size
    /// as the long side.
    /// </summary>
    public static RenderRequest RequestOf(Snapshot snapshot, PreviewPageChoices choices) => new RenderRequest(
        (float)snapshot.X,
        (float)snapshot.Z,
        (float)snapshot.Distance,
        (float)snapshot.Yaw,
        (float)snapshot.Pitch,
        (float)snapshot.FieldOfView,
        (float)snapshot.Aspect,
        choices.MaxSize,
        LayersOf(choices.Include),
        choices.Background == PreviewBackground.Transparent ? RenderBackground.Transparent : RenderBackground.MapSky);

    /// <summary>
    /// What the render draws for the layers of the choices.
    /// </summary>
    public static RenderLayers LayersOf(PreviewLayers include)
    {
        RenderLayers layers = RenderLayers.None;
        foreach ((PreviewLayers layer, RenderLayers drawn) in new[]
        {
            (PreviewLayers.Water, RenderLayers.Water),
            (PreviewLayers.Decals, RenderLayers.Decals),
            (PreviewLayers.MapWideDecals, RenderLayers.MapWideDecals),
            (PreviewLayers.Props, RenderLayers.Props),
            (PreviewLayers.UnitsAndWrecks, RenderLayers.UnitsAndWrecks),
            (PreviewLayers.Sky, RenderLayers.Sky),
        })
        {
            if (include.HasFlag(layer))
            {
                layers |= drawn;
            }
        }
        return layers;
    }
}
