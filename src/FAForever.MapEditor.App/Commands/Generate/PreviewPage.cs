using System.Text.Json;
using System.Text.Json.Serialization;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Files.InMemory;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// Generates the map's preview page (user story M-11): <c>index.html</c>, one page without scripts about
/// the map, its pictures in <c>assets</c> and, for each chosen snapshot, its rendered picture in
/// <c>assets/views</c>, sized up to the largest size chosen (the print file). The map itself does not change.
/// <para>
/// A person gets the dialog (folder, snapshots, what is drawn, background, largest size, remembered in the
/// map). Automation and plugins name the folder (<paramref name="Folder"/>, else the folder used last) and
/// any choice they give, and the page is generated at once with the map's remembered choices for the rest;
/// <paramref name="Dialog"/> opens the dialog for them too.
/// </para>
/// </summary>
/// <param name="Folder">Where the page goes (made when missing).</param>
/// <param name="Snapshots">The ids of the snapshots to picture, separated by commas or as a JSON list of numbers; none
/// for no pictures, every one when left out.</param>
/// <param name="Include">What the pictures draw besides the terrain: <c>water</c>, <c>decals</c>, <c>mapWideDecals</c>,
/// <c>props</c>, <c>units</c>, <c>sky</c>, <c>all</c> or <c>none</c>, separated by commas.</param>
/// <param name="Background"><c>sky</c> (the map's) or <c>transparent</c>.</param>
/// <param name="MaxSize">The long side of the largest picture: 2048, 4096, 8192 or 16384.</param>
/// <param name="Dialog">Opens the dialog and generates nothing yet.</param>
/// <returns>The page's file; null when the dialog opened or the generation was cancelled.</returns>
[EditorCommand("generate.previewPage", "Preview page", Story = "M-11", Needs = Needs.Map | Needs.Idle)]
public sealed record GeneratePreviewPage(string? Folder = null, [property: JsonConverter(typeof(IdListConverter))] string? Snapshots = null,
    string? Include = null, string? Background = null,
    int? MaxSize = null, bool Dialog = false) : IRequest<string?>;

public sealed class GeneratePreviewPageHandler(MainViewModel model, IEditorDialogs dialogs) : IRequestHandler<GeneratePreviewPage, string?>
{
    public async Task<string?> Handle(GeneratePreviewPage request, CancellationToken cancellationToken)
    {
        bool anyArgument = request.Folder is not null || request.Snapshots is not null || request.Include is not null
            || request.Background is not null || request.MaxSize is not null;
        if (request.Dialog || (!anyArgument && dialogs is not DialogGuard { Quiet: true }))
        {
            model.PreviewDialog.Open();
            return null;
        }
        string folder = request.Folder ?? model.PreviewPageFolder
            ?? throw new InvalidOperationException("Give the folder the page goes into as the argument folder");
        return await model.GeneratePreviewPageAsync(folder, ChoicesOf(request, model.ShownDocument!));
    }

    /// <summary>
    /// The map's remembered choices with what the request names put over them.
    /// </summary>
    internal static PreviewPageChoices ChoicesOf(GeneratePreviewPage request, MapDocument document)
    {
        PreviewPageChoices choices = document.PreviewPage ?? new PreviewPageChoices();
        if (request.Snapshots is not null)
        {
            int[] ids = [.. request.Snapshots.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Select(text =>
                int.TryParse(text, out int id) ? id : throw new ArgumentException($"A snapshot is named by its id, a number, not '{text}'"))];
            choices = choices with { Snapshots = [.. ids] };
        }
        if (request.Include is not null)
        {
            choices = choices with { Include = LayersOf(request.Include) };
        }
        if (request.Background is not null)
        {
            choices = choices with
            {
                Background = request.Background.ToLowerInvariant() switch
                {
                    "sky" => PreviewBackground.Sky,
                    "transparent" => PreviewBackground.Transparent,
                    _ => throw new ArgumentException($"Unknown background '{request.Background}': sky or transparent"),
                },
            };
        }
        if (request.MaxSize is int size)
        {
            choices = PreviewPageChoices.MaxSizes.Contains(size)
                ? choices with { MaxSize = size }
                : throw new ArgumentException($"The largest size is {string.Join(", ", PreviewPageChoices.MaxSizes)}, not {size}");
        }
        return choices;
    }

    private static PreviewLayers LayersOf(string include)
    {
        PreviewLayers layers = PreviewLayers.None;
        foreach (string name in include.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            layers |= name.ToLowerInvariant() switch
            {
                "all" => PreviewLayers.All,
                "none" => PreviewLayers.None,
                "water" => PreviewLayers.Water,
                "decals" => PreviewLayers.Decals,
                "mapwidedecals" or "mapwide" => PreviewLayers.MapWideDecals,
                "props" => PreviewLayers.Props,
                "units" or "unitsandwrecks" => PreviewLayers.UnitsAndWrecks,
                "sky" => PreviewLayers.Sky,
                _ => throw new ArgumentException($"Unknown layer '{name}': water, decals, mapWideDecals, props, units, sky"),
            };
        }
        return layers;
    }
}

/// <summary>
/// A list of ids that arrives as text (<c>"1,2"</c>) or as a JSON list (<c>[1, 2]</c>, a lone number too) is the text
/// the command reads, the ids separated by commas.
/// </summary>
public sealed class IdListConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.Number:
                return reader.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
            case JsonTokenType.StartArray:
                List<string> ids = [];
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    ids.Add(reader.TokenType switch
                    {
                        JsonTokenType.Number => reader.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
                        JsonTokenType.String => reader.GetString()!,
                        _ => throw new JsonException("A list of ids holds numbers"),
                    });
                }
                return string.Join(',', ids);
            default:
                throw new JsonException("The ids are a text such as \"1,2\" or a list of numbers");
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
