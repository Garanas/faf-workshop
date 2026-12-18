namespace FAForever.MapEditor.App.Rendering.Snapshots;

/// <summary>
/// What a render draws besides the terrain, which is always drawn.
/// </summary>
[Flags]
public enum RenderLayers
{
    /// <summary>
    /// The terrain alone.
    /// </summary>
    None = 0,

    /// <summary>
    /// The water's surface.
    /// </summary>
    Water = 1,

    /// <summary>
    /// The map's decals other than the map-wide ones.
    /// </summary>
    Decals = 2,

    /// <summary>
    /// The map-wide albedo, normal and shadow decals.
    /// </summary>
    MapWideDecals = 4,

    /// <summary>
    /// The props.
    /// </summary>
    Props = 8,

    /// <summary>
    /// The units, wrecks included.
    /// </summary>
    UnitsAndWrecks = 16,

    /// <summary>
    /// The map's sky cube map behind the map (with <see cref="RenderBackground.MapSky"/>).
    /// </summary>
    Sky = 32,

    /// <summary>
    /// Everything.
    /// </summary>
    All = Water | Decals | MapWideDecals | Props | UnitsAndWrecks | Sky,
}

/// <summary>
/// What lies behind the map in a render.
/// </summary>
public enum RenderBackground
{
    /// <summary>
    /// The map's sky where <see cref="RenderLayers.Sky"/> is drawn, else the 3D view's flat backdrop.
    /// </summary>
    MapSky,

    /// <summary>
    /// Nothing: alpha 0 wherever the map's geometry does not cover the picture.
    /// </summary>
    Transparent,
}

/// <summary>
/// A picture of the map as the 3D view draws it, from any camera, up to <see cref="MaxLongSide"/> pixels
/// on the long side, without the editor's own drawing (brush, hover, selection, markers, path nodes,
/// sketch, overlays, tool shapes, grids).
/// </summary>
/// <param name="X">The place of the ground the camera looks at, in ogrids.</param>
/// <param name="Z">The place of the ground the camera looks at, in ogrids.</param>
/// <param name="Distance">From the pivot to the eye, in ogrids.</param>
/// <param name="Yaw">The turn around the pivot, in degrees; 0 looks north (smaller z).</param>
/// <param name="Pitch">The tilt in degrees, 10 to 90 (straight down).</param>
/// <param name="FieldOfView">The vertical field of view in degrees; 60 is the 3D view's.</param>
/// <param name="Aspect">The picture's width divided by its height.</param>
/// <param name="LongSide">The picture's long side in pixels, 1 to <see cref="MaxLongSide"/>.</param>
/// <param name="Include">What is drawn besides the terrain.</param>
/// <param name="Background">What lies behind the map.</param>
/// <param name="TileSize">The side of a tile in pixels of the picture; the card's limits make it smaller.</param>
/// <param name="Supersample">How many times larger than its pixels a tile is drawn before it is averaged down, 1 or 2.</param>
public sealed record RenderRequest(
    float X,
    float Z,
    float Distance,
    float Yaw,
    float Pitch,
    float FieldOfView,
    float Aspect,
    int LongSide,
    RenderLayers Include = RenderLayers.All,
    RenderBackground Background = RenderBackground.MapSky,
    int TileSize = RenderRequest.DefaultTileSize,
    int Supersample = 2)
{
    /// <summary>
    /// The largest long side a render may have, in pixels.
    /// </summary>
    public const int MaxLongSide = 16384;

    /// <summary>
    /// The side of a tile in pixels when the request names none.
    /// </summary>
    public const int DefaultTileSize = 2048;

    /// <summary>
    /// The picture's width in pixels.
    /// </summary>
    public int Width => Aspect >= 1 ? LongSide : Math.Max(1, (int)Math.Round(LongSide * Aspect));

    /// <summary>
    /// The picture's height in pixels.
    /// </summary>
    public int Height => Aspect >= 1 ? Math.Max(1, (int)Math.Round(LongSide / Aspect)) : LongSide;

    /// <summary>
    /// The first thing wrong with the request, or null.
    /// </summary>
    public string? Problem() =>
        LongSide is < 1 or > MaxLongSide ? $"The long side must be 1 to {MaxLongSide} pixels, not {LongSide}"
        : !(Aspect > 0.05f && Aspect < 20) ? $"The aspect must lie between 0.05 and 20, not {Aspect}"
        : !(FieldOfView > 1 && FieldOfView < 170) ? $"The field of view must lie between 1 and 170 degrees, not {FieldOfView}"
        : !(Distance > 0) ? "The distance must be above 0"
        : TileSize < 64 ? "The tile size must be at least 64 pixels"
        : Supersample is not (1 or 2) ? "The supersampling must be 1 or 2"
        : null;
}
