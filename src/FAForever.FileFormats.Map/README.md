# FAForever.FileFormats.Map

Reads and writes the files of a Supreme Commander: Forged Alliance map folder: the binary `.scmap`
(file versions 53, 56 and 60: heightmap, terrain layers, lighting, water, decals, props and the
embedded DDS textures), the `_save.lua` (markers, areas, chains, armies and their units) and the
`_scenario.lua` (name, size, teams). It also generates the game's navigational mesh for a map,
finds routes over it and tells the role of each mass spot. The library is pure managed code, so it
runs in the browser as well as on the desktop. Parsed maps write back to the same bytes (`.scmap`)
or the same content (the Lua files).

```sh
dotnet add package FAForever.FileFormats.Map
```

```csharp
using FAForever.FileFormats.Map;

Scmap scmap = ScmapParser.Parse(File.ReadAllBytes("theta_passage.scmap"));
MapSave save = MapSaveParser.Parse(File.ReadAllText("theta_passage_save.lua"));
MapScenario scenario = MapScenarioParser.Parse(File.ReadAllText("theta_passage_scenario.lua"));

Console.WriteLine($"{scenario.Name}: {scmap.Width} by {scmap.Height} ogrids, "
    + $"{save.GetMarkers("Mass").Count()} mass spots, {scenario.PlayerArmies.Count} players");

// Which units can walk between the start positions?
MapNavigation navigation = NavGenerator.Generate(scmap, save, NavGenerator.FindPlayableArea(scenario, save));
var starts = scenario.PlayerArmies.Select(army => save.GetMarker(army)!.Position).ToList();
Console.WriteLine(navigation.FindConnectingLayer(starts)?.ToString() ?? "only air units");

File.WriteAllBytes("copy.scmap", ScmapWriter.Write(scmap));
```

## What it does not do

- It does not read a map's textures, scripts or the zip of a vault map apart from the entries
  `MapArchive` locates; it keeps the textures of the `.scmap` as DDS bytes and does not decode them.
- It does not run a map's scripts, and it keeps the platoons, orders and platoon builders of co-op
  saves out of `MapSaveWriter`'s output.
- The navigational mesh follows the game's regions but not its quadtrees or its label numbers, and
  has not been compared with the game's own output yet.
- Fields whose meaning the engine's reader does not reveal are documented as unverified.

## Links

- Source and issues: <https://github.com/Garanas/faf-workshop>
- The library's guide (the `.scmap` layout block by block, sources and known gaps):
  <https://github.com/Garanas/faf-workshop/blob/main/src/FAForever.FileFormats.Map/AGENTS.md>

MIT licence.
