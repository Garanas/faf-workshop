namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The byte that tells what target of an order follows it in the binary: nothing, an entity id or a position.
    /// </summary>
    internal enum CommandTargetType
    {
        None = 0,
        Entity = 1,
        Position = 2,
    };
}
