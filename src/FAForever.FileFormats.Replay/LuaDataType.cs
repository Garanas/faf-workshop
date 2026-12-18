namespace FAForever.FileFormats.Replay
{
    /// <summary>
    /// The tag byte of a value in the Lua byte stream the engine writes into replays
    /// (<c>lua/LuaObject.cpp</c> in faf-re).
    /// </summary>
    internal enum LuaDataType
    {
        Number = 0,
        String = 1,
        Nil = 2,
        Bool = 3,
        TableStart = 4,
        TableEnd = 5,
    };
}
