# Agent guide: faf-workshop

A .NET 10 solution for parsing and analysing Supreme Commander: Forged Alliance (Forever) replays,
with a Blazor WebAssembly front-end for searching the FAForever vault and inspecting replays.

This file holds what applies everywhere. Each top-level folder and seven projects have their own
guide, which agents that support nested guides pick up when they touch files there. Read it before
planning work there:

- **Folders:** [`src/AGENTS.md`](src/AGENTS.md) (dependency rules, library rules, adding a library),
  [`tests/AGENTS.md`](tests/AGENTS.md) (running, assets, the fingerprint test),
  [`benchmarks/AGENTS.md`](benchmarks/AGENTS.md) (running, logging results),
  [`sandbox/AGENTS.md`](sandbox/AGENTS.md) (the scratch CLI).
- **Replay parser work** (`FAForever.FileFormats.Replay`):
  [`src/FAForever.FileFormats.Replay/AGENTS.md`](src/FAForever.FileFormats.Replay/AGENTS.md) covers the
  replay model's semantics (entity ids, `ClearQueue`, lobby data, Lua booleans), game-data tables.
- **Blueprint and Lua work** (`FAForever.FileFormats.Blueprints`, `FAForever.FileFormats.Lua`):
  [`src/FAForever.FileFormats.Blueprints/AGENTS.md`](src/FAForever.FileFormats.Blueprints/AGENTS.md) covers
  the blueprint parser, the Lua evaluator, blueprint ids and unit names.
- **Map work** (`FAForever.FileFormats.Map`):
  [`src/FAForever.FileFormats.Map/AGENTS.md`](src/FAForever.FileFormats.Map/AGENTS.md) covers the
  `.scmap` versions, the map's Lua files, the navigational mesh and the test maps.
- **Mesh work** (`FAForever.FileFormats.Mesh`):
  [`src/FAForever.FileFormats.Mesh/AGENTS.md`](src/FAForever.FileFormats.Mesh/AGENTS.md) covers the
  `.scm` and `.sca` layouts as the engine reads them (from the faf-re reconstruction), how the engine
  draws a mesh (skinning, LODs, texture and shader names), glTF's conventions and other tools' quirks.
- **Map editor work** (`FAForever.MapEditor.Project`, `FAForever.MapEditor.Cli`):
  [`src/FAForever.MapEditor.Project/AGENTS.md`](src/FAForever.MapEditor.Project/AGENTS.md) covers the
  editor's model, the project format, undo and what the export to the game's files derives;
  [`src/FAForever.MapEditor.App/AGENTS.md`](src/FAForever.MapEditor.App/AGENTS.md) the window, how
  to drive a running editor (automation) to check a change, and the checklist every feature of
  the window goes through (automation command, labels, headless test, performance spans).
- **UI work** (`FAForever.Vault.Viewer`): [`src/FAForever.Vault.Viewer/AGENTS.md`](src/FAForever.Vault.Viewer/AGENTS.md)
  covers WebAssembly rules, styling and theming, icons, shareable view state (the URL guardrails),
  the Moderation tab and its AI prompt, analytics, Playwright.

## Solution layout

Folders by role (`src/`, `tests/`, `benchmarks/`, `sandbox/`); the solution groups the projects by
product in the solution folders `FileFormats`, `Vault` and `MapEditor`.

