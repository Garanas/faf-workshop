# faf-inspect

Shows what is in a file of the game as the FileFormats libraries read it, whole or one part of it:
the skybox of a map, the header of a replay, the bones of a mesh, a weapon of a blueprint (`show`);
where each part lies in the file (`layout`); its bytes with the fields named (`hex`); where a value
occurs (`find`); one part as a file of its own (`extract`); what differs between two files (`diff`).
For reading in a terminal, or as JSON for scripts and agents.

```sh
dotnet run --project src/FAForever.Inspect -- show <file> [path] [--json] [--depth n] [--items n] [--all] [--format f]
dotnet run --project src/FAForever.Inspect -- layout <file> [path] [--json] [--depth n] [--items n] [--all] [--format f]
dotnet run --project src/FAForever.Inspect -- hex <file> <path | offset[:length]> [--bytes n] [--all] [--space s] [--json]
dotnet run --project src/FAForever.Inspect -- find <file> <text> | --bytes hex | --float x | --int n [--in path] [-i] [--json]
dotnet run --project src/FAForever.Inspect -- extract <file> [path] -o <output> [--as raw|png|pgm] [--stretch]
dotnet run --project src/FAForever.Inspect -- diff <a> <b> [path] [--layout] [--tolerance x] [--items n] [--all] [--json]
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
| `.scmap` | the blocks in the order of the file (`header`, `preview`, `heightmap`, `lighting`, `water`, `decals`, `skybox`, `props`, …), each list with its `count` and its elements `[i]`; the fields of the blocks and elements (`lighting.sunColor`, `props[3].position`, `skybox.planets[0].uv`); an embedded image as its `size` and its `file` |
| `.scm` | `header` (its twelve numbers), `boneNames`, `bones` and `vertices` (each element by field), `indices`, `information`, and the padding between them |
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

A replay's messages are parts without fields: their type, tick and source are in the detail.

## hex

The bytes of a part, sixteen to a line with their printable characters, each field starting a line
with its name beside it. The target is a path of the layout, or an offset and a length
(`0x60552:32`, decimal too; an offset alone gives `--bytes` bytes), counted in a replay's stream unless
`--space file`. At most `--bytes` bytes are written (256 by default; `--all` for every byte), and the
last line says how to go on.

```
$ faf-inspect hex theta_passage.scmap lighting
lighting (0x0006054c, 92 bytes):
0x0006054c  7b 14 ae 3f                                      {..?              lightingMultiplier
0x00060550  ba af 95 3e 81 d8 a5 3e 07 58 66 3f              ...>...>.Xf?      sunDirection
…
```

`--json` gives per selected part its fields, each with its path, offset, length and bytes as a
hexadecimal string (`$notShown` counts the bytes past the limit).

## find

Where a value occurs, with the innermost part that holds it and the offset within that part:

```
$ faf-inspect find theta_passage.scmap --float 17.5
2 places of float 17.5:
0x000605a9  float32  water.elevation +0
0x00098ad9  float32  stratumMasks[0].file +19323
```

Text is looked for in UTF-8 and UTF-16 (`-i` ignores the case of ASCII letters); `--bytes 4d6170`,
`--float 17.5` (32 bits) and `--int 60` (32 bits) as the file writes them, little-endian. A replay is
searched in its file and its decompressed stream. `--in skybox` searches one part, `-n` limits the
places written (20 by default). Text files (Lua, blueprints) are searched too, as one part named
`text`. The exit code is 0 whether or not anything was found; the first line gives the count.

## extract

Writes one part to a file of its own (`-o`), the whole file without a path: the way to take a file
out of an archive (`extract map.zip!/map.scmap -o map.scmap`). An embedded file gives its contents
(`extract theta.scmap preview -o preview.dds`, also `waterMap`, `normalMaps[0]`, `stratumMasks[1]`);
a replay's `stream` is a replay of its own (`extract 23225104.fafreplay stream -o 23225104.scfareplay`).

With an output ending in `.png` or `.pgm` (or `--as png|pgm`), a map's grids become greyscale
pictures: `heightmap` as 16 bits, (width + 1) by (height + 1); `waterFoamMask`, `waterFlatnessMask`
and `waterDepthBiasMask` at half the map's size; `terrainTypes` at the map's size, one byte a type.
Both hold the values of the map exactly, for terrain tools (World Machine, Gaea, GIMP); PNG also
opens in any image viewer and browser, PGM (netpbm's greymap: a line of text, then the samples) is
read by image tools and a few lines of any language. A heightmap uses a small part of its 16 bits, so
it looks almost black: `--stretch` makes its lowest value black and its highest white, in 8 bits, for
looking at it (the values themselves are then lost).

```sh
faf-inspect extract theta_passage.scmap heightmap -o height.png             # exact, 16 bits
faf-inspect extract theta_passage.scmap heightmap -o look.png --stretch     # to look at
faf-inspect extract theta_passage.scmap terrainTypes -o types.pgm
```

## diff

What differs between two files of one format, field by field as the library reads them: a map
before and after the editor's export, a mesh and the same mesh written back, two blueprints, two
replays' lobbies.

```
$ faf-inspect diff theta_passage.scmap exported.scmap
2 differences between theta_passage.scmap (a) and exported.scmap (b):
  heightmap.samples[500]: 766 → 767
  lighting.bloom: 0.08 → 0.25
```

- A path narrows it down (`diff a.scmap b.scmap lighting`), as `show` takes it.
- A field only one side has is `only in a` or `only in b`; a list of another length says so, then
  compares element by element, **by position**: one extra element early in a list (an input of a
  replay) makes every later one differ.
- A list of numbers with more than five differing elements is one line: how many differ, by how much
  at most, and the first five (`heightmap.samples: 66,013 of 66,049 elements differ, by at most
  1690: [0] 766 → 1146, …`). Raw bytes (a texture) say how many bytes differ and where the first is.
- `--tolerance 1e-6` counts numbers that differ by at most that much as equal, for floats that went
  through a conversion.
- `--layout` compares the bytes of each part as `layout` names them, for a writer that writes the
  same values in other bytes (`lighting.bloom: 4 bytes at 0x00060590, from byte 0: 0ad7a33d →
  0000803e`).
- At most `--items` differences are written (30 by default; `--all` for every one); the first line
  gives the count. `--json` writes `{"count", "differences": [{"path", "change", "a", "b"}]}`, with a
  `description` in place of `a` and `b` for a summarised difference. The exit code is 0 whether or
  not the files differ, 1 when a file or the path is wrong.
