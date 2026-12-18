namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The scenario the game was launched with: a copy of the map's <c>_scenario.lua</c> plus the lobby's game options.
    /// </summary>
    /// <param name="Options">The game options of the lobby.</param>
    /// <param name="Map">What the scenario says about the map.</param>
    /// <param name="Type">The scenario's <c>type</c> key, when it has one.</param>
    public record ReplayScenario (ReplayScenarioOptions Options, ReplayScenarioMap Map, string? Type);
}
