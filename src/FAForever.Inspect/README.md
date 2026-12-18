# faf-inspect

Shows what is in a file of the game as the FileFormats libraries read it, whole or one part of it:
the skybox of a map, the header of a replay, the bones of a mesh, a weapon of a blueprint (`show`),
and where each part lies in the file (`layout`). For reading in a terminal, or as JSON for scripts
and agents.

```sh
dotnet run --project src/FAForever.Inspect -- show <file> [path] [--json] [--depth n] [--items n] [--all] [--format f]
dotnet run --project src/FAForever.Inspect -- layout <file> [path] [--json] [--depth n] [--items n] [--all] [--format f]
```

| File | Read with | The model |
|---|---|---|
| `.scmap` | `ScmapParser` | `Scmap` |
| `.scm` | `ScmParser` | `Scm` |
| `.fafreplay`, `.scfareplay` | `ReplayLoader`, in stages | `metadata` (FAF only), `header`, `body`; the body is read only when the path goes into it |
| `.lua` (`_save.lua`, `_scenario.lua`), `.bp` | `LuaSourceParser` with the map's functions (`VECTOR3`, `GROUP`, …) | the globals the file assigns (`Scenario`, `ScenarioInfo`) and the table of each blueprint call (`UnitBlueprint`), as raw Lua tables |
| `.zip` (a map from the vault) | `System.IO.Compression` | the files in it; `archive.zip!/folder/file.scmap` reads one of them, and the end of its path is enough (`archive.zip!/theta.scmap`) |

The format comes from the extension, else from the first bytes; `--format scmap|scm|replay|lua|zip`
overrides both. A Lua file that does more than assign data (a `_script.lua`, a mod's code) is not
readable: the evaluator runs data only.

## Paths

Fields are separated by dots and written as the output shows them (camel case for the libraries'
records, the file's own keys for Lua tables); case does not matter. Selectors in brackets:

| Selector | Selects |
|---|---|
| `[3]` | the element at position 3 of a list, counted from 0; on a Lua table the key 3, so `Weapon[1]` is the first weapon, as in Lua |
| `[2..5]`, `[10..]` | the elements from 2 to 5, from 10 to the end |
| `[*]` | every element of a list, every entry of an object or table |
| `[sourceId=1]` | the elements whose field reads as the value; `[type=IssueCommand]` matches the kind of an element too |
| `['Mass 139']` | a key that is not a plain name |

A position, range or filter right after a selector picks from what that selected:
`body.userInput[type=IssueCommand][sourceId=1][0..9]` is the first ten commands of source 1. After a
field it applies to each value: `decals[*].textures[0]` is the first texture of every decal.

```sh
faf-inspect show theta_passage.scmap skybox
faf-inspect show theta_passage.scmap "props[0..4].blueprint"
faf-inspect show 25717491.fafreplay header.armies --depth 1
faf-inspect show 25717491.fafreplay "body.userInput[type=SimCallback][0..4]" --depth 3
faf-inspect show uel0101_unit.bp UnitBlueprint.Weapon[1].RateOfFire
faf-inspect show theta_passage_save.lua "Scenario.MasterChain._MASTERCHAIN_.Markers[type=Mass]" --json
faf-inspect show theta_passage.v0001.zip!/theta_passage.scmap water --json
```

## Output

Text is an outline: `name: value` per line, a nested value indented below its name, and its kind in
brackets when a list holds several kinds (`(IssueCommand)`). Within `--depth` levels below the selected
value (2 by default) everything is written; deeper, an object shows its number of fields and a list
its number of elements. A list writes at most `--items` elements (20 by default) and names the path
of the rest. Raw bytes are their length and first sixteen bytes, a long list of numbers its type,
length, minimum, maximum and first elements. A path that finds nothing says what is there.

`--json` writes the same as JSON: one selected value as itself, several as an object keyed by their
paths. What the limits leave out is an object with `$` keys: `{"$fields": 12}`,
`{"$elements": 1040, "first": [...]}` (with `min` and `max` for numbers), `{"$bytes": 262272, "start": "…"}`,
`{"$notRead": "show … body"}`; an element of several kinds carries `"$type"`. `--all` lifts both limits.

The exit code is 0 when it wrote, 1 when the file or the path is wrong (the reason on standard
error), 2 when the arguments are.

## layout

Where each part of a binary file lies: its offset (hexadecimal), its length in bytes and its name,
with a detail where the name does not say what the bytes hold. The parts come from the libraries'
own readers (`ScmapParser.ReadSections`, `ScmParser.ReadSections`, `ReplayLoader.ReadLayout`), which
note where they read each part while they read it, so the layout is what the parser does. The parts
cover the file without gaps: bytes a reader skips are a part named `(not read)` (the padding before
each section of a mesh; a map has none).

| File | Parts |
|---|---|
| `.scmap` | the blocks in the order of the file (`header`, `preview`, `heightmap`, `lighting`, `water`, `decals`, `skybox`, `props`, …), each list with its `count` and its elements `[i]` |
| `.scm` | `header`, `boneNames`, `bones`, `vertices`, `indices`, `information` and the padding between them |
| `.fafreplay` | two spaces of offsets: `file` (the `metadata` line and the compressed `body`) and `stream` (the decompressed replay: the `header`, by field, and the `body`, one part per message with its type, tick and source) |
| `.scfareplay` | the same `stream`; the file is the stream |
| `.zip` | each file's local header and compressed data, the directory and the end record |

Lua files and blueprints are text: `layout` refuses them (use `show`).

Paths select parts by the names the layout gives: `skybox`, `decals[3]`, `props[10..20]`,
`heightmap[*]`. A replay's path goes into its stream unless it starts with `file`. Without a path
`layout` writes the parts of the file; with one, the selected part and one level below it
(`--depth` sets either). A list writes at most `--items` of its elements (20 by default) and says
where the rest start; parts with a name are always written.

```sh
faf-inspect layout theta_passage.scmap
faf-inspect layout theta_passage.scmap skybox
faf-inspect layout theta_passage.scmap "decals[3..4]" --depth 0
faf-inspect layout 25717491.fafreplay header
faf-inspect layout 25717491.fafreplay "body[0..30]"
faf-inspect layout 25717491.fafreplay file --json
faf-inspect layout theta_passage.v0001.zip
```

`--json` writes each part as `{"name", "offset", "length", "detail", "children"}`; children past the
depth are `{"$parts": n}`, a list past the limit `{"$elements": n, "first": [...]}`. The whole of a
replay is an object with `file` and `stream`.