| Project | Purpose |
|---|---|
| `src/FAForever.FileFormats.Lua` | Lua values (`LuaData`), their formatter, and an evaluator for the data-only Lua that game files are written in. |
| `src/FAForever.FileFormats.Blueprints` | Blueprint files (`.bp`), blueprint ids, unit names and factions. References Lua. |
| `src/FAForever.FileFormats.Map` | Map files: the binary `.scmap` (versions 53, 56, 60) and the `_save.lua` / `_scenario.lua` next to it. References Lua. |
| `src/FAForever.FileFormats.Mesh` | Meshes of units and props (`.scm`, version 5): bones, vertices, triangles; written back or as glTF (`.glb`) and read from it; drawn into a small picture without a graphics card (`MeshPreview`). References nothing. |
| `src/FAForever.FileFormats.Replay` | Core replay parser (the crown jewel: change with care, it is benchmarked and heavily tested). References Lua and Blueprints. |
| `src/FAForever.Vault.Viewer` | Standalone Blazor WebAssembly app (UI). Tailwind CSS v4, no component library. |
| `src/FAForever.MapEditor.Project` | The map editor's model of a map, its project format (JSON + PNG) and the import and export of the game's files. References Map, Blueprints and Mesh; desktop only (Magick.NET). |
| `src/FAForever.MapEditor.Cli` | `faf-map`: unpack a map folder into a project, pack a project into a map folder (`--watch` to repack on every change), send commands to a running editor (`editor`). |
| `src/FAForever.MapEditor.App` | `faf-map-editor`: the map editor's window (Avalonia 12), with an automation server (`--automation <port>`). |
| `src/FAForever.Inspect` | `faf-inspect show <file> [path]`: a file of any of the libraries' formats (`.scmap`, `.scm`, replays, `.lua`, `.bp`, a vault `.zip`) as its library reads it, whole or one part (`skybox`, `header.armies[0]`), as text or JSON; `layout` where each part of a binary file lies (offset, length); `hex`, `find` and `extract` its bytes, by field; `diff` what differs between two files. References Map, Mesh, Replay and Blueprints. |
| `src/FAForever.Vault.Server` | Minimal ASP.NET Core host: serves the Viewer's static files, proxies the OAuth token exchange **and** fills in link previews for replay, unit and About pages. |
| `tests/FAForever.FileFormats.*.Tests` | MSTest suites, one per library, with real assets under `assets/`. |
| `benchmarks/FAForever.FileFormats.Replay.Benchmarks` | BenchmarkDotNet harness. |
| `sandbox/FAForever.FileFormats.Replay.Sandbox` | CLI scratch pad. |

Shared MSBuild settings: `Directory.Build.props` at the root (target framework, nullable, implicit
usings) for every project; `src/Directory.Build.props` makes the FileFormats libraries NuGet
packages (one version for all five, the licence, the README, the generated documentation file) and
the apps not packable; `tests/Directory.Build.props` adds the MSTest packages and
`tests/Directory.Build.targets` copies each test project's `assets/` to the output. A new test
project only lists its project reference.

## Commands

```sh
dotnet build FAForever.sln                              # build everything
dotnet test FAForever.sln                               # run every test project
dotnet pack src/FAForever.FileFormats.Replay -c Release -o packages   # a library as a NuGet package (every library: see "Packages")
dotnet watch --project src/FAForever.Vault.Server       # run the hosted app on http://127.0.0.1:5080
dotnet run --project src/FAForever.Inspect -- show <file> [path] [--json]   # what a game file holds (see its README)
dotnet run --project src/FAForever.Inspect -- layout <file> [path] [--json] # where each part of it lies (also hex, find, extract, diff)
dotnet run --project src/FAForever.MapEditor.App -- [folder] [--automation 5371]   # the map editor
faf-map guide build --out docs/guide --port 5399 --settings <scratch settings>   # the editor's guide from its tours (check, render too)
tools/tailwindcss.exe -i Styles/app.css -o wwwroot/css/app.css --watch   # from src/FAForever.Vault.Viewer/
```

VS Code: tasks `build`, `test`, `test: watch`, `server`, `viewer`, `tailwind: watch`, `benchmark`,
`editor` and `editor: open a map` (asks for a folder; both with automation on port 5371).

- The server **must** run on `http://127.0.0.1:5080` in development: the development OAuth client only
  accepts loopback redirect URIs, and `wwwroot/appsettings.json` pins `RedirectUri` to that origin.
