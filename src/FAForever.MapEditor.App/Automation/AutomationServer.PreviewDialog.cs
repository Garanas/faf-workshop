using System.Text.Json.Nodes;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Automation;

/// <summary>
/// The dialogs that show over the window in <c>state.dialog</c>: the question (<see cref="QuestionViewModel"/>) and
/// the preview page's dialog (user story M-11) with what its controls hold.
/// </summary>
public sealed partial class AutomationServer
{
    /// <summary>
    /// The dialog that is open over the window for the state, null when none is. The preview page's has
    /// <c>kind: "previewPage"</c>, a question <c>kind: "question"</c>.
    /// </summary>
    private JsonObject? DialogState()
    {
        if (model.Question.Describe() is JsonObject question)
        {
            question["kind"] = "question";
            return question;
        }
        return model.PreviewDialog.IsOpen ? DescribePreviewDialog(model.PreviewDialog) : null;
    }

    /// <summary>
    /// The preview page's dialog: its folder, a row per snapshot with its check box, the layers and the choices of
    /// background and largest size as they stand, the estimate and the error line.
    /// </summary>
    private static JsonObject DescribePreviewDialog(PreviewPageDialogViewModel dialog) => new JsonObject
    {
        ["kind"] = "previewPage",
        ["title"] = "Preview page",
        ["folder"] = dialog.Folder,
        ["snapshots"] = new JsonArray([.. dialog.Snapshots.Select(snapshot => (JsonNode)new JsonObject
        {
            ["id"] = snapshot.Id,
            ["name"] = snapshot.Name,
            ["description"] = snapshot.Description,
            ["chosen"] = snapshot.IsChosen,
            ["seesNoGround"] = snapshot.SeesNoGround,
        })]),
        ["chosenCount"] = dialog.ChosenCount,
        ["include"] = new JsonObject
        {
            ["water"] = dialog.Water,
            ["decals"] = dialog.Decals,
            ["mapWideDecals"] = dialog.MapWideDecals,
            ["props"] = dialog.Props,
            ["unitsAndWrecks"] = dialog.UnitsAndWrecks,
            ["sky"] = dialog.Sky,
        },
        ["background"] = dialog.TransparentBackground ? "transparent" : "sky",
        ["maxSize"] = dialog.MaxSize,
        ["sizes"] = new JsonArray([.. PreviewPageChoices.MaxSizes.Select(size => (JsonNode)JsonValue.Create(size))]),
        ["estimate"] = dialog.Estimate,
        ["error"] = dialog.Error,
    };
}
