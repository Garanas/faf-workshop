using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A projectile (<c>ProjectileBlueprint { ... }</c> in <c>projectiles/*/*_proj.bp</c>); its id is
    /// the lower case path, e.g. <c>/projectiles/tdfgauss01/tdfgauss01_proj.bp</c>. Damage is not
    /// part of the projectile: it comes from the weapon that fires it. Fields follow
    /// <c>engine/Core/Blueprints/ProjectileBlueprint.lua</c> in the FA repository.
    /// </summary>
    public sealed record BlueprintProjectile : BlueprintEntity
    {
        /// <summary>
        /// The descriptive <c>General</c> section.
        /// </summary>
        public required BlueprintProjectileGeneral General { get; init; }

        /// <summary>
        /// The <c>Physics</c> section: speed, turning, tracking and collision.
        /// </summary>
        public required BlueprintProjectilePhysics Physics { get; init; }

        /// <summary>
        /// The <c>Display</c> section: mesh and scale.
        /// </summary>
        public required BlueprintProjectileDisplay Display { get; init; }

        /// <summary>
        /// Set for projectiles that can be shot down (missiles).
        /// </summary>
        public BlueprintProjectileDefense? Defense { get; init; }

        /// <summary>
        /// Set for projectiles that are built (strategic and tactical missiles).
        /// </summary>
        public BlueprintProjectileEconomy? Economy { get; init; }

        /// <summary>
        /// Sounds by event, e.g. <c>Impact</c>, <c>ImpactWater</c>.
        /// </summary>
        public IReadOnlyDictionary<string, BlueprintSound> Audio { get; init; } = new Dictionary<string, BlueprintSound>();

        internal static BlueprintProjectile Read(LuaTableReader t, string blueprintId, string source) => new BlueprintProjectile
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
            General = t.SectionOrEmpty("General", BlueprintProjectileGeneral.Read),
            Physics = t.SectionOrEmpty("Physics", BlueprintProjectilePhysics.Read),
            Display = t.SectionOrEmpty("Display", BlueprintProjectileDisplay.Read),
            Defense = t.Section("Defense", BlueprintProjectileDefense.Read),
            Economy = t.Section("Economy", BlueprintProjectileEconomy.Read),
            Audio = t.Dictionary("Audio", BlueprintSound.Read),
        };
    }

    /// <summary>
    /// Descriptive information; the game itself does not use it.
    /// </summary>
    public sealed record BlueprintProjectileGeneral : BlueprintTable
    {
        /// <summary>
        /// E.g. <c>Direct Fire</c>, <c>Anti Air</c>, <c>Missile</c>.
        /// </summary>
        public string? Category { get; init; }

        /// <summary>
        /// The entity category the file declares, as text.
        /// </summary>
        public string? EntityCategory { get; init; }

        /// <summary>
        /// The faction the file declares, as text.
        /// </summary>
        public string? Faction { get; init; }

        /// <summary>
        /// The tech level the file declares.
        /// </summary>
        public double? TechLevel { get; init; }

        /// <summary>
        /// The weapon that fires it, e.g. <c>Gauss Cannon</c>.
        /// </summary>
        public string? Weapon { get; init; }

        internal static BlueprintProjectileGeneral Read(LuaTableReader t) => new BlueprintProjectileGeneral
        {
            Raw = t.Table,
            Category = t.String("Category"),
            EntityCategory = t.String("EntityCategory"),
            Faction = t.String("Faction"),
            TechLevel = t.Number("TechLevel"),
            Weapon = t.String("Weapon"),
        };
    }

    /// <summary>
    /// The <c>Physics</c> section of a projectile. Speeds are in ogrids per second, accelerations
    /// in ogrids per second squared, angles in degrees.
    /// </summary>
    public sealed record BlueprintProjectilePhysics : BlueprintTable
    {
        /// <summary>
        /// The speed when the projectile is created.
        /// </summary>
        public double? InitialSpeed { get; init; }

        /// <summary>
        /// The random variation around <see cref="InitialSpeed"/>.
        /// </summary>
        public double? InitialSpeedRange { get; init; }

        /// <summary>
        /// The top speed.
        /// </summary>
        public double? MaxSpeed { get; init; }

        /// <summary>
        /// The forward acceleration.
        /// </summary>
        public double? Acceleration { get; init; }

        /// <summary>
        /// Seconds before the projectile is destroyed; the game uses 15 when the file leaves it out.
        /// A few files misspell it <c>LifeTime</c>, which the game ignores; so does this property.
        /// </summary>
        public double? Lifetime { get; init; }

        /// <summary>
        /// The lifetime left after the projectile loses its target, in seconds.
        /// </summary>
        public double? OnLostTargetLifetime { get; init; }

        /// <summary>
        /// Degrees per second a tracking projectile can turn.
        /// </summary>
        public double? TurnRate { get; init; }

        /// <summary>
        /// The random variation around <see cref="TurnRate"/>, in degrees per second.
        /// </summary>
        public double? TurnRateRange { get; init; }

        /// <summary>
        /// Whether the projectile turns to follow its target.
        /// </summary>
        public bool? TrackTarget { get; init; }

        /// <summary>
        /// Whether the projectile tracks as if it were an attack-ground attack.
        /// </summary>
        public bool? TrackTargetGround { get; init; }

        /// <summary>
        /// Whether a tracking projectile leads its target.
        /// </summary>
        public bool? LeadTarget { get; init; }

        /// <summary>
        /// Whether gravity (4.9 ogrids per second squared) acts on the projectile at first.
        /// </summary>
        public bool? UseGravity { get; init; }

        /// <summary>
        /// Whether the projectile always faces the direction it moves in.
        /// </summary>
        public bool? VelocityAlign { get; init; }

        /// <summary>
        /// Whether the projectile always stays upright.
        /// </summary>
        public bool? StayUpright { get; init; }

        /// <summary>
        /// Whether a tracking projectile tries to stay underwater.
        /// </summary>
        public bool? StayUnderwater { get; init; }

        /// <summary>
        /// Whether the projectile is destroyed when it touches water.
        /// </summary>
        public bool? DestroyOnWater { get; init; }

        /// <summary>
        /// Whether the projectile is checked for collisions with other entities.
        /// </summary>
        public bool? CollideEntity { get; init; }

        /// <summary>
        /// Whether the projectile is checked for collisions with the terrain and the water.
        /// </summary>
        public bool? CollideSurface { get; init; }

        /// <summary>
        /// Whether a bomb falls freely: with a muzzle velocity of 0, its horizontal speed is that of the
        /// firing weapon, towards the target.
        /// </summary>
        public bool? RealisticOrdinance { get; init; }

        /// <summary>
        /// The projectile detonates when it rises above this height over the ground, in ogrids.
        /// </summary>
        public double? DetonateAboveHeight { get; init; }

        /// <summary>
        /// The projectile detonates when it sinks below this height over the ground, in ogrids.
        /// </summary>
        public double? DetonateBelowHeight { get; init; }

        /// <summary>
        /// The rotation rate around a random axis, in degrees per second.
        /// </summary>
        public double? RotationalVelocity { get; init; }

        /// <summary>
        /// The largest zig-zag deflection.
        /// </summary>
        public double? MaxZigZag { get; init; }

        /// <summary>
        /// How often the zig-zag changes direction, in seconds.
        /// </summary>
        public double? ZigZagFrequency { get; init; }

        /// <summary>
        /// The number of fragments it splits into (e.g. cluster bombs), of blueprint <see cref="FragmentId"/>.
        /// </summary>
        public double? Fragments { get; init; }

        /// <summary>
        /// The projectile blueprint of a fragment.
        /// </summary>
        public string? FragmentId { get; init; }

        /// <summary>
        /// How large the impact radius of the sub-projectiles is, in ogrids.
        /// </summary>
        public double? FragmentRadius { get; init; }

        internal static BlueprintProjectilePhysics Read(LuaTableReader t) => new BlueprintProjectilePhysics
        {
            Raw = t.Table,
            InitialSpeed = t.Number("InitialSpeed"),
            InitialSpeedRange = t.Number("InitialSpeedRange"),
            MaxSpeed = t.Number("MaxSpeed"),
            Acceleration = t.Number("Acceleration"),
            Lifetime = t.Number("Lifetime"),
            OnLostTargetLifetime = t.Number("OnLostTargetLifetime"),
            TurnRate = t.Number("TurnRate"),
            TurnRateRange = t.Number("TurnRateRange"),
            TrackTarget = t.Bool("TrackTarget"),
            TrackTargetGround = t.Bool("TrackTargetGround"),
            LeadTarget = t.Bool("LeadTarget"),
            UseGravity = t.Bool("UseGravity"),
            VelocityAlign = t.Bool("VelocityAlign"),
            StayUpright = t.Bool("StayUpright"),
            StayUnderwater = t.Bool("StayUnderwater"),
            DestroyOnWater = t.Bool("DestroyOnWater"),
            CollideEntity = t.Bool("CollideEntity"),
            CollideSurface = t.Bool("CollideSurface"),
            RealisticOrdinance = t.Bool("RealisticOrdinance"),
            DetonateAboveHeight = t.Number("DetonateAboveHeight"),
            DetonateBelowHeight = t.Number("DetonateBelowHeight"),
            RotationalVelocity = t.Number("RotationalVelocity"),
            MaxZigZag = t.Number("MaxZigZag"),
            ZigZagFrequency = t.Number("ZigZagFrequency"),
            Fragments = t.Number("Fragments"),
            FragmentId = t.String("FragmentId"),
            FragmentRadius = t.Number("FragmentRadius"),
        };
    }

    /// <summary>
    /// The <c>Display</c> section of a projectile.
    /// </summary>
    public sealed record BlueprintProjectileDisplay : BlueprintTable
    {
        /// <summary>
        /// The mesh written inline in the section.
        /// </summary>
        public BlueprintDisplayMesh? Mesh { get; init; }

        /// <summary>
        /// The mesh blueprint used to display the projectile, e.g. <c>/projectiles/TDFGauss01/TDFGauss01_mesh</c>.
        /// </summary>
        public string? MeshBlueprint { get; init; }

        /// <summary>
        /// The factor the mesh is scaled by.
        /// </summary>
        public double? UniformScale { get; init; }

        /// <summary>
        /// The size of the projectile's strategic icon square.
        /// </summary>
        public double? StrategicIconSize { get; init; }

        /// <summary>
        /// Whether the camera follows the projectile when it is created.
        /// </summary>
        public bool? CameraFollowsProjectile { get; init; }

        internal static BlueprintProjectileDisplay Read(LuaTableReader t) => new BlueprintProjectileDisplay
        {
            Raw = t.Table,
            Mesh = t.Section("Mesh", BlueprintDisplayMesh.Read),
            MeshBlueprint = t.String("MeshBlueprint"),
            UniformScale = t.Number("UniformScale"),
            StrategicIconSize = t.Number("StrategicIconSize"),
            CameraFollowsProjectile = t.Bool("CameraFollowsProjectile"),
        };
    }

    /// <summary>
    /// The <c>Defense</c> section of a projectile that can be shot down.
    /// </summary>
    public sealed record BlueprintProjectileDefense : BlueprintTable
    {
        /// <summary>
        /// The health the projectile starts with.
        /// </summary>
        public double? Health { get; init; }

        /// <summary>
        /// The most health the projectile can have.
        /// </summary>
        public double? MaxHealth { get; init; }

        internal static BlueprintProjectileDefense Read(LuaTableReader t) => new BlueprintProjectileDefense
        {
            Raw = t.Table,
            Health = t.Number("Health"),
            MaxHealth = t.Number("MaxHealth"),
        };
    }

    /// <summary>
    /// The <c>Economy</c> section of a projectile that is built in a silo.
    /// </summary>
    public sealed record BlueprintProjectileEconomy : BlueprintTable
    {
        /// <summary>
        /// The energy it costs to build the projectile.
        /// </summary>
        public double? BuildCostEnergy { get; init; }

        /// <summary>
        /// The mass it costs to build the projectile.
        /// </summary>
        public double? BuildCostMass { get; init; }

        /// <summary>
        /// The time to build the projectile, in build-power seconds.
        /// </summary>
        public double? BuildTime { get; init; }

        internal static BlueprintProjectileEconomy Read(LuaTableReader t) => new BlueprintProjectileEconomy
        {
            Raw = t.Table,
            BuildCostEnergy = t.Number("BuildCostEnergy"),
            BuildCostMass = t.Number("BuildCostMass"),
            BuildTime = t.Number("BuildTime"),
        };
    }
}
