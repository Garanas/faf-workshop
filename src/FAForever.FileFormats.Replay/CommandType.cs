namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The kind of an order (<see cref="CommandData.Type"/>). The values are the byte the replay stores,
    /// the same numbering as the engine's <c>EUnitCommandType</c> (below 40); the names are the engine's
    /// order names. A byte outside this range is an undefined value of the enum.
    /// </summary>
    public enum CommandType
    {
        /// <summary>No order: the value 0.</summary>
        None = 0,

        /// <summary>Stop: clear the orders of the selected units.</summary>
        IssueStop = 1,

        /// <summary>Move to a position.</summary>
        IssueMove = 2,

        /// <summary>Dive or surface: the order for submarines.</summary>
        IssueDive = 3,

        /// <summary>Move in a formation.</summary>
        IssueFormMove = 4,

        /// <summary>Queue a tactical missile in a silo.</summary>
        IssueSiloBuildTactical = 5,

        /// <summary>Queue a nuclear missile in a silo.</summary>
        IssueSiloBuildNuke = 6,

        /// <summary>Queue a unit in a factory.</summary>
        IssueBuildFactory = 7,

        /// <summary>Build a structure or unit with a mobile builder, such as an engineer.</summary>
        IssueBuildMobile = 8,

        /// <summary>Assist the construction another builder is doing.</summary>
        BuildAssist = 9,

        /// <summary>Attack a target or ground position.</summary>
        IssueAttack = 10,

        /// <summary>Attack in a formation.</summary>
        IssueFormAttack = 11,

        /// <summary>Launch a nuclear missile at a position.</summary>
        IssueNuke = 12,

        /// <summary>Launch a tactical missile at a position.</summary>
        IssueTactical = 13,

        /// <summary>Teleport to a position.</summary>
        IssueTeleport = 14,

        /// <summary>Guard a unit: follow and assist it.</summary>
        IssueGuard = 15,

        /// <summary>Patrol between positions.</summary>
        IssuePatrol = 16,

        /// <summary>Ferry: a transport flies a route between positions.</summary>
        IssueFerry = 17,

        /// <summary>Patrol in a formation.</summary>
        IssueFormPatrol = 18,

        /// <summary>Reclaim a prop or wreckage, or a unit.</summary>
        IssueReclaim = 19,

        /// <summary>Repair a unit or structure.</summary>
        IssueRepair = 20,

        /// <summary>Capture an enemy unit.</summary>
        IssueCapture = 21,

        /// <summary>Load units into a transport.</summary>
        IssueTransportLoad = 22,

        /// <summary>Make units board a transport: the transport's side of loading (the engine's <c>TransportReverseLoadUnits</c>).</summary>
        TRANSPORT_REVERSE_LOAD_UNITS = 23,

        /// <summary>Unload all units of a transport at a position.</summary>
        IssueTransportUnload = 24,

        /// <summary>Unload only the given units of a transport.</summary>
        IssueTransportUnloadSpecific = 25,

        /// <summary>Detach units from the transport that carries them.</summary>
        DETACH_FROM_TRANSPORT = 26,

        /// <summary>Upgrade a structure or unit to the next tier, such as a mass extractor.</summary>
        IssueUpgrade = 27,

        /// <summary>
        /// Run a script task on the unit. Commander upgrades are this order, with the task in
        /// <see cref="CommandData.LuaParameters"/> (see <see cref="ReplayCommand.Enhancement"/>).
        /// </summary>
        IssueScript = 28,

        /// <summary>Assist a commander (the engine's <c>AssistCommander</c>).</summary>
        ASSIST_COMMANDER = 29,

        /// <summary>Self-destruct, with the countdown the game shows.</summary>
        IssueKillSelf = 30,

        /// <summary>Destroy the unit at once.</summary>
        IssueDestroySelf = 31,

        /// <summary>Sacrifice the unit into another unit or structure (the engine's <c>Sacrifice</c> order).</summary>
        IssueSacrifice = 32,

        /// <summary>Pause or unpause the unit's work, such as a factory's production.</summary>
        IssuePause = 33,

        /// <summary>Fire the commander's overcharge at a target.</summary>
        IssueOvercharge = 34,

        /// <summary>Attack-move: move to a position and engage what is met on the way.</summary>
        IssueAggressiveMove = 35,

        /// <summary>Attack-move in a formation.</summary>
        IssueFormAggressiveMove = 36,

        /// <summary>Assist while moving (the engine's <c>AssistMove</c>).</summary>
        ASSIST_MOVE = 37,

        /// <summary>A special action of the unit (the engine's <c>SpecialAction</c>).</summary>
        SPECIAL_ACTION = 38,

        /// <summary>Dock: return to a carrier or an air staging platform.</summary>
        DOCK = 39,
    }
}