- Deployment: a container image (`Dockerfile`: the Server with the Viewer) is built and pushed to
  `ghcr.io/garanas/faf-workshop` on every push to the `deploy/production` branch; releasing is
  `git push origin main:deploy/production`; pushes to `main` build no image
  (`.github/workflows/docker.yml`, after the tests); its `deploy` job then has the VPS pull the image
  over SSH (environment `production`). It runs behind Traefik at https://vault.jipwijnia.nl.
  Everything about the server (compose stack, setup script, deploy key, runbook) lives in a
  separate public repository, [Garanas/jipwijnia-vps](https://github.com/Garanas/jipwijnia-vps); try
  the image locally with `docker build -t faf-workshop . && docker run --rm -p 8080:8080 faf-workshop`.
  The map editor is built on every push to `main` too (`.github/workflows/map-editor.yml`, also
  run by hand): one standalone executable each for Windows (`win-x64`), Linux (`linux-x64`) and
  macOS (`osx-arm64`), self-contained and single file (the runtime and native libraries inside,
  its version carrying the commit), kept 90 days as the artifacts `faf-map-editor-<rid>-<commit>`
  (the executable is named `faf-map-editor-<commit>`, `.exe` on Windows; the Windows exe as it is,
  the others in a tar `faf-map-editor-<rid>-<commit>.tar.gz` that keeps the executable bit). The Linux build is
  started on a virtual display first (`tools/editor-smoke.sh`: the setup page, automation, a
  screenshot, closing) and draws a map of the tests in the 3D view on Mesa's software OpenGL
  (`tools/editor-smoke-3d.sh`; artifact `faf-map-editor-smoke-linux`); the macOS build is not started.
  **Linux works** (Ubuntu 24.04, 2026-10-11): the editor, its 3D view (desktop OpenGL 3.3+; without a
  graphics driver `FAF_MAP_EDITOR_SOFTWARE_GL=1`), the App, Project, Cli and Map tests, and files named
  in any case (the editor's guide, "Linux and macOS"). **macOS is untested**: never started, its file
  dialogs, OpenGL (Apple's 4.1, deprecated) and default folders unchecked.
  The footer shows the commit a build came from (`src/FAForever.Vault.Viewer/Services/BuildInfo.cs`; CI
  passes it as the `SOURCE_REVISION` build argument, since the image build has no `.git`).
- Packages: the five FileFormats libraries are published to nuget.org under their project names
  (`.github/workflows/packages.yml`, after the tests) when a tag `libraries/<version>` is pushed.
  They share one version, set in `src/Directory.Build.props`, which the tag must match; a release is
  bump the version, commit, `git tag libraries/<version>`, push the tag. Run by hand, the workflow
  packs without publishing and keeps the packages as an artifact. Each library's `README.md` is its
  page on nuget.org, and its csproj carries its `Description` and `PackageTags`. The packages ship
  the doc comments, so the libraries build without CS1591 (every public member documented, see
  "Writing style: code and comments"), and their public surface is a contract: renaming or removing
  a public member is a breaking change that bumps the major version. nuget.org issues the
  publishing key to the workflow itself (trusted publishing); the owner's setup is in `docs/TODO.md`.

## External FAForever endpoints (verified 2026-10)

| Endpoint | Auth | CORS | Notes |
|---|---|---|---|
| `https://hydra.faforever.com/oauth2/auth` | — | n/a (redirect) | OAuth2 authorization endpoint (Ory Hydra), PKCE S256. |
| `https://hydra.faforever.com/oauth2/token` | PKCE | **none** | Browsers cannot call it; the Server proxies it at `/api/oauth/token`. |
| `https://api.faforever.com/data/*` | Bearer token required (401 otherwise) | `*` | JSON:API (Elide) with RSQL filters; call directly from the browser. |
| `https://api.faforever.com/me` | Bearer token | `*` | Current user. |
| `https://api.faforever.com/game/{id}/replay` | anonymous | `*` | 302 → `content.faforever.com/replays/...fafreplay`; browser fetch can follow it. Do **not** proxy replay downloads. |
| `https://content.faforever.com/maps/previews/small/{map}.png` | anonymous | n/a for `<img>` | Map preview images (`large/` too, used for link previews). |
| `https://content.faforever.com/maps/{folder}.zip` | anonymous | `*` | A map version's archive; the folder is lower case (the server is case sensitive). Range requests work (206) with an explicit range; a suffix range (`bytes=-n`) is not a CORS-safelisted header and fails, so ask HEAD for `Content-Length` first. `Content-Range` is not exposed. |
| `https://api.faforever.com/maps/upload` | Bearer token, scope `upload_map` | not checked | The map editor's upload (M-8): `POST` multipart, `file` (the zip, a name ending in `.zip`) and `metadata` (JSON `{"isRanked": false}`); 200 and no body, or 422 with JSON:API errors. Details in `src/FAForever.MapEditor.Project/AGENTS.md`, "The vault". Never call it from tests or automation. |
| `https://api.faforever.com/data/mapVersionReview` | Bearer token | `*` | Map reviews (score 1 to 5, text). Post to `/data/mapVersion/{id}/reviews` with the player as relationship, patch or delete `/data/mapVersionReview/{id}`; only the author may change one (as the FAF client does). |
| `https://mapgen.services.atlantishq.de/api-dev/request/preview/{map}` | anonymous | **none** (fine for `<img>`) | Previews of generated maps (`neroxis_map_generator_{version}_{seed}_{options}`), 256 px PNG of the whole map, transparent outside the playable area. Rendered on request (a new map takes seconds); a 500 for a map it cannot render. Every generator version is accepted, but rendering can still fail: `1.22.2_vi45m3weufsq2_byhaf7yebubqe3kl` (replay 27907732) gets "The generation request failed for unknown reasons" while 1.21.2 maps render (verified 2026-10-07). |

OAuth clients (both public, PKCE):
- Production: our own client "Web vault by Jip Wijnia" (`54576b8e-14bc-473d-9f85-31e6327c9e3b`,
  registered in [FAForever/gitops-stack#333](https://github.com/FAForever/gitops-stack/pull/333),
  `apps/ory-hydra/values.yaml`), set in `wwwroot/appsettings.Production.json`. Its only redirect URI
  is `https://vault.jipwijnia.nl/`; it does not accept loopback.
- Development: the official FAF desktop client (`2e8808cf-5889-469b-b2c3-01f0cc58c4af`, in
  `wwwroot/appsettings.json`), which accepts loopback redirects without a path, hence the fixed dev
  port and a redirect URI of exactly `http://127.0.0.1:5080`.

## Conventions

- C#: nullable enabled, implicit usings, records for data, `PascalCase` members. Match the existing
  style of the file you touch; the core library favours small immutable records and pure static
  functions (`ReplaySemantics`, `ReplayAnalysis`).
- NuGet versions live **only** in `Directory.Packages.props` (central package management).
- UI text is English. Code identifiers are English.
- Write text (UI, comments, docs) for a reader who never saw an earlier version. When a correction
  rewrites it, state what is true; do not contrast with the wording it replaces ("not X", "no
  longer", "instead of the old"), unless the reader would otherwise assume X. History belongs in
  the commit message.
- Tests: MSTest with `[DataRow]` over the real assets in each test project's `assets/` (replays in `tests/FAForever.FileFormats.Replay.Tests/assets/`).
- Keep the Server minimal: static hosting, the token proxy and link previews. It must never hold
  secrets or session state.
- Link previews (`src/FAForever.Vault.Server/ReplayLinkPreview.cs`): unfurlers (Discord, X, Slack) do not
  run the app, so `/replays/{id}` is served as `index.html` with that replay's Open Graph tags in place
  of the default block between `<!-- Link preview` and `<!-- /Link preview -->`. The data is the
  replay file's first line (its JSON metadata), fetched anonymously with a Range request; the replay
  itself is never downloaded or passed on. Cards are cached in memory (a day; failures five minutes)
  and uncached lookups are rate-limited per client address. Map names come from the vault folder
  (`osiris.v0006` becomes "Osiris"); the original maps (`scmp_009`, `x1mp_017`) have only a code, so
  their card shows no name.
- Map pages (`/maps/{folder}`, `MapLinkPreview.cs`): the map's name from the folder and the vault's large
  preview, nothing fetched. The route is needed for the page itself too: a folder like
  `theta_passage.v0001` looks like a file name, which `MapFallbackToFile` leaves out (a 404 without it).
- Link previews of the other pages (`PageLinkPreview.cs`, same block, helpers in `LinkPreviewHtml.cs`):
  the unit pages get a card about the units in their address (`units/database?unit=`, `compare=`,
  `version=`, `units/history?units=`, the old `/units?unit=`), read from the app's own unit data with
  FAForever.FileFormats.Blueprints, with the unit's icon as a small image; a search with criteria gets
  a card about what it searched for (`player`, `map`, `mod`, `around`, `within`, `rated`, `finished`; the
  results need a login, so never what was found); the home page, the replay pages (`/replays`, `/replays/search`, `/replays/folder`), the map pages (`/maps`, `/maps/featured`, `/maps/ladder`, `/maps/search`), the local replay page, the
  About and Units pages have a fixed card each (`PageLinkPreview.Paths`, mapped in `Program.cs`). A
  card without a unit shows the app icon (`icons/icon-512.png`). Nothing is fetched, so no rate
  limit; unit cards are cached for ten minutes. A new page gets a card in `FixedCards`; a new query
  parameter that changes what a unit page or the search shows belongs in its card too.

## Writing style: code and comments

The MIT Communication Lab's [Coding and Comment Style](https://mitcommlab.mit.edu/broad/commkit/coding-and-comment-style/),
applied to C# and this repository. The reader is the next person to use or change the code: they
may know the game well and the code not at all. Code is the documentation; comments fill in what
code cannot say.

**Clear code first.** Meaning comes from naming, structure and context, in that order, and from
comments only for what those three cannot express. A comment that compensates for a confusing name
or a tangled method is a sign to rename or restructure instead.

- **Names** are descriptive, concise and pronounceable, and as long as their scope is wide: `i` in a
  three-line loop, `armyIndex` across a method, `ReplayResourceTransfer` for a public type. Types,
  properties and variables are nouns; methods are verbs (`GetChatMessages`, `ReadHeader`).
  Abbreviate only what every reader of the domain expands the same way (`id`, `ACU`, `.scmap`),
  and keep the game's own names for the game's things (`SourceId`, `_save.lua`, `TerrainTypes`).
  Define an unavoidable abbreviation once, where it is declared.
- **Structure**: one statement per line, lines within about 120 columns, a method that does the
  one thing its name says, related statements grouped with a blank line between groups. Break a
  long line before an operator. Align only what survives a rename: continuation indents, never a
  column that depends on the length of a name.
- **Context** already says a lot. A catch variable named after its exception type, a parameter
  named after its type, a method's name repeated in its own comment add nothing. Name a thing for
  what it means here (`argumentDimensionMismatch`, not `argumentException`).

**Comments say why, not what.** A comment earns its place by adding what the code cannot show: a
decision and its reason, a constraint of the file format, where in the game's source the behaviour
comes from, a trap for the next change. Every comment is one or more complete sentences that stand
on their own. A comment that restates the code is deleted. A TODO names the problem, what is to be
done and who decides; items for the project owner go to `docs/TODO.md`. Comments are maintained
with the code they describe: a wrong comment is worse than none. Write them for a reader who never
saw an earlier version (see Conventions): what is true, no history.

**Doc comments** (`///`) are the documentation the compiler ships. Every public type and member has
one; the FileFormats libraries build with `GenerateDocumentationFile`, so a missing one is a
warning (CS1591) and a package without them has no IntelliSense.

- `<summary>` says what the member does for its caller, in the domain's terms, in one to three
  sentences. A method starts with a verb ("Reads the header of a replay…"); a type, property or
  field is a noun phrase ("The clients that do not control an army: observers."), without
  "Represents a", "Gets or sets" or "This class". It never restates the name or the signature.
- Numbers carry their unit and range ("in ticks, ten per second", "a fraction of the sender's
  storage, 0 to 1"); an id says which space it counts in; a value that can be null says when.
- `<param>` and `<returns>` only when they add to the summary (an input's constraints, what a
  return value means), never empty ones. `<exception>` for what a caller is expected to catch.
  `<see cref="…"/>` for every type or member named, so the compiler checks it after a rename.
- Where code mirrors the game, the comment names the source file in the FA repository
  (`lua/system/Blueprints.lua`), so it can be re-checked after a game update.
- An overload or override that adds nothing to what it inherits says so with `<inheritdoc/>`.
- A generated file (`*.g.cs`) gets its doc comments from its generator, so a regeneration keeps them.

## Looking into a file

To learn what a map, replay, mesh, blueprint or Lua file holds, ask `faf-inspect` before writing a
script: `show theta.scmap skybox`, `show 23225104.fafreplay header` (the body is read only when the
path goes into it), `show uel0101_unit.bp UnitBlueprint.Weapon[1] --json`. For checking a reader or
writer byte by byte: `layout` gives the offset and length of each part of a binary file (`layout
theta.scmap skybox`, `layout 23225104.fafreplay body[0..30]`), `hex` its bytes with each field named
(`hex theta.scmap lighting`, `hex theta.scmap 0x60552:32`), `find` where a value occurs and in which
field (`find theta.scmap --float 17.5`), `extract` one part as a file (`extract theta.scmap heightmap
-o h.png`). `diff a.scmap b.scmap` lists what differs between two files, field by field (`--layout`
by bytes): the check for a change to a writer or the editor's export. It reads with the libraries
themselves, so what it shows is what the code sees. Each library's guide names its own examples.
Paths, limits and the JSON shape are in
[`src/FAForever.Inspect/README.md`](src/FAForever.Inspect/README.md).

## Gotchas

- Player names come from `Replay.Header.Clients[input.SourceId]`; ticks are **10 per second** (they
  count the engine's beats, which go on during a pause).
- `ReplayMetadata` field names are mixed-case on purpose (they mirror the JSON): `uid`, `mapname`,
  `launched_at` (unix seconds), `num_players`, `FeaturedMod`, …
- The test workflow (`.github/workflows/test.yml`) runs on Linux: anything Windows-only
  (e.g. `tools/tailwindcss.exe`) must stay optional in the build.
- `docs/TODO.md` tracks open items that need the project owner (OAuth client
  registration, live-login verification, …). Add to it when blocked instead of guessing.

## Editing files from a shell (agents)

The working copy is Windows: most files have CRLF line endings (git stores LF), and the source is
UTF-8. Shell tools get this wrong in ways that are hard to see in a diff:

- Bash heredocs whose text holds an apostrophe break unless the delimiter is quoted (`<<'EOF'`),
  and `\n` inside Python or C# text in a heredoc is easy to get wrong.
- `sed -i` in Git Bash may write the file back with LF; Python's `open()` reads and writes cp1252
  unless given `encoding='utf-8', newline=''`.
- Prefer the editor tools (Edit, Write). For a scripted change, `faf-map dev replace <file>
  --old-file a.txt --new-file b.txt [--count n | --all]` replaces text keeping the file's line
  endings (whatever those of the old and new text), its UTF-8 and byte order mark, and refuses when
  the old text does not occur exactly as often as expected (once by default) or the file is not
  UTF-8. Write the old and new text to files in a scratch folder first.
