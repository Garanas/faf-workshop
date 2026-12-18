# Agent guide: src/ (the shipped code)

Everything under `src/` ships: the libraries, the hosted app and the map editor. Tests, benchmarks
and the sandbox live next to this folder. The repository-wide guide is [`../AGENTS.md`](../AGENTS.md);
the table names each project's guide, read it before working in that project:

| Project | Guide | What it is |
|---|---|---|
| `FAForever.FileFormats.Lua` | [Blueprints guide](FAForever.FileFormats.Blueprints/AGENTS.md) | Lua values and the data-only Lua evaluator |
| `FAForever.FileFormats.Blueprints` | [its guide](FAForever.FileFormats.Blueprints/AGENTS.md) | Blueprint files, blueprint ids, unit names, factions |
| `FAForever.FileFormats.Map` | [its guide](FAForever.FileFormats.Map/AGENTS.md) | Map files: `.scmap`, `_save.lua`, `_scenario.lua` |
| `FAForever.FileFormats.Mesh` | [its guide](FAForever.FileFormats.Mesh/AGENTS.md) | Meshes (`.scm`): read with `ScmParser`, write with `ScmWriter`, as glTF with `GlbWriter` and `GlbReader`, drawn as a picture with `MeshPreview` |
| `FAForever.FileFormats.Replay` | [its guide](FAForever.FileFormats.Replay/AGENTS.md) | The replay parser (benchmarked, fingerprint-tested) |
| `FAForever.Vault.Viewer` | [its guide](FAForever.Vault.Viewer/AGENTS.md) | Blazor WebAssembly app |
| `FAForever.Vault.Server` | the root guide | Static host, OAuth token proxy, link previews |
| `FAForever.MapEditor.Project` | [its guide](FAForever.MapEditor.Project/AGENTS.md) | The map editor's model, its project format (JSON + PNG) and the export to the game's files |
| `FAForever.MapEditor.Cli` | the editor's guide | `faf-map unpack` / `pack [--version N] [--watch]` / `preview` / `workspace init\|convert\|status` / `editor <command>` |
| `FAForever.Inspect` | [its README](FAForever.Inspect/README.md) | `faf-inspect show <file> [path]`: any format of the libraries, whole or one part, as text or JSON; `layout`, `hex`, `find`, `extract`: its bytes, by part and field; `diff`: two files compared |
| `FAForever.MapEditor.App` | [its guide](FAForever.MapEditor.App/AGENTS.md) | The map editor's window (Avalonia), its automation server |

## Dependencies point one way

```
Vault.Server → Vault.Viewer → FileFormats.Replay → FileFormats.Blueprints → FileFormats.Lua
                     └──────→ FileFormats.Map ─────────────────────────→ FileFormats.Lua
MapEditor.App → MapEditor.Project → FileFormats.Map, FileFormats.Blueprints, FileFormats.Mesh
MapEditor.Cli ──┘
Inspect → FileFormats.Map, FileFormats.Mesh, FileFormats.Replay, FileFormats.Blueprints
```

- A `FileFormats` library never references `Vault`, and a lower library never references a higher
  one. When two libraries need the same type, it moves down (that is why `Faction` lives in
  Blueprints and `LuaData` in Lua).
- The Server hosts: static files, the token proxy and link previews. It may use the FileFormats
  libraries for those previews (the unit pages' cards read the unit data with Blueprints), and must
  hold no secrets or session state.

## Rules for the FileFormats libraries

- **They run in the browser.** The Viewer executes them in the WebAssembly interpreter: single
  threaded, no filesystem. Keep them pure managed code: no native dependencies, no `Task.Run`, no
  threads. Entry points take text, bytes or a stream; helpers that read from disk
  (`ReplayLoader.*FromDisk`) are conveniences for desktop callers and must stay thin wrappers.
- **Data in, records out.** Public results are immutable records; logic is small pure static
  functions (`ReplaySemantics`, `ReplayAnalysis`, `BlueprintIds`). No global mutable state.
- **Mirror the game, and say where from.** When code reproduces game behaviour or data, the doc
  comment names the source in the FA repository (e.g. `lua/system/Blueprints.lua`), so it can be
  re-checked after a game update.
- **Document every public member** with an XML doc comment, in the style of the root guide's
  "Writing style: code and comments". The libraries build with `GenerateDocumentationFile`, so a
  missing one is warning CS1591, and the comments ship in the packages as IntelliSense.
- **They are published packages** (nuget.org, see the root guide, "Packages"). A public member is a
  contract: renaming or removing one is a breaking change that bumps the major version. New API is
  added with care, and an implementation detail stays `internal` (`InternalsVisibleTo` for the
  library's test project when the tests need it).
- Every behaviour change needs a test in the matching `tests/` project (see `../tests/AGENTS.md`).
- **Where a reader reads.** `ScmapParser.ReadSections`, `ScmParser.ReadSections` and
  `ReplayLoader.ReadLayout` report the offset and length of each part of a file (`faf-inspect
  layout`). The readers note them with `Shared/SectionRecorder.cs`, a file compiled into each of
  these libraries (linked in their csproj), through an optional recorder that is null in a normal
  parse. The map and mesh readers name each field with an overload of their `Reader` that takes the
  field's name (`r.Single("bloom")`). A reader that reads a new field notes it too: the tests check
  that the parts cover every byte.

## Conventions

- Folder name = project name = assembly name = root namespace. A file is named after its main
  type; small companions (an enum, a delegate, an exception) may share it.
- Libraries use block-scoped namespaces (`namespace X { ... }`), the Viewer file-scoped ones.
  Match the file you are in.
- Build settings shared by all projects (target framework, nullable, implicit usings) live in
  `../Directory.Build.props`. `Directory.Build.props` in this folder makes the FileFormats
  libraries NuGet packages (one version for all, the licence, the README, the documentation file)
  and marks the apps not packable. A csproj lists its packages and references, and a library's
  csproj its one-sentence `Description` and its `PackageTags`. Package versions live only in
  `../Directory.Packages.props`.

## Adding a library

1. `src/FAForever.FileFormats.<Name>/FAForever.FileFormats.<Name>.csproj` with its references, a
   one-sentence `Description` and `PackageTags`, and a `README.md` next to it: the package's page on
   nuget.org (what it reads and writes, `dotnet add package`, a short example, a link to the
   repository, the licence). The publish workflow packs every `src/FAForever.FileFormats.*/`.
2. `dotnet sln FAForever.sln add --solution-folder FileFormats <csproj>`.
3. A test project in `tests/` (see its guide) and, if it has non-obvious rules, an `AGENTS.md` here
   with a `CLAUDE.md` containing `@AGENTS.md` next to it.
4. If the Viewer references it, add its csproj to the restore layer of the `Dockerfile` (the
   restore runs before `src/` is copied, so a missing project fails the image build only).
5. List it in the table above, in the root guide and in `README.md`.
