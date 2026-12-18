using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A weapon of a unit (an entry of its <c>Weapon</c> table). Units without a real weapon often
    /// still have a <c>DeathWeapon</c> (the explosion when they die). Fields follow
    /// <c>engine/Core/Blueprints/WeaponBlueprint.lua</c> in the FA repository; distances are in
    /// ogrids (map cells), times in seconds and angles in degrees.
    /// </summary>
    public sealed record BlueprintWeapon : BlueprintTable
    {
        /// <summary>
        /// The name the unit's script refers to the weapon by, e.g. <c>MainGun</c>. Absent on some
        /// dummy weapons that only aim a turret.
        /// </summary>
        public string? Label { get; init; }

        /// <summary>
        /// The weapon's name in lobby restrictions and in the game's debug output.
        /// </summary>
        public string? DisplayName { get; init; }

        /// <summary>
        /// The kind of weapon, e.g. <c>Direct Fire</c>, <c>Artillery</c>, <c>Anti Air</c>, <c>Missile</c>, <c>Death</c>.
        /// </summary>
        public string? WeaponCategory { get; init; }

        /// <summary>
        /// The range category the weapon satisfies, e.g. <c>UWRC_DirectFire</c>, <c>UWRC_IndirectFire</c>,
        /// <c>UWRC_AntiAir</c>.
        /// </summary>
        public string? RangeCategory { get; init; }

        /// <summary>
        /// Damage per projectile (or per beam pulse).
        /// </summary>
        public double? Damage { get; init; }

        /// <summary>
        /// The radius of the blast, in ogrids; 0 or absent for damage to the target only.
        /// </summary>
        public double? DamageRadius { get; init; }

        /// <summary>
        /// The kind of damage dealt, e.g. <c>Normal</c>, <c>Overcharge</c>, <c>Deathnuke</c>.
        /// </summary>
        public string? DamageType { get; init; }

        /// <summary>
        /// Whether friendly units take damage from the weapon.
        /// </summary>
        public bool? DamageFriendly { get; init; }

        /// <summary>
        /// Whether the weapon's projectiles collide with friendly units.
        /// </summary>
        public bool? CollideFriendly { get; init; }

        /// <summary>
        /// The damage done on impact by a damage-over-time weapon, whose <see cref="Damage"/> is
        /// applied on every pulse.
        /// </summary>
        public double? InitialDamage { get; init; }

        /// <summary>
        /// The number of damage-over-time pulses, spread over <see cref="DoTTime"/> seconds.
        /// </summary>
        public double? DoTPulses { get; init; }

        /// <summary>
        /// How long the damage over time lasts, in seconds.
        /// </summary>
        public double? DoTTime { get; init; }

        /// <summary>
        /// The minimum distance to a target for the weapon to fire, in ogrids.
        /// </summary>
        public double? MinRadius { get; init; }

        /// <summary>
        /// The maximum distance to a target for the weapon to fire, in ogrids.
        /// </summary>
        public double? MaxRadius { get; init; }

        /// <summary>
        /// Shots per second (the game rounds the interval to whole ticks).
        /// </summary>
        public double? RateOfFire { get; init; }

        /// <summary>
        /// The speed of a projectile leaving the muzzle, in ogrids per second; the ballistics use it.
        /// </summary>
        public double? MuzzleVelocity { get; init; }

        /// <summary>
        /// How many times the muzzles fire during one firing of a rack.
        /// </summary>
        public int? MuzzleSalvoSize { get; init; }

        /// <summary>
        /// The time between muzzles firing, in seconds; 0 fires them together.
        /// </summary>
        public double? MuzzleSalvoDelay { get; init; }

        /// <summary>
        /// The rack salvo size the game derives for backwards compatibility; the game sets it to 1.
        /// </summary>
        public int? RackSalvoSize { get; init; }

        /// <summary>
        /// The number of projectiles per firing; the game derives it from <see cref="MuzzleSalvoSize"/>.
        /// </summary>
        public int? ProjectilesPerOnFire { get; init; }

        /// <summary>
        /// The projectile blueprint, e.g. <c>/projectiles/TDFGauss01/TDFGauss01_proj.bp</c>. Compare
        /// case-insensitively with <see cref="Blueprint.BlueprintId"/>, which is lower case.
        /// </summary>
        public string? ProjectileId { get; init; }

        /// <summary>
        /// The lifetime of the fired projectile, in seconds; 0 uses the lifetime of the projectile's own blueprint.
        /// </summary>
        public double? ProjectileLifetime { get; init; }

        /// <summary>
        /// The ballistic arc of the projectile, e.g. <c>RULEUBA_None</c>, <c>RULEUBA_LowArc</c>, <c>RULEUBA_HighArc</c>.
        /// </summary>
        public string? BallisticArc { get; init; }

        /// <summary>
        /// How far the barrel may be misaligned before the weapon fires, in degrees.
        /// </summary>
        public double? FiringTolerance { get; init; }

        /// <summary>
        /// How far from the target a shot may land at random; the spread grows with distance
        /// unless the blueprint sets <c>FixedSpreadRadius</c>.
        /// </summary>
        public double? FiringRandomness { get; init; }

        /// <summary>
        /// Whether the weapon has a turret.
        /// </summary>
        public bool? Turreted { get; init; }

        /// <summary>
        /// The angle to either side of the rest pose that the turret can turn to, in degrees.
        /// </summary>
        public double? TurretYawRange { get; init; }

        /// <summary>
        /// How fast the turret turns, in degrees per second.
        /// </summary>
        public double? TurretYawSpeed { get; init; }

        /// <summary>
        /// The angle above and below the rest pose that the turret can pitch to, in degrees.
        /// </summary>
        public double? TurretPitchRange { get; init; }

        /// <summary>
        /// How fast the turret pitches, in degrees per second.
        /// </summary>
        public double? TurretPitchSpeed { get; init; }

        /// <summary>
        /// The energy the weapon needs to fire, drained at <see cref="EnergyDrainPerSecond"/>.
        /// </summary>
        public double? EnergyRequired { get; init; }

        /// <summary>
        /// The energy the weapon drains per second until it reaches <see cref="EnergyRequired"/>.
        /// </summary>
        public double? EnergyDrainPerSecond { get; init; }

        /// <summary>
        /// Whether a beam fires without stopping; this overrides <see cref="RateOfFire"/>.
        /// </summary>
        public bool? ContinuousBeam { get; init; }

        /// <summary>
        /// How long a beam exists, in seconds.
        /// </summary>
        public double? BeamLifetime { get; init; }

        /// <summary>
        /// The interval between a beam's collision checks, in seconds; 0 damages on every tick.
        /// </summary>
        public double? BeamCollisionDelay { get; init; }

        /// <summary>
        /// Whether a player has to order the attack or launch directly; set for missile launchers.
        /// </summary>
        public bool? ManualFire { get; init; }

        /// <summary>
        /// Whether the weapon accepts nuke orders and uses nuke silo ammunition.
        /// </summary>
        public bool? NukeWeapon { get; init; }

        /// <summary>
        /// The damage per segment of a nuke's inner ring.
        /// </summary>
        public double? NukeInnerRingDamage { get; init; }

        /// <summary>
        /// The radius of a nuke's inner damage ring, in ogrids.
        /// </summary>
        public double? NukeInnerRingRadius { get; init; }

        /// <summary>
        /// The damage per segment of a nuke's outer ring.
        /// </summary>
        public double? NukeOuterRingDamage { get; init; }

        /// <summary>
        /// The radius of a nuke's outer damage ring, in ogrids.
        /// </summary>
        public double? NukeOuterRingRadius { get; init; }

        /// <summary>
        /// Whether the weapon needs a projectile built and stored in a silo before it can fire.
        /// </summary>
        public bool? CountedProjectile { get; init; }

        /// <summary>
        /// How many counted projectiles the weapon can hold.
        /// </summary>
        public double? MaxProjectileStorage { get; init; }

        /// <summary>
        /// How many counted projectiles the unit starts with, at most <see cref="MaxProjectileStorage"/>.
        /// </summary>
        public double? InitialProjectileStorage { get; init; }

        /// <summary>
        /// The enhancement that enables the weapon, e.g. <c>TacticalMissile</c>.
        /// </summary>
        public string? EnabledByEnhancement { get; init; }

        /// <summary>
        /// Category expressions in order of preference, e.g. <c>COMMAND</c>, <c>TECH3 MOBILE</c>.
        /// </summary>
        public IReadOnlyList<string> TargetPriorities { get; init; } = [];

        /// <summary>
        /// Comma separated category names that are never valid targets.
        /// </summary>
        public string? TargetRestrictDisallow { get; init; }

        /// <summary>
        /// Comma separated category names that are the only valid targets.
        /// </summary>
        public string? TargetRestrictOnlyAllow { get; init; }

        /// <summary>
        /// Per layer of the unit, the layers it can fire at, e.g. <c>Land → "Land|Water|Seabed"</c>.
        /// </summary>
        public IReadOnlyDictionary<string, string> FireTargetLayerCapsTable { get; init; } = new Dictionary<string, string>();

        /// <summary>
        /// Whether the weapon only fires at targets above the water.
        /// </summary>
        public bool? AboveWaterTargetsOnly { get; init; }

        /// <summary>
        /// Whether the weapon only fires while its unit is above the water.
        /// </summary>
        public bool? AboveWaterFireOnly { get; init; }

        /// <summary>
        /// Whether the weapon only fires while its unit is underwater.
        /// </summary>
        public bool? BelowWaterFireOnly { get; init; }

        /// <summary>
        /// Whether the weapon has to unpack before it can fire.
        /// </summary>
        public bool? WeaponUnpacks { get; init; }

        /// <summary>
        /// The overcharge settings; set on a commander's overcharge weapon.
        /// </summary>
        public BlueprintWeaponOvercharge? Overcharge { get; init; }

        /// <summary>
        /// Sounds by event, e.g. <c>Fire</c>.
        /// </summary>
        public IReadOnlyDictionary<string, BlueprintSound> Audio { get; init; } = new Dictionary<string, BlueprintSound>();

        internal static BlueprintWeapon Read(LuaTableReader t) => new BlueprintWeapon
        {
            Raw = t.Table,
            Label = t.String("Label"),
            DisplayName = t.String("DisplayName"),
            WeaponCategory = t.String("WeaponCategory"),
            RangeCategory = t.String("RangeCategory"),
            Damage = t.Number("Damage"),
            DamageRadius = t.Number("DamageRadius"),
            DamageType = t.String("DamageType"),
            DamageFriendly = t.Bool("DamageFriendly"),
            CollideFriendly = t.Bool("CollideFriendly"),
            InitialDamage = t.Number("InitialDamage"),
            DoTPulses = t.Number("DoTPulses"),
            DoTTime = t.Number("DoTTime"),
            MinRadius = t.Number("MinRadius"),
            MaxRadius = t.Number("MaxRadius"),
            RateOfFire = t.Number("RateOfFire"),
            MuzzleVelocity = t.Number("MuzzleVelocity"),
            MuzzleSalvoSize = t.Integer("MuzzleSalvoSize"),
            MuzzleSalvoDelay = t.Number("MuzzleSalvoDelay"),
            RackSalvoSize = t.Integer("RackSalvoSize"),
            ProjectilesPerOnFire = t.Integer("ProjectilesPerOnFire"),
            ProjectileId = t.String("ProjectileId"),
            ProjectileLifetime = t.Number("ProjectileLifetime"),
            BallisticArc = t.String("BallisticArc"),
            FiringTolerance = t.Number("FiringTolerance"),
            FiringRandomness = t.Number("FiringRandomness"),
            Turreted = t.Bool("Turreted"),
            TurretYawRange = t.Number("TurretYawRange"),
            TurretYawSpeed = t.Number("TurretYawSpeed"),
            TurretPitchRange = t.Number("TurretPitchRange"),
            TurretPitchSpeed = t.Number("TurretPitchSpeed"),
            EnergyRequired = t.Number("EnergyRequired"),
            EnergyDrainPerSecond = t.Number("EnergyDrainPerSecond"),
            ContinuousBeam = t.Bool("ContinuousBeam"),
            BeamLifetime = t.Number("BeamLifetime"),
            BeamCollisionDelay = t.Number("BeamCollisionDelay"),
            ManualFire = t.Bool("ManualFire"),
            NukeWeapon = t.Bool("NukeWeapon"),
            NukeInnerRingDamage = t.Number("NukeInnerRingDamage"),
            NukeInnerRingRadius = t.Number("NukeInnerRingRadius"),
            NukeOuterRingDamage = t.Number("NukeOuterRingDamage"),
            NukeOuterRingRadius = t.Number("NukeOuterRingRadius"),
            CountedProjectile = t.Bool("CountedProjectile"),
            MaxProjectileStorage = t.Number("MaxProjectileStorage"),
            InitialProjectileStorage = t.Number("InitialProjectileStorage"),
            EnabledByEnhancement = t.String("EnabledByEnhancement"),
            TargetPriorities = t.Strings("TargetPriorities"),
            TargetRestrictDisallow = t.String("TargetRestrictDisallow"),
            TargetRestrictOnlyAllow = t.String("TargetRestrictOnlyAllow"),
            FireTargetLayerCapsTable = t.StringDictionary("FireTargetLayerCapsTable"),
            AboveWaterTargetsOnly = t.Bool("AboveWaterTargetsOnly"),
            AboveWaterFireOnly = t.Bool("AboveWaterFireOnly"),
            BelowWaterFireOnly = t.Bool("BelowWaterFireOnly"),
            WeaponUnpacks = t.Bool("WeaponUnpacks"),
            Overcharge = t.Section("Overcharge", BlueprintWeaponOvercharge.Read),
            Audio = t.Dictionary("Audio", BlueprintSound.Read),
        };
    }

    /// <summary>
    /// The overcharge settings of an ACU's overcharge weapon. The keys are lower camel case in the file.
    /// </summary>
    public sealed record BlueprintWeaponOvercharge : BlueprintTable
    {
        /// <summary>
        /// The fraction of the current energy storage that can be spent on an overcharge, 0 to 1;
        /// the energy is converted to damage, then clamped to <see cref="MinDamage"/> and <see cref="MaxDamage"/>.
        /// </summary>
        public double? EnergyMult { get; init; }

        /// <summary>
        /// The flat damage to commanders, whatever the energy storage.
        /// </summary>
        public double? CommandDamage { get; init; }

        /// <summary>
        /// The flat damage to structures, whatever the energy storage.
        /// </summary>
        public double? StructureDamage { get; init; }

        /// <summary>
        /// The lower bound of the damage the energy converts to.
        /// </summary>
        public double? MinDamage { get; init; }

        /// <summary>
        /// The upper bound of the damage the energy converts to.
        /// </summary>
        public double? MaxDamage { get; init; }

        internal static BlueprintWeaponOvercharge Read(LuaTableReader t) => new BlueprintWeaponOvercharge
        {
            Raw = t.Table,
            EnergyMult = t.Number("energyMult"),
            CommandDamage = t.Number("commandDamage"),
            StructureDamage = t.Number("structureDamage"),
            MinDamage = t.Number("minDamage"),
            MaxDamage = t.Number("maxDamage"),
        };
    }
}
