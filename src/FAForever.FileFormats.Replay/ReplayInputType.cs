namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The type byte of a message in the replay's input stream: the value maps directly to the byte the
    /// replay stores, the numbering of the engine's <c>ECmdStreamOp</c> (faf-re,
    /// <c>moho/net/ECmdStreamOp.h</c>). The engine's names differ in places: Resume (5),
    /// SetCommandTarget (16), SetCommandType (17), LuaSimCallback (22).
    /// </summary>
    public enum ReplayInputType
    {
        /// <summary>Advance the simulation: the beat counter (<see cref="ReplayInput.Tick"/>) goes up by the message's count.</summary>
        Advance = 0,

        /// <summary>Names the command source that sent the messages which follow it, until the next one.</summary>
        SetCommandSource = 1,

        /// <summary>A command source left the game (<see cref="ReplayInput.CommandSourceTerminated"/>).</summary>
        CommandSourceTerminated = 2,

        /// <summary>A client's checksum of the simulation at a beat, which the loader compares across clients to tell whether the replay stayed in sync.</summary>
        VerifyChecksum = 3,

        /// <summary>A source asked to pause the game (<see cref="ReplayInput.RequestPause"/>).</summary>
        RequestPause = 4,

        /// <summary>A source asked to resume the game (<see cref="ReplayInput.RequestResume"/>).</summary>
        RequestResume = 5,

        /// <summary>A single simulation step while the game is paused (<see cref="ReplayInput.SingleStep"/>).</summary>
        SingleStep = 6,

        /// <summary>A cheat: create a unit (<see cref="ReplayInput.CreateUnit"/>).</summary>
        CreateUnit = 7,

        /// <summary>A cheat: create a prop (<see cref="ReplayInput.CreateProp"/>).</summary>
        CreateProp = 8,

        /// <summary>Destroy an entity (<see cref="ReplayInput.DestroyEntity"/>).</summary>
        DestroyEntity = 9,

        /// <summary>A cheat: move an entity to a position and orientation (<see cref="ReplayInput.WarpEntity"/>).</summary>
        WarpEntity = 10,

        /// <summary>A key and value for one unit, such as its fire state (<see cref="ReplayInput.ProcessInfoPair"/>).</summary>
        ProcessInfoPair = 11,

        /// <summary>An order to the selected units (<see cref="ReplayInput.IssueCommand"/>).</summary>
        IssueCommand = 12,

        /// <summary>An order to the selected factories (<see cref="ReplayInput.IssueFactoryCommand"/>).</summary>
        IssueFactoryCommand = 13,

        /// <summary>Raise the count of a queued order (<see cref="ReplayInput.IncreaseCommandCount"/>).</summary>
        IncreaseCommandCount = 14,

        /// <summary>Lower the count of a queued order (<see cref="ReplayInput.DecreaseCommandCount"/>).</summary>
        DecreaseCommandCount = 15,

        /// <summary>Change the target of an order (<see cref="ReplayInput.UpdateCommandTarget"/>).</summary>
        UpdateCommandTarget = 16,

        /// <summary>Change the type of an order (<see cref="ReplayInput.UpdateCommandType"/>).</summary>
        UpdateCommandType = 17,

        /// <summary>Replace the map cells of an order (<see cref="ReplayInput.SetCommandCells"/>).</summary>
        SetCommandCells = 18,

        /// <summary>Remove an order from a unit's queue (<see cref="ReplayInput.RemoveCommandFromQueue"/>).</summary>
        RemoveFromCommandQueue = 19,

        /// <summary>A debug console command (<see cref="ReplayInput.DebugCommand"/>).</summary>
        DebugCommand = 20,

        /// <summary>Run a Lua function in the simulation (<see cref="ReplayInput.ExecuteLuaInSim"/>).</summary>
        ExecuteLuaInSim = 21,

        /// <summary>A sim callback of the user interface: chat, pings, resource transfers and more (<see cref="ReplayInput.SimCallback"/>).</summary>
        Simcallback = 22,

        /// <summary>The game ended (<see cref="ReplayInput.EndGame"/>).</summary>
        EndGame = 23,
    }
}
