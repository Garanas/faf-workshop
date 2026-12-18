
namespace FAForever.FileFormats.Lua
{
    /// <summary>
    /// A Lua value: nil, a boolean, a number, a string or a table. Functions are not data.
    /// </summary>
    public interface LuaData
    {
        /// <summary>
        /// The Lua nil value.
        /// </summary>
        public record Nil() : LuaData;

        /// <summary>
        /// A Lua boolean.
        /// </summary>
        /// <param name="Value">True or false.</param>
        public record Bool(bool Value) : LuaData;

        /// <summary>
        /// A Lua number.
        /// </summary>
        /// <param name="Value">The number. Lua has one number type, so integers are doubles too.</param>
        public record Number(double Value) : LuaData;

        /// <summary>
        /// A Lua string.
        /// </summary>
        /// <param name="Value">The characters of the string.</param>
        public record String(string Value) : LuaData;

        /// <summary>
        /// A Lua table.
        /// </summary>
        /// <param name="Value">
        /// The entries by key. A key is always a string: a positional entry is "1", "2", ... and a
        /// boolean key is "true" or "false". An entry whose value is nil is absent.
        /// </param>
        public record Table(Dictionary<string, LuaData> Value) : LuaData
        {
            /// <summary>
            /// Reads the entry <paramref name="key"/> when it holds a string.
            /// </summary>
            /// <param name="key">The key of the entry.</param>
            /// <param name="value">The string, or null when the method returns false.</param>
            /// <returns>False when the key is missing or its value is not a string.</returns>
            public bool TryGetStringValue(string key, out string? value)
            {
                if (Value.TryGetValue(key, out LuaData? luaData) && luaData is LuaData.String stringValue)
                {
                    value = stringValue.Value;
                    return true;
                }
                value = null;
                return false;
            }

            /// <summary>
            /// Reads the entry <paramref name="key"/> when it holds a number.
            /// </summary>
            /// <param name="key">The key of the entry.</param>
            /// <param name="value">The number, or null when the method returns false.</param>
            /// <returns>False when the key is missing or its value is not a number.</returns>
            public bool TryGetNumberValue(string key, out double? value)
            {
                if (Value.TryGetValue(key, out LuaData? luaData) && luaData is LuaData.Number numberValue)
                {
                    value = numberValue.Value;
                    return true;
                }
                value = null;
                return false;
            }

            /// <summary>
            /// Reads the entry <paramref name="key"/> when it holds a boolean.
            /// </summary>
            /// <param name="key">The key of the entry.</param>
            /// <param name="value">The boolean, or null when the method returns false.</param>
            /// <returns>False when the key is missing or its value is not a boolean.</returns>
            public bool TryGetBooleanValue(string key, out bool? value)
            {
                if (Value.TryGetValue(key, out LuaData? luaData) && luaData is LuaData.Bool boolValue)
                {
                    value = boolValue.Value;
                    return true;
                }
                value = null;
                return false;
            }

            /// <summary>
            /// Reads the entry <paramref name="key"/> when it holds a table.
            /// </summary>
            /// <param name="key">The key of the entry.</param>
            /// <param name="value">The table, or null when the method returns false.</param>
            /// <returns>False when the key is missing or its value is not a table.</returns>
            public bool TryGetTableValue(string key, out LuaData.Table? value)
            {
                if (Value.TryGetValue(key, out LuaData? luaData) && luaData is LuaData.Table tableValue)
                {
                    value = tableValue;
                    return true;
                }
                value = null;
                return false;
            }
        }
    }
}
