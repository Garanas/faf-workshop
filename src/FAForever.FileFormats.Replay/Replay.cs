namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// A parsed replay: what the game wrote at launch and every message it recorded afterwards.
    /// </summary>
    /// <param name="Header">The game version, map, scenario, clients and armies.</param>
    /// <param name="Body">The input of every command source.</param>
    public record Replay(ReplayHeader Header, ReplayBody Body);
}
