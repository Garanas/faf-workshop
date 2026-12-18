namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The input stream of a replay: what every command source did, in the order it was recorded.
    /// </summary>
    /// <param name="UserInput">The messages with their beat (<see cref="ReplayInput.Tick"/>) and source,
    /// in recording order. The Advance, SetCommandSource and VerifyChecksum messages are not in the
    /// list: they set the tick and the source of the others and the value of <paramref name="InSync"/>.</param>
    /// <param name="InSync">Whether every client's checksum of the simulation agreed with the others'
    /// for the whole game. False once two clients disagree: the game desynchronised.</param>
    public record ReplayBody(List<ReplayInput> UserInput, bool InSync);
}
