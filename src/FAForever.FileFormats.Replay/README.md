# FAForever.FileFormats.Replay

Reads Supreme Commander: Forged Alliance replays: the raw `.scfareplay` the game records and FAF's
compressed `.fafreplay` (a JSON metadata line, then a zstd or zlib body). It gives you the header (game
version, map, scenario, mods, lobby options and the players), every input of every player, and an
analysis on top of those inputs: chat, orders, build orders, resource transfers, pings, drawings,
entities and the end-of-game statistics. The library is pure managed code, so it runs in Blazor
WebAssembly as well.

```sh
dotnet add package FAForever.FileFormats.Replay
```

## Example

```csharp
using FAForever.FileFormats.Replay;

Replay replay = ReplayLoader.LoadReplayFromDisk("game.fafreplay");   // or .scfareplay

Console.WriteLine($"{replay.Header.Scenario.Map.DisplayName}, {ReplayAnalysis.GetDuration(replay):mm\\:ss}");

foreach (ReplayChatMessage message in ReplaySemantics.GetChatMessages(replay))
{
    Console.WriteLine($"{message.Timestamp:mm\\:ss} {message.Sender}: {message.Message}");
}

foreach ((int sourceId, int actions) in ReplayAnalysis.CountPlayerActions(replay))
{
    Console.WriteLine($"{replay.Header.Clients[sourceId].PlayerName}: {actions} actions");
}
```

`ReplayLoader.LoadFAFReplayFromMemory` and `LoadSCFAReplayFromStream` take a stream instead of a path.
A caller that must give the thread back while loading, such as a browser, loads in stages: start with
`new ReplayLoadingStage.NotStarted(stream)` (or `new ReplayLoadingStage.Decompressed(stream, null)` for a
raw `.scfareplay`) and call `ReplayLoader.ProcessReplayStage` on each stage it returns until it is
`ReplayLoadingStage.Complete` or `ReplayLoadingStage.Failed`.

## What to know

- Ticks are ten per second. A tick is the engine's beat, which goes on while the game is paused, so
  after a pause the timestamps run a few seconds ahead of game time.
- Player names are not in the inputs: look them up in `Replay.Header.Clients` with the input's
  `SourceId`. Observers have a client but no army.
- A message that cannot be read becomes a `ReplayInput.Error` and loading goes on.
- A replay does not say who won; that comes from the FAF API.

## What it does not do

It does not simulate the game. Everything comes from what the players sent: unit positions, health and
the economy over time are not in a replay. The end-of-game statistics are the report the clients sent to
the server, present only in games that ended normally.

## More

The repository: <https://github.com/Garanas/faf-workshop>. The replay model's details (entity ids,
lobby data, what the engine records) are in the
[library's guide](https://github.com/Garanas/faf-workshop/blob/main/src/FAForever.FileFormats.Replay/AGENTS.md).

MIT licence.
