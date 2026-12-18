using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A prop: trees, rocks, wrecks (<c>PropBlueprint { ... }</c>, mostly in <c>env/</c>); its id is
    /// the lower case path. Fields follow <c>engine/Core/Blueprints/PropBlueprint.lua</c> in the
    /// FA repository.
    /// </summary>
    public sealed record BlueprintProp : BlueprintEntity
    {
        /// <summary>
        /// The <c>Defense</c> section: the prop's health.
        /// </summary>
        public required BlueprintPropDefense Defense { get; init; }

        /// <summary>
        /// The <c>Economy</c> section: what reclaiming the prop yields.
        /// </summary>
        public required BlueprintPropEconomy Economy { get; init; }

        /// <summary>
        /// The <c>Display</c> section: the prop's mesh.
        /// </summary>
        public required BlueprintPropDisplay Display { get; init; }

        /// <summary>
        /// The space the prop takes up on the map, when the file sets one.
        /// </summary>
        public BlueprintFootprint? Footprint { get; init; }

        /// <summary>
        /// The Lua class that implements it, e.g. <c>Tree</c>, <c>TreeGroup</c>.
        /// </summary>
        public string? ScriptClass { get; init; }

        /// <summary>
        /// The Lua file that holds <see cref="ScriptClass"/>.
        /// </summary>
        public string? ScriptModule { get; init; }

        internal static BlueprintProp Read(LuaTableReader t, string blueprintId, string source) => new BlueprintProp
        {
            Raw = t.Table,
            BlueprintId = blueprintId,
            Source = source,
            Description = t.String("Description"),
            Categories = t.Strings("Categories"),
            StrategicIconName = t.String("StrategicIconName"),
            SizeX = t.Number("SizeX"),
            SizeY = t.Number("SizeY"),
            SizeZ = t.Number("SizeZ"),
            Defense = t.SectionOrEmpty("Defense", BlueprintPropDefense.Read),
            Economy = t.SectionOrEmpty("Economy", BlueprintPropEconomy.Read),
            Display = t.SectionOrEmpty("Display", BlueprintPropDisplay.Read),
            Footprint = t.Section("Footprint", BlueprintFootprint.Read),
            ScriptClass = t.String("ScriptClass"),
            ScriptModule = t.String("ScriptModule"),
        };
    }

    /// <summary>
    /// The <c>Defense</c> section of a prop.
    /// </summary>
    public sealed record BlueprintPropDefense : BlueprintTable
    {
        /// <summary>
        /// The health the prop starts with.
        /// </summary>
        public double? Health { get; init; }

        /// <summary>
        /// The most health the prop can have.
        /// </summary>
        public double? MaxHealth { get; init; }

        internal static BlueprintPropDefense Read(LuaTableReader t) => new BlueprintPropDefense
        {
            Raw = t.Table,
            Health = t.Number("Health"),
            MaxHealth = t.Number("MaxHealth"),
        };
    }

    /// <summary>
    /// The <c>Economy</c> section of a prop.
    /// </summary>
    public sealed record BlueprintPropEconomy : BlueprintTable
    {
        /// <summary>
        /// The most mass reclaiming the prop yields; damage removes some.
        /// </summary>
        public double? ReclaimMassMax { get; init; }

        /// <summary>
        /// The most energy reclaiming the prop yields; damage removes some.
        /// </summary>
        public double? ReclaimEnergyMax { get; init; }

        /// <summary>
        /// The time it takes to reclaim the prop, as written in the file's <c>ReclaimTime</c> key.
        /// </summary>
        public double? ReclaimTime { get; init; }

        internal static BlueprintPropEconomy Read(LuaTableReader t) => new BlueprintPropEconomy
        {
            Raw = t.Table,
            ReclaimMassMax = t.Number("ReclaimMassMax"),
            ReclaimEnergyMax = t.Number("ReclaimEnergyMax"),
            ReclaimTime = t.Number("ReclaimTime"),
        };
    }

    /// <summary>
    /// The <c>Display</c> section of a prop.
    /// </summary>
    public sealed record BlueprintPropDisplay : BlueprintTable
    {
        /// <summary>
        /// The mesh written inline in the section.
        /// </summary>
        public BlueprintDisplayMesh? Mesh { get; init; }

        /// <summary>
        /// The name of the mesh blueprint to use; the game uses its default mesh when it is blank.
        /// </summary>
        public string? MeshBlueprint { get; init; }

        /// <summary>
        /// The factor the mesh is scaled by.
        /// </summary>
        public double? UniformScale { get; init; }

        internal static BlueprintPropDisplay Read(LuaTableReader t) => new BlueprintPropDisplay
        {
            Raw = t.Table,
            Mesh = t.Section("Mesh", BlueprintDisplayMesh.Read),
            MeshBlueprint = t.String("MeshBlueprint"),
            UniformScale = t.Number("UniformScale"),
        };
    }
}
