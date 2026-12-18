# faf-inspect

Shows what is in a file of the game as the FileFormats libraries read it, whole or one part of it:
the skybox of a map, the header of a replay, the bones of a mesh, a weapon of a blueprint. For
reading in a terminal, or as JSON for scripts and agents.

```sh
dotnet run --project src/FAForever.Inspect -- show <file> [path] [--json] [--depth n] [--items n] [--all] [--format f]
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
