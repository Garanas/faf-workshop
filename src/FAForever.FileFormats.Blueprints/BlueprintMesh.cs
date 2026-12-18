using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A mesh (<c>MeshBlueprint { ... }</c>); its id is the lower case path without <c>.bp</c>,
    /// unless the file sets one. Fields follow <c>engine/Core/Blueprints/MeshBlueprint.lua</c> in
    /// the FA repository.
    /// </summary>
    public sealed record BlueprintMesh : Blueprint
    {
        /// <summary>
        /// The levels of detail, from close up to far away.
        /// </summary>
        public IReadOnlyList<BlueprintMeshLod> LODs { get; init; } = [];

        /// <summary>
        /// The zoom level at which the strategic icon starts to fade in; a higher value means the
        /// camera has to be further out.
        /// </summary>
        public double? IconFadeInZoom { get; init; }

        /// <summary>
        /// The factor the mesh is scaled by.
        /// </summary>
        public double? UniformScale { get; init; }

        /// <summary>
        /// The order the game renders meshes in, smallest first.
        /// </summary>
        public double? SortOrder { get; init; }

        /// <summary>
        /// Whether the mesh is rendered both above and below the water.
        /// </summary>
        public bool? StraddleWater { get; init; }

        internal static BlueprintMesh Read(LuaTableReader t, string blueprintId, string source) => new BlueprintMesh
        {
            Raw = t.Table,
            BlueprintId = blueprintId,
            Source = source,
            LODs = t.List("LODs", BlueprintMeshLod.Read),
            IconFadeInZoom = t.Number("IconFadeInZoom"),
            UniformScale = t.Number("UniformScale"),
            SortOrder = t.Number("SortOrder"),
            StraddleWater = t.Bool("StraddleWater"),
        };
    }

    /// <summary>
    /// One level of detail of a mesh. File names are relative to the blueprint's folder unless
    /// they start with a slash.
    /// </summary>
    public sealed record BlueprintMeshLod : BlueprintTable
    {
        /// <summary>
        /// The view depth, in ogrids, up to which this level of detail is drawn: the engine draws the
        /// first level whose cutoff reaches the entity's depth along the camera's direction, and fades
        /// the last level out past its cutoff. 1000 when missing (faf-re, <c>RMeshBlueprint.cpp</c>
        /// and <c>Mesh.cpp</c>; see the Mesh library's guide, "Levels of detail").
        /// </summary>
        public double? LODCutoff { get; init; }

        /// <summary>
        /// The mesh file (<c>.scm</c>) of this level.
        /// </summary>
        public string? MeshName { get; init; }

        /// <summary>
        /// The name of the shader in the game's <c>Mesh.fx</c> that draws this level.
        /// </summary>
        public string? ShaderName { get; init; }

        /// <summary>
        /// The albedo texture file.
        /// </summary>
        public string? AlbedoName { get; init; }

        /// <summary>
        /// The normal map file.
        /// </summary>
        public string? NormalsName { get; init; }

        /// <summary>
        /// The specular map file.
        /// </summary>
        public string? SpecularName { get; init; }

        /// <summary>
        /// The lookup texture file.
        /// </summary>
        public string? LookupName { get; init; }

        /// <summary>
        /// The secondary texture file.
        /// </summary>
        public string? SecondaryName { get; init; }

        /// <summary>
        /// Whether the shader scrolls the texture, as for treads.
        /// </summary>
        public bool? Scrolling { get; init; }

        internal static BlueprintMeshLod Read(LuaTableReader t) => new BlueprintMeshLod
        {
            Raw = t.Table,
            LODCutoff = t.Number("LODCutoff"),
            MeshName = t.String("MeshName"),
            ShaderName = t.String("ShaderName"),
            AlbedoName = t.String("AlbedoName"),
            NormalsName = t.String("NormalsName"),
            SpecularName = t.String("SpecularName"),
            LookupName = t.String("LookupName"),
            SecondaryName = t.String("SecondaryName"),
            Scrolling = t.Bool("Scrolling"),
        };
    }
}
