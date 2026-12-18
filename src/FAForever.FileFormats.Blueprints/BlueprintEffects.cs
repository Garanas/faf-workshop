using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A visual effect: particle emitter, trail or beam (in <c>effects/</c>). Its id is always the
    /// lower case path, even when the file sets a <c>BlueprintId</c>. The fidelity flags follow
    /// <c>engine/Core/Blueprints/EffectBlueprint.lua</c> in the FA repository; the other fields
    /// are the keys of the game's emitter, trail and beam files, which the annotations do not describe.
    /// </summary>
    public abstract record BlueprintEffect : Blueprint
    {
        /// <summary>
        /// Seconds the effect lives; -1 for as long as it is attached.
        /// </summary>
        public double? Lifetime { get; init; }

        /// <summary>
        /// The camera distance beyond which it is not drawn.
        /// </summary>
        public double? LODCutoff { get; init; }

        /// <summary>
        /// Whether it is allowed at the low fidelity graphics setting.
        /// </summary>
        public bool? LowFidelity { get; init; }

        /// <summary>
        /// Whether it is allowed at the medium fidelity graphics setting.
        /// </summary>
        public bool? MedFidelity { get; init; }

        /// <summary>
        /// Whether it is allowed at the high fidelity graphics setting.
        /// </summary>
        public bool? HighFidelity { get; init; }
    }

    /// <summary>
    /// A particle emitter (<c>EmitterBlueprint { ... }</c>). Most behaviour is described by curves
    /// over the emitter's lifetime.
    /// </summary>
    public sealed record BlueprintEmitter : BlueprintEffect
    {
        /// <summary>
        /// The particle texture (the <c>Texture</c> key; the annotations call it <c>TextureName</c>).
        /// </summary>
        public string? Texture { get; init; }

        /// <summary>
        /// The texture the particle colour ramps through over its life.
        /// </summary>
        public string? RampTexture { get; init; }

        /// <summary>
        /// The length of the emitter's cycle (the <c>Repeattime</c> key).
        /// </summary>
        public double? Repeattime { get; init; }

        /// <summary>
        /// The blend mode of the particles, as the game's number.
        /// </summary>
        public double? Blendmode { get; init; }

        /// <summary>
        /// The order the particles are drawn in.
        /// </summary>
        public double? SortOrder { get; init; }

        /// <summary>
        /// The number of frames in the texture's animation.
        /// </summary>
        public double? TextureFramecount { get; init; }

        /// <summary>
        /// The number of strips (rows) of animation frames in the texture.
        /// </summary>
        public double? TextureStripcount { get; init; }

        /// <summary>
        /// Whether the velocity curves are relative to the emitter's own orientation.
        /// </summary>
        public bool? LocalVelocity { get; init; }

        /// <summary>
        /// Whether the acceleration curves are relative to the emitter's own orientation.
        /// </summary>
        public bool? LocalAcceleration { get; init; }

        /// <summary>
        /// Whether gravity acts on the particles.
        /// </summary>
        public bool? Gravity { get; init; }

        /// <summary>
        /// Whether the particles are rotated to face their direction of travel.
        /// </summary>
        public bool? AlignRotation { get; init; }

        /// <summary>
        /// Whether the particles are aligned to the bone the emitter is attached to.
        /// </summary>
        public bool? AlignToBone { get; init; }

        /// <summary>
        /// Whether the particles lie flat instead of facing the camera.
        /// </summary>
        public bool? Flat { get; init; }

        /// <summary>
        /// Whether the emitter only emits while it is on screen.
        /// </summary>
        public bool? EmitIfVisible { get; init; }

        /// <summary>
        /// Whether the emitter makes up for the particles it missed while it was not emitting.
        /// </summary>
        public bool? CatchupEmit { get; init; }

        /// <summary>
        /// Whether the emitter is only created while it is on screen.
        /// </summary>
        public bool? CreateIfVisible { get; init; }

        /// <summary>
        /// Whether the particles are placed on the water surface.
        /// </summary>
        public bool? SnapToWaterline { get; init; }

        /// <summary>
        /// Whether the emitter only emits over water.
        /// </summary>
        public bool? OnlyEmitOnWater { get; init; }

        /// <summary>
        /// Whether <see cref="ResistanceCurve"/> slows the particles down.
        /// </summary>
        public bool? ParticleResistance { get; init; }

        /// <summary>
        /// Whether particles are spread along the path the emitter moved between frames.
        /// </summary>
        public bool? InterpolateEmission { get; init; }

        /// <summary>
        /// How many particles are emitted over the cycle.
        /// </summary>
        public BlueprintCurve? EmitRateCurve { get; init; }

        /// <summary>
        /// How long a particle lives, over the cycle.
        /// </summary>
        public BlueprintCurve? LifetimeCurve { get; init; }

        /// <summary>
        /// The size of a particle over the cycle.
        /// </summary>
        public BlueprintCurve? SizeCurve { get; init; }

        /// <summary>
        /// The size a particle starts with, over the cycle.
        /// </summary>
        public BlueprintCurve? StartSizeCurve { get; init; }

        /// <summary>
        /// The size a particle ends with, over the cycle.
        /// </summary>
        public BlueprintCurve? EndSizeCurve { get; init; }

        /// <summary>
        /// The speed of a particle over the cycle.
        /// </summary>
        public BlueprintCurve? VelocityCurve { get; init; }

        /// <summary>
        /// The resistance that slows a particle, over the cycle.
        /// </summary>
        public BlueprintCurve? ResistanceCurve { get; init; }

        /// <summary>
        /// The x component of the emission direction, over the cycle.
        /// </summary>
        public BlueprintCurve? XDirectionCurve { get; init; }

        /// <summary>
        /// The y component of the emission direction, over the cycle.
        /// </summary>
        public BlueprintCurve? YDirectionCurve { get; init; }

        /// <summary>
        /// The z component of the emission direction, over the cycle.
        /// </summary>
        public BlueprintCurve? ZDirectionCurve { get; init; }

        /// <summary>
        /// The x acceleration of a particle, over the cycle.
        /// </summary>
        public BlueprintCurve? XAccelCurve { get; init; }

        /// <summary>
        /// The y acceleration of a particle, over the cycle.
        /// </summary>
        public BlueprintCurve? YAccelCurve { get; init; }

        /// <summary>
        /// The z acceleration of a particle, over the cycle.
        /// </summary>
        public BlueprintCurve? ZAccelCurve { get; init; }

        /// <summary>
        /// The x position a particle starts at, over the cycle.
        /// </summary>
        public BlueprintCurve? XPosCurve { get; init; }

        /// <summary>
        /// The y position a particle starts at, over the cycle.
        /// </summary>
        public BlueprintCurve? YPosCurve { get; init; }

        /// <summary>
        /// The z position a particle starts at, over the cycle.
        /// </summary>
        public BlueprintCurve? ZPosCurve { get; init; }

        /// <summary>
        /// The rotation a particle starts with, over the cycle.
        /// </summary>
        public BlueprintCurve? InitialRotationCurve { get; init; }

        /// <summary>
        /// How fast a particle rotates, over the cycle.
        /// </summary>
        public BlueprintCurve? RotationRateCurve { get; init; }

        /// <summary>
        /// How fast the texture animation plays, over the cycle.
        /// </summary>
        public BlueprintCurve? FrameRateCurve { get; init; }

        /// <summary>
        /// Which texture frame a particle uses, over the cycle.
        /// </summary>
        public BlueprintCurve? TextureSelectionCurve { get; init; }

        /// <summary>
        /// Which row of <see cref="RampTexture"/> a particle uses, over the cycle.
        /// </summary>
        public BlueprintCurve? RampSelectionCurve { get; init; }

        internal static BlueprintEmitter Read(LuaTableReader t, string blueprintId, string source) => new BlueprintEmitter
        {
            Raw = t.Table,
            BlueprintId = blueprintId,
            Source = source,
            Lifetime = t.Number("Lifetime"),
            LODCutoff = t.Number("LODCutoff"),
            LowFidelity = t.Bool("LowFidelity"),
            MedFidelity = t.Bool("MedFidelity"),
            HighFidelity = t.Bool("HighFidelity"),
            Texture = t.String("Texture"),
            RampTexture = t.String("RampTexture"),
            Repeattime = t.Number("Repeattime"),
            Blendmode = t.Number("Blendmode"),
            SortOrder = t.Number("SortOrder"),
            TextureFramecount = t.Number("TextureFramecount"),
            TextureStripcount = t.Number("TextureStripcount"),
            LocalVelocity = t.Bool("LocalVelocity"),
            LocalAcceleration = t.Bool("LocalAcceleration"),
            Gravity = t.Bool("Gravity"),
            AlignRotation = t.Bool("AlignRotation"),
            AlignToBone = t.Bool("AlignToBone"),
            Flat = t.Bool("Flat"),
            EmitIfVisible = t.Bool("EmitIfVisible"),
            CatchupEmit = t.Bool("CatchupEmit"),
            CreateIfVisible = t.Bool("CreateIfVisible"),
            SnapToWaterline = t.Bool("SnapToWaterline"),
            OnlyEmitOnWater = t.Bool("OnlyEmitOnWater"),
            ParticleResistance = t.Bool("ParticleResistance"),
            InterpolateEmission = t.Bool("InterpolateEmission"),
            EmitRateCurve = t.Section("EmitRateCurve", BlueprintCurve.Read),
            LifetimeCurve = t.Section("LifetimeCurve", BlueprintCurve.Read),
            SizeCurve = t.Section("SizeCurve", BlueprintCurve.Read),
            StartSizeCurve = t.Section("StartSizeCurve", BlueprintCurve.Read),
            EndSizeCurve = t.Section("EndSizeCurve", BlueprintCurve.Read),
            VelocityCurve = t.Section("VelocityCurve", BlueprintCurve.Read),
            ResistanceCurve = t.Section("ResistanceCurve", BlueprintCurve.Read),
            XDirectionCurve = t.Section("XDirectionCurve", BlueprintCurve.Read),
            YDirectionCurve = t.Section("YDirectionCurve", BlueprintCurve.Read),
            ZDirectionCurve = t.Section("ZDirectionCurve", BlueprintCurve.Read),
            XAccelCurve = t.Section("XAccelCurve", BlueprintCurve.Read),
            YAccelCurve = t.Section("YAccelCurve", BlueprintCurve.Read),
            ZAccelCurve = t.Section("ZAccelCurve", BlueprintCurve.Read),
            XPosCurve = t.Section("XPosCurve", BlueprintCurve.Read),
            YPosCurve = t.Section("YPosCurve", BlueprintCurve.Read),
            ZPosCurve = t.Section("ZPosCurve", BlueprintCurve.Read),
            InitialRotationCurve = t.Section("InitialRotationCurve", BlueprintCurve.Read),
            RotationRateCurve = t.Section("RotationRateCurve", BlueprintCurve.Read),
            FrameRateCurve = t.Section("FrameRateCurve", BlueprintCurve.Read),
            TextureSelectionCurve = t.Section("TextureSelectionCurve", BlueprintCurve.Read),
            RampSelectionCurve = t.Section("RampSelectionCurve", BlueprintCurve.Read),
        };
    }

    /// <summary>
    /// A ribbon that follows a moving bone (<c>TrailEmitterBlueprint { ... }</c>), e.g. a contrail.
    /// </summary>
    public sealed record BlueprintTrailEmitter : BlueprintEffect
    {
        /// <summary>
        /// The length of the trail.
        /// </summary>
        public double? TrailLength { get; init; }

        /// <summary>
        /// The width of the trail.
        /// </summary>
        public double? Size { get; init; }

        /// <summary>
        /// The order the trail is drawn in.
        /// </summary>
        public double? SortOrder { get; init; }

        /// <summary>
        /// The blend mode of the trail, as the game's number.
        /// </summary>
        public double? BlendMode { get; init; }

        /// <summary>
        /// The texture that repeats along the trail.
        /// </summary>
        public string? RepeatTexture { get; init; }

        /// <summary>
        /// The texture the trail's colour ramps through.
        /// </summary>
        public string? RampTexture { get; init; }

        /// <summary>
        /// How often the texture repeats along the trail.
        /// </summary>
        public double? TextureRepeatRate { get; init; }

        /// <summary>
        /// How fast the texture scrolls along its U axis.
        /// </summary>
        public double? UShift { get; init; }

        /// <summary>
        /// How fast the texture scrolls along its V axis.
        /// </summary>
        public double? VShift { get; init; }

        internal static BlueprintTrailEmitter Read(LuaTableReader t, string blueprintId, string source) => new BlueprintTrailEmitter
        {
            Raw = t.Table,
            BlueprintId = blueprintId,
            Source = source,
            Lifetime = t.Number("Lifetime"),
            LODCutoff = t.Number("LODCutoff"),
            LowFidelity = t.Bool("LowFidelity"),
            MedFidelity = t.Bool("MedFidelity"),
            HighFidelity = t.Bool("HighFidelity"),
            TrailLength = t.Number("TrailLength"),
            Size = t.Number("Size"),
            SortOrder = t.Number("SortOrder"),
            BlendMode = t.Number("BlendMode"),
            RepeatTexture = t.String("RepeatTexture"),
            RampTexture = t.String("RampTexture"),
            TextureRepeatRate = t.Number("TextureRepeatRate"),
            UShift = t.Number("UShift"),
            VShift = t.Number("VShift"),
        };
    }

    /// <summary>
    /// A textured beam between two points (<c>BeamBlueprint { ... }</c>).
    /// </summary>
    public sealed record BlueprintBeam : BlueprintEffect
    {
        /// <summary>
        /// The length of the beam.
        /// </summary>
        public double? Length { get; init; }

        /// <summary>
        /// The width of the beam.
        /// </summary>
        public double? Thickness { get; init; }

        /// <summary>
        /// The texture of the beam.
        /// </summary>
        public string? TextureName { get; init; }

        /// <summary>
        /// The colour and alpha at the start of the beam; the beam interpolates to <see cref="EndColor"/>.
        /// </summary>
        public BlueprintColor? StartColor { get; init; }

        /// <summary>
        /// The colour and alpha at the end of the beam.
        /// </summary>
        public BlueprintColor? EndColor { get; init; }

        /// <summary>
        /// How fast the texture scrolls along its U axis.
        /// </summary>
        public double? UShift { get; init; }

        /// <summary>
        /// How fast the texture scrolls along its V axis.
        /// </summary>
        public double? VShift { get; init; }

        /// <summary>
        /// How often the texture repeats along the beam.
        /// </summary>
        public double? RepeatRate { get; init; }

        /// <summary>
        /// The blend mode of the beam, as the game's number.
        /// </summary>
        public double? Blendmode { get; init; }

        internal static BlueprintBeam Read(LuaTableReader t, string blueprintId, string source) => new BlueprintBeam
        {
            Raw = t.Table,
            BlueprintId = blueprintId,
            Source = source,
            Lifetime = t.Number("Lifetime"),
            LODCutoff = t.Number("LODCutoff"),
            LowFidelity = t.Bool("LowFidelity"),
            MedFidelity = t.Bool("MedFidelity"),
            HighFidelity = t.Bool("HighFidelity"),
            Length = t.Number("Length"),
            Thickness = t.Number("Thickness"),
            TextureName = t.String("TextureName"),
            StartColor = t.Section("StartColor", BlueprintColor.Read),
            EndColor = t.Section("EndColor", BlueprintColor.Read),
            UShift = t.Number("UShift"),
            VShift = t.Number("VShift"),
            RepeatRate = t.Number("RepeatRate"),
            Blendmode = t.Number("Blendmode"),
        };
    }

    /// <summary>
    /// A curve over an emitter's lifetime: <c>{ XRange = 1, Keys = { { x = 0.5, y = 0, z = 0 }, ... } }</c>.
    /// Each key is a point (x = time, y = value) with z the random spread around the value.
    /// </summary>
    public sealed record BlueprintCurve : BlueprintTable
    {
        /// <summary>
        /// The value of <c>x</c> that marks the end of the emitter's cycle.
        /// </summary>
        public double? XRange { get; init; }

        /// <summary>
        /// The points of the curve, joined by straight segments.
        /// </summary>
        public IReadOnlyList<BlueprintCurveKey> Keys { get; init; } = [];

        internal static BlueprintCurve Read(LuaTableReader t) => new BlueprintCurve
        {
            Raw = t.Table,
            XRange = t.Number("XRange"),
            Keys = t.List("Keys", key => new BlueprintCurveKey(key.Number("x") ?? 0, key.Number("y") ?? 0, key.Number("z") ?? 0)),
        };
    }

    /// <summary>
    /// A point of a <see cref="BlueprintCurve"/>.
    /// </summary>
    /// <param name="X">The time of the point, relative to <see cref="BlueprintCurve.XRange"/>.</param>
    /// <param name="Y">The value at the point.</param>
    /// <param name="Z">The range within which the value is randomised.</param>
    public readonly record struct BlueprintCurveKey(double X, double Y, double Z);

    /// <summary>
    /// A colour written as <c>{ x = r, y = g, z = b, w = a }</c>, each 0 to 1.
    /// </summary>
    public sealed record BlueprintColor : BlueprintTable
    {
        /// <summary>
        /// The red component, 0 to 1.
        /// </summary>
        public double? X { get; init; }

        /// <summary>
        /// The green component, 0 to 1.
        /// </summary>
        public double? Y { get; init; }

        /// <summary>
        /// The blue component, 0 to 1.
        /// </summary>
        public double? Z { get; init; }

        /// <summary>
        /// The alpha component, 0 to 1.
        /// </summary>
        public double? W { get; init; }

        internal static BlueprintColor Read(LuaTableReader t) => new BlueprintColor
        {
            Raw = t.Table,
            X = t.Number("x"),
            Y = t.Number("y"),
            Z = t.Number("z"),
            W = t.Number("w"),
        };
    }
}
