using System.Globalization;

namespace FAForever.FileFormats.Lua
{
    /// <summary>
    /// Typed access to the fields of a table, for building records from a data file such as a
    /// blueprint or a map's save file. Every accessor returns null (scalars, optional sections) or
    /// an empty collection when the key is missing or holds a value of another type.
    /// </summary>
    /// <param name="table">The table to read.</param>
    public readonly struct LuaTableReader(LuaData.Table table)
    {
        /// <summary>
        /// The table being read.
        /// </summary>
        public LuaData.Table Table => table;

        private LuaData? Get(string key) => table.Value.TryGetValue(key, out LuaData? value) ? value : null;

        /// <summary>
        /// Reads the number at <paramref name="key"/>; null when it is missing or not a number.
        /// </summary>
        public double? Number(string key) => Get(key) is LuaData.Number number ? number.Value : null;

        /// <summary>
        /// Reads the number at <paramref name="key"/> as a whole number (the fraction is dropped, as a C# cast does);
        /// null when it is missing or not a number.
        /// </summary>
        public int? Integer(string key) => Get(key) is LuaData.Number number ? (int)number.Value : null;

        /// <summary>
        /// Reads the string at <paramref name="key"/>; null when it is missing or not a string.
        /// </summary>
        public string? String(string key) => Get(key) is LuaData.String text ? text.Value : null;

        /// <summary>
        /// Reads the boolean at <paramref name="key"/>; null when it is missing or not a boolean.
        /// </summary>
        public bool? Bool(string key) => Get(key) is LuaData.Bool boolean ? boolean.Value : null;

        /// <summary>
        /// Reads a nested table as a record; null when the table is missing.
        /// </summary>
        public T? Section<T>(string key, Func<LuaTableReader, T> read) where T : class =>
            Get(key) is LuaData.Table section ? read(new LuaTableReader(section)) : null;

        /// <summary>
        /// Reads a nested table as a record; a missing table reads as an empty one.
        /// </summary>
        public T SectionOrEmpty<T>(string key, Func<LuaTableReader, T> read) =>
            read(new LuaTableReader(Get(key) as LuaData.Table ?? new LuaData.Table(new Dictionary<string, LuaData>())));

        /// <summary>
        /// The positional entries 1, 2, 3, ... of a nested table, in the order of Lua's <c>ipairs</c>.
        /// </summary>
        private IEnumerable<LuaData> Positional(string key)
        {
            if (Get(key) is not LuaData.Table list)
            {
                yield break;
            }
            for (int index = 1; list.Value.TryGetValue(index.ToString(CultureInfo.InvariantCulture), out LuaData? item); index++)
            {
                yield return item;
            }
        }

        /// <summary>
        /// Reads the positional entries of a nested table that are tables, each as a record. Reading
        /// stops at the first gap in 1, 2, 3, ...; entries of another type are skipped.
        /// </summary>
        public IReadOnlyList<T> List<T>(string key, Func<LuaTableReader, T> read) =>
            Positional(key).OfType<LuaData.Table>().Select(item => read(new LuaTableReader(item))).ToList();

        /// <summary>
        /// Reads the positional entries of a nested table that are strings. Reading stops at the first gap
        /// in 1, 2, 3, ...; entries of another type are skipped.
        /// </summary>
        public IReadOnlyList<string> Strings(string key) =>
            Positional(key).OfType<LuaData.String>().Select(item => item.Value).ToList();

        /// <summary>
        /// Reads the positional entries of a nested table that are numbers. Reading stops at the first gap
        /// in 1, 2, 3, ...; entries of another type are skipped.
        /// </summary>
        public IReadOnlyList<double> Numbers(string key) =>
            Positional(key).OfType<LuaData.Number>().Select(item => item.Value).ToList();

        /// <summary>
        /// Reads the keys of a nested table whose value is true, e.g. <c>CommandCaps = { RULEUCC_Move = true, ... }</c>.
        /// </summary>
        public IReadOnlySet<string> Flags(string key) =>
            Get(key) is LuaData.Table flags
                ? flags.Value.Where(entry => entry.Value is LuaData.Bool { Value: true }).Select(entry => entry.Key).ToHashSet()
                : new HashSet<string>();

        /// <summary>
        /// Reads the entries of a nested table whose value is a table, each as a record; <paramref name="include"/> filters by key.
        /// </summary>
        public IReadOnlyDictionary<string, T> Dictionary<T>(string key, Func<LuaTableReader, T> read, Func<string, bool>? include = null) =>
            Get(key) is LuaData.Table entries
                ? entries.Value
                    .Where(entry => entry.Value is LuaData.Table && (include is null || include(entry.Key)))
                    .ToDictionary(entry => entry.Key, entry => read(new LuaTableReader((LuaData.Table)entry.Value)))
                : new Dictionary<string, T>();

        /// <summary>
        /// Reads the string entries of a nested table, e.g. <c>FireTargetLayerCapsTable = { Land = 'Land|Water' }</c>.
        /// </summary>
        public IReadOnlyDictionary<string, string> StringDictionary(string key) =>
            Get(key) is LuaData.Table entries
                ? entries.Value.Where(entry => entry.Value is LuaData.String).ToDictionary(entry => entry.Key, entry => ((LuaData.String)entry.Value).Value)
                : new Dictionary<string, string>();
    }
}
