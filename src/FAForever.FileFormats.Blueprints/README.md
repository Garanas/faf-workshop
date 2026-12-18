# FAForever.FileFormats.Blueprints

Reads the blueprint files (`.bp`) of Supreme Commander: Forged Alliance into typed records: units
(`BlueprintUnit`, with its weapons and enhancements), projectiles, props, meshes and effects. It
decodes blueprint ids (`ueb0101` is a UEF structure: `BlueprintIds`), names units (`UnitNames`),
numbers the factions the way the lobby does (`Faction`), and holds compact unit summaries
(`UnitSummary`, `UnitData`) that compare one game version with another. It is pure managed code
without file access, so it also runs in the browser (Blazor WebAssembly): you supply the text.

```
dotnet add package FAForever.FileFormats.Blueprints
```

```csharp
using FAForever.FileFormats.Blueprints;

string text = File.ReadAllText("uel0201_unit.bp");

// The game path of the file decides the blueprint id, as it does in the game.
IReadOnlyList<Blueprint> blueprints = BlueprintParser.Parse(text, "/units/uel0201/uel0201_unit.bp");

if (blueprints[0] is BlueprintUnit unit)
{
    string id = unit.BlueprintId;                         // "uel0201"
    double? health = unit.Defense.MaxHealth;              // null when the file does not set it
    int? tech = unit.TechLevel;                           // 1, from the categories
    double? damage = unit.Weapons[0].Damage;
    Faction? faction = BlueprintIds.GetFaction(id);       // Faction.Uef
    string? name = UnitNames.GetOrNull(id);               // the display name, from the game's data
    var table = unit.Raw;                                 // the full table, for fields without a property
}
```

## What it does not do

- It holds a chosen subset of each blueprint's fields; `Raw` has the rest.
- Values are as written in the file, before the game's post-processing (merging mod blueprints,
  generated fields). Most units leave out `General.TechLevel`: use `BlueprintUnit.TechLevel`.
- It does not read the game's archives or the folder layout: you pass one file's text.
- `UnitNames` covers the units of the base game and FAF, not mods.

## More

- Source, issues and the guide to this library:
  [github.com/Garanas/faf-workshop](https://github.com/Garanas/faf-workshop)
  (the guide is `src/FAForever.FileFormats.Blueprints/AGENTS.md`).
- Field meanings follow `engine/Core/Blueprints/` in the
  [FA repository](https://github.com/FAForever/fa).
- MIT licence.
