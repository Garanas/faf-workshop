using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A table of a blueprint file. The typed properties cover the commonly used fields, named
    /// after their keys in the file; <see cref="Raw"/> holds the complete table, for everything else.
    /// Scalars are null when the file does not set them (the game then uses its default); lists,
    /// sets and dictionaries are empty instead.
    /// </summary>
    public abstract record BlueprintTable
    {
        /// <summary>
        /// The table as written in the file.
        /// </summary>
        public required LuaData.Table Raw { get; init; }
    }

    /// <summary>
    /// A blueprint as defined by a <c>.bp</c> file, before any of the game's post-processing
    /// (merging mod blueprints, <c>ModBlueprints</c>, extracted mesh blueprints, ...). The files in
    /// <c>engine/Core/Blueprints/</c> of the FA repository say what the fields mean.
    /// </summary>
    public abstract record Blueprint : BlueprintTable
    {
        /// <summary>
        /// The id the game gives it (see <see cref="BlueprintParser"/>).
        /// </summary>
        public required string BlueprintId { get; init; }

        /// <summary>
        /// The game path it came from, e.g. <c>/units/uel0101/uel0101_unit.bp</c>.
        /// </summary>
        public required string Source { get; init; }
    }

    /// <summary>
    /// A blueprint of something that exists in the world: a unit, projectile or prop.
    /// </summary>
    public abstract record BlueprintEntity : Blueprint
    {
        /// <summary>
        /// The description, with its localisation tag when it has one, e.g. <c>&lt;LOC uel0201_desc&gt;Medium Tank</c>.
        /// </summary>
        public string? Description { get; init; }

        /// <summary>
        /// Upper case category names, e.g. <c>TECH1</c>, <c>LAND</c>, <c>UEF</c>.
        /// </summary>
        public IReadOnlyList<string> Categories { get; init; } = [];

        /// <summary>
        /// The name of the icon the strategic view draws for the entity, e.g. <c>icon_structure_generic</c>.
        /// </summary>
        public string? StrategicIconName { get; init; }

        /// <summary>
        /// The width of the hitbox, in ogrids.
        /// </summary>
        public double? SizeX { get; init; }

        /// <summary>
        /// The height of the hitbox, in ogrids.
        /// </summary>
        public double? SizeY { get; init; }

        /// <summary>
        /// The length of the hitbox, in ogrids.
        /// </summary>
        public double? SizeZ { get; init; }

        /// <summary>
        /// Whether <see cref="Categories"/> holds the category, ignoring case.
        /// </summary>
        public bool HasCategory(string category) => Categories.Contains(category, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A sound, written as <c>Sound { Bank = 'UEL', Cue = 'UEL0101_Move_Loop', LodCutoff = 'UnitMove_LodCutoff' }</c>.
    /// </summary>
    public sealed record BlueprintSound : BlueprintTable
    {
        /// <summary>
        /// The sound bank that holds the cue, e.g. <c>UEL</c>.
        /// </summary>
        public string? Bank { get; init; }

        /// <summary>
        /// The name of the sound within the bank.
        /// </summary>
        public string? Cue { get; init; }

        /// <summary>
        /// The name of the rule that stops the sound from playing when the camera is too far away.
        /// </summary>
        public string? LodCutoff { get; init; }

        internal static BlueprintSound Read(LuaTableReader t) => new BlueprintSound
        {
            Raw = t.Table,
            Bank = t.String("Bank"),
            Cue = t.String("Cue"),
            LodCutoff = t.String("LodCutoff"),
        };
    }

    /// <summary>
    /// The space a unit or prop takes up on the map, in map cells.
    /// </summary>
    public sealed record BlueprintFootprint : BlueprintTable
    {
        /// <summary>
        /// The width of the footprint, in map cells.
        /// </summary>
        public double? SizeX { get; init; }

        /// <summary>
        /// The length of the footprint, in map cells.
        /// </summary>
        public double? SizeZ { get; init; }

        /// <summary>
        /// The steepest slope of terrain the footprint can stand on.
        /// </summary>
        public double? MaxSlope { get; init; }

        /// <summary>
        /// The least water depth the footprint needs, in ogrids.
        /// </summary>
        public double? MinWaterDepth { get; init; }

        internal static BlueprintFootprint Read(LuaTableReader t) => new BlueprintFootprint
        {
            Raw = t.Table,
            SizeX = t.Number("SizeX"),
            SizeZ = t.Number("SizeZ"),
            MaxSlope = t.Number("MaxSlope"),
            MinWaterDepth = t.Number("MinWaterDepth"),
        };
    }

    /// <summary>
    /// The mesh of a unit, projectile or prop (its <c>Display.Mesh</c>).
    /// </summary>
    public sealed record BlueprintDisplayMesh : BlueprintTable
    {
        /// <summary>
        /// The zoom level at which the strategic icon starts to fade in; see <see cref="BlueprintMesh.IconFadeInZoom"/>.
        /// </summary>
        public double? IconFadeInZoom { get; init; }

        /// <summary>
        /// The levels of detail, from close up to far away.
        /// </summary>
        public IReadOnlyList<BlueprintMeshLod> LODs { get; init; } = [];

        internal static BlueprintDisplayMesh Read(LuaTableReader t) => new BlueprintDisplayMesh
        {
            Raw = t.Table,
            IconFadeInZoom = t.Number("IconFadeInZoom"),
            LODs = t.List("LODs", BlueprintMeshLod.Read),
        };
    }
}
