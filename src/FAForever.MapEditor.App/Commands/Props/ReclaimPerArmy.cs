using System.Text.Json.Nodes;
using FAForever.MapEditor.App.ViewModels;
using FAForever.MapEditor.Project.Checks;
using MediatR;

namespace FAForever.MapEditor.App.Commands;

/// <summary>
/// The mass and energy of the props nearest to each spawn (user stories P-5, F-14), the numbers
/// the check <c>uneven-reclaim</c> compares; says them in the status line.
/// </summary>
/// <returns>Per army: its name, mass, energy and the props counted.</returns>
[EditorCommand("props.reclaimPerArmy", "Reclaim per army", Story = "P-5", Needs = Needs.Map)]
public sealed record ShowReclaimPerArmy : IRequest<JsonObject>;

public sealed class ShowReclaimPerArmyHandler(MainViewModel model) : IRequestHandler<ShowReclaimPerArmy, JsonObject>
{
    public Task<JsonObject> Handle(ShowReclaimPerArmy request, CancellationToken cancellationToken)
    {
        IReadOnlyList<ArmyReclaim> armies = model.Map is null ? [] : ReclaimChecks.PerArmy(model.Map.Document, model.Assets.Catalog);
        model.Status = armies.Count == 0
            ? "The map has no spawns to count reclaim for"
            : "Mass of reclaim per army: " + string.Join(", ", armies.Select(army => $"{army.Spawn.Army} {Math.Floor(army.Mass):0}"));
        return Task.FromResult(new JsonObject
        {
            ["armies"] = new JsonArray([.. armies.Select(army => (JsonNode)new JsonObject
            {
                ["army"] = army.Spawn.Army,
                ["mass"] = army.Mass,
                ["energy"] = army.Energy,
                ["props"] = army.Props,
            })]),
        });
    }
}
