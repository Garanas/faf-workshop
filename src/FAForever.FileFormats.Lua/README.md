# FAForever.FileFormats.Lua

Reads and writes the Lua that the data files of Supreme Commander: Forged Alliance are written in:
blueprints (`.bp`), a map's `_save.lua` and `_scenario.lua`, `mod_info.lua`. It parses that Lua
into plain values (`LuaData`), reads typed fields from them (`LuaTableReader`), and writes values
back as Lua source that reads back to the same data (`LuaSourceWriter`). It is pure managed code
with no dependencies, so it also runs in the browser (Blazor WebAssembly).

```
dotnet add package FAForever.FileFormats.Lua
```

```csharp
using FAForever.FileFormats.Lua;

string source = "Stats = { Health = 120, Tags = { 'LAND', 'TECH1' } }";

// Run the chunk: no functions to call, and the variables it assigns come back by name.
IReadOnlyDictionary<string, LuaData> globals =
    LuaSourceParser.Execute(source, new Dictionary<string, LuaFunction>());

var stats = new LuaTableReader((LuaData.Table)globals["Stats"]);
int? health = stats.Integer("Health");               // 120
IReadOnlyList<string> tags = stats.Strings("Tags");  // "LAND", "TECH1"
double? missing = stats.Number("Armor");             // null, not an error

string lua = LuaSourceWriter.Format(globals["Stats"]);  // Lua source that reads back to the same table
```

## What it does not do

It evaluates the data-only Lua of the game's files, not a Lua interpreter: tables, constants,
operators, variables and calls to functions you supply. Function definitions and control flow
(`if`, `for`, `while`) throw a `LuaSyntaxException`.

## More

- Source, issues and the guide to this library:
  [github.com/Garanas/faf-workshop](https://github.com/Garanas/faf-workshop)
  (the guide is `src/FAForever.FileFormats.Blueprints/AGENTS.md`, which covers Lua and Blueprints).
- MIT licence.
