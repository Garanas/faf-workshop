using FAForever.FileFormats.Lua;

namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// A unit (<c>UnitBlueprint { ... }</c> in <c>units/*/*_unit.bp</c>); its id is the short one,
    /// e.g. <c>uel0101</c>. Fields follow <c>engine/Core/Blueprints/UnitBlueprint.lua</c> in the FA
    /// repository; distances are in ogrids (map cells), times in seconds and angles in degrees.
    /// </summary>
    public sealed record BlueprintUnit : BlueprintEntity
    {
        /// <summary>
        /// The unit's position in the list of build icons.
        /// </summary>
        public double? BuildIconSortPriority { get; init; }

        /// <summary>
        /// 1 to 3 for the categories <c>TECH1</c> to <c>TECH3</c>, 4 for <c>EXPERIMENTAL</c>, null otherwise
        /// (e.g. commanders, which have <c>COMMAND</c>).
        /// </summary>
        public int? TechLevel =>
            HasCategory("EXPERIMENTAL") ? 4 : HasCategory("TECH3") ? 3 : HasCategory("TECH2") ? 2 : HasCategory("TECH1") ? 1 : null;

        /// <summary>
        /// The <c>General</c> section: names, classification, upgrade chain and orders.
        /// </summary>
        public required BlueprintUnitGeneral General { get; init; }

        /// <summary>
        /// The <c>Economy</c> section: costs, build power and resource flows.
        /// </summary>
        public required BlueprintUnitEconomy Economy { get; init; }

        /// <summary>
        /// The <c>Defense</c> section: health, armour and shield.
        /// </summary>
        public required BlueprintUnitDefense Defense { get; init; }

        /// <summary>
        /// The <c>Physics</c> section: movement and the space a structure takes.
        /// </summary>
        public required BlueprintUnitPhysics Physics { get; init; }

        /// <summary>
        /// The <c>Intel</c> section: vision, radar, sonar, stealth and cloak.
        /// </summary>
        public required BlueprintUnitIntel Intel { get; init; }

        /// <summary>
        /// The <c>Display</c> section: mesh, scale and the abilities the unit view lists.
        /// </summary>
        public required BlueprintUnitDisplay Display { get; init; }

        /// <summary>
        /// Flight characteristics; only aircraft (and a few hovering units) have them.
        /// </summary>
        public BlueprintUnitAir? Air { get; init; }

        /// <summary>
        /// How the unit is carried by, or carries, other units; set on transports and on units a transport can take.
        /// </summary>
        public BlueprintUnitTransport? Transport { get; init; }

        /// <summary>
        /// The footprint the unit occupies for pathfinding, when the unit's top level sets one.
        /// </summary>
        public BlueprintFootprint? Footprint { get; init; }

        /// <summary>
        /// The kills needed per veterancy level, in the old kill-based system (the <c>Veteran</c> table).
        /// </summary>
        public BlueprintUnitVeterancy? Veteran { get; init; }

        /// <summary>
        /// The mass to kill per veterancy level, relative to the previous level; takes precedence
        /// over <see cref="VeteranMassMult"/>.
        /// </summary>
        public IReadOnlyList<double> VeteranMass { get; init; } = [];

        /// <summary>
        /// The multiple of the unit's own mass cost needed per veterancy level.
        /// </summary>
        public double? VeteranMassMult { get; init; }

        /// <summary>
        /// What the unit leaves behind when it dies.
        /// </summary>
        public BlueprintUnitWreckage? Wreckage { get; init; }

        /// <summary>
        /// The weapons in file order (the <c>Weapon</c> table).
        /// </summary>
        public IReadOnlyList<BlueprintWeapon> Weapons { get; init; } = [];

        /// <summary>
        /// Enhancements by name, e.g. <c>AdvancedEngineering</c>, including the "...Remove" entries
        /// that undo one. The <c>Slots</c> entry of the table is not an enhancement and left out.
        /// </summary>
        public IReadOnlyDictionary<string, BlueprintUnitEnhancement> Enhancements { get; init; } = new Dictionary<string, BlueprintUnitEnhancement>();

        /// <summary>
        /// Sounds by event, e.g. <c>Destroyed</c>, <c>UISelection</c>.
        /// </summary>
        public IReadOnlyDictionary<string, BlueprintSound> Audio { get; init; } = new Dictionary<string, BlueprintSound>();

        internal static BlueprintUnit Read(LuaTableReader t, string blueprintId, string source) => new BlueprintUnit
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
            BuildIconSortPriority = t.Number("BuildIconSortPriority"),
            General = t.SectionOrEmpty("General", BlueprintUnitGeneral.Read),
            Economy = t.SectionOrEmpty("Economy", BlueprintUnitEconomy.Read),
            Defense = t.SectionOrEmpty("Defense", BlueprintUnitDefense.Read),
            Physics = t.SectionOrEmpty("Physics", BlueprintUnitPhysics.Read),
            Intel = t.SectionOrEmpty("Intel", BlueprintUnitIntel.Read),
            Display = t.SectionOrEmpty("Display", BlueprintUnitDisplay.Read),
            Air = t.Section("Air", BlueprintUnitAir.Read),
            Transport = t.Section("Transport", BlueprintUnitTransport.Read),
            Footprint = t.Section("Footprint", BlueprintFootprint.Read),
            Veteran = t.Section("Veteran", BlueprintUnitVeterancy.Read),
            VeteranMass = t.Numbers("VeteranMass"),
            VeteranMassMult = t.Number("VeteranMassMult"),
            Wreckage = t.Section("Wreckage", BlueprintUnitWreckage.Read),
            Weapons = t.List("Weapon", BlueprintWeapon.Read),
            Enhancements = t.Dictionary("Enhancements", BlueprintUnitEnhancement.Read, name => name != "Slots"),
            Audio = t.Dictionary("Audio", BlueprintSound.Read),
        };
    }

    /// <summary>
    /// The <c>General</c> section of a unit.
    /// </summary>
    public sealed record BlueprintUnitGeneral : BlueprintTable
    {
        /// <summary>
        /// The unit's name, e.g. <c>&lt;LOC uel0001_name&gt;Black Ops ACU</c> (with its localisation tag).
        /// </summary>
        public string? UnitName { get; init; }

        /// <summary>
        /// E.g. <c>Command</c>, <c>Direct Fire</c>, <c>Construction</c>.
        /// </summary>
        public string? Category { get; init; }

        /// <summary>
        /// E.g. <c>RULEUC_Commander</c>.
        /// </summary>
        public string? Classification { get; init; }

        /// <summary>
        /// <c>RULEUTL_Basic</c>, <c>RULEUTL_Advanced</c>, <c>RULEUTL_Secret</c> or <c>RULEUTL_Experimental</c>.
        /// Most units leave it out: use <see cref="BlueprintUnit.TechLevel"/>, from the categories.
        /// </summary>
        public string? TechLevel { get; init; }

        /// <summary>
        /// <c>UEF</c>, <c>Aeon</c>, <c>Cybran</c> or <c>Seraphim</c>.
        /// </summary>
        public string? FactionName { get; init; }

        /// <summary>
        /// The background of the build icon: <c>land</c>, <c>air</c>, <c>sea</c> or <c>amph</c>.
        /// </summary>
        public string? Icon { get; init; }

        /// <summary>
        /// The share of the unit cap the unit takes; the game uses 1 when the file leaves it out.
        /// </summary>
        public double? CapCost { get; init; }

        /// <summary>
        /// The blueprint id of the unit this one is upgraded from, if any.
        /// </summary>
        public string? UpgradesFrom { get; init; }

        /// <summary>
        /// The blueprint id of the unit this one is upgraded to, if any.
        /// </summary>
        public string? UpgradesTo { get; init; }

        /// <summary>
        /// The blueprint id of the unit at the start of the upgrade chain. Without it the unit may
        /// refuse to upgrade even when <see cref="UpgradesFrom"/> and <see cref="UpgradesTo"/> are set.
        /// </summary>
        public string? UpgradesFromBase { get; init; }

        /// <summary>
        /// The orders the unit accepts, e.g. <c>RULEUCC_Move</c>, <c>RULEUCC_Attack</c>.
        /// </summary>
        public IReadOnlySet<string> CommandCaps { get; init; } = new HashSet<string>();

        /// <summary>
        /// The toggles the unit has, e.g. <c>RULEUTC_ShieldToggle</c>.
        /// </summary>
        public IReadOnlySet<string> ToggleCaps { get; init; } = new HashSet<string>();

        internal static BlueprintUnitGeneral Read(LuaTableReader t) => new BlueprintUnitGeneral
        {
            Raw = t.Table,
            UnitName = t.String("UnitName"),
            Category = t.String("Category"),
            Classification = t.String("Classification"),
            TechLevel = t.String("TechLevel"),
            FactionName = t.String("FactionName"),
            Icon = t.String("Icon"),
            CapCost = t.Number("CapCost"),
            UpgradesFrom = t.String("UpgradesFrom"),
            UpgradesTo = t.String("UpgradesTo"),
            UpgradesFromBase = t.String("UpgradesFromBase"),
            CommandCaps = t.Flags("CommandCaps"),
            ToggleCaps = t.Flags("ToggleCaps"),
        };
    }

    /// <summary>
    /// The <c>Economy</c> section of a unit.
    /// </summary>
    public sealed record BlueprintUnitEconomy : BlueprintTable
    {
        /// <summary>
        /// The energy it costs to build the unit.
        /// </summary>
        public double? BuildCostEnergy { get; init; }

        /// <summary>
        /// The mass it costs to build the unit.
        /// </summary>
        public double? BuildCostMass { get; init; }

        /// <summary>
        /// Build time in build-power seconds: a builder with build rate 10 takes BuildTime / 10 seconds.
        /// </summary>
        public double? BuildTime { get; init; }

        /// <summary>
        /// The build power of the unit itself.
        /// </summary>
        public double? BuildRate { get; init; }

        /// <summary>
        /// Category expressions of what it can build, e.g. <c>BUILTBYTIER1ENGINEER UEF</c>.
        /// </summary>
        public IReadOnlyList<string> BuildableCategory { get; init; } = [];

        /// <summary>
        /// How far from its target a builder can work, in ogrids.
        /// </summary>
        public double? MaxBuildDistance { get; init; }

        /// <summary>
        /// The energy the unit produces per second.
        /// </summary>
        public double? ProductionPerSecondEnergy { get; init; }

        /// <summary>
        /// The mass the unit produces per second.
        /// </summary>
        public double? ProductionPerSecondMass { get; init; }

        /// <summary>
        /// The energy the unit consumes per second to stay active, as shields and intel do.
        /// </summary>
        public double? MaintenanceConsumptionPerSecondEnergy { get; init; }

        /// <summary>
        /// The mass the unit consumes per second to stay active.
        /// </summary>
        public double? MaintenanceConsumptionPerSecondMass { get; init; }

        /// <summary>
        /// The energy storage the unit adds to the shared pool.
        /// </summary>
        public double? StorageEnergy { get; init; }

        /// <summary>
        /// The mass storage the unit adds to the shared pool.
        /// </summary>
        public double? StorageMass { get; init; }

        internal static BlueprintUnitEconomy Read(LuaTableReader t) => new BlueprintUnitEconomy
        {
            Raw = t.Table,
            BuildCostEnergy = t.Number("BuildCostEnergy"),
            BuildCostMass = t.Number("BuildCostMass"),
            BuildTime = t.Number("BuildTime"),
            BuildRate = t.Number("BuildRate"),
            BuildableCategory = t.Strings("BuildableCategory"),
            MaxBuildDistance = t.Number("MaxBuildDistance"),
            ProductionPerSecondEnergy = t.Number("ProductionPerSecondEnergy"),
            ProductionPerSecondMass = t.Number("ProductionPerSecondMass"),
            MaintenanceConsumptionPerSecondEnergy = t.Number("MaintenanceConsumptionPerSecondEnergy"),
            MaintenanceConsumptionPerSecondMass = t.Number("MaintenanceConsumptionPerSecondMass"),
            StorageEnergy = t.Number("StorageEnergy"),
            StorageMass = t.Number("StorageMass"),
        };
    }

    /// <summary>
    /// The <c>Defense</c> section of a unit.
    /// </summary>
    public sealed record BlueprintUnitDefense : BlueprintTable
    {
        /// <summary>
        /// E.g. <c>Normal</c>, <c>Commander</c>, <c>Structure</c>, <c>Experimental</c>.
        /// </summary>
        public string? ArmorType { get; init; }

        /// <summary>
        /// The health the unit starts with.
        /// </summary>
        public double? Health { get; init; }

        /// <summary>
        /// The default maximum health; veterancy and enhancements can change it.
        /// </summary>
        public double? MaxHealth { get; init; }

        /// <summary>
        /// Health regenerated per second.
        /// </summary>
        public double? RegenRate { get; init; }

        /// <summary>
        /// The unit's shield, when it has one.
        /// </summary>
        public BlueprintUnitShield? Shield { get; init; }

        /// <summary>
        /// The threat the unit poses to air units, which the game generates from its anti-air weapons
        /// when it loads the blueprint.
        /// </summary>
        public double? AirThreatLevel { get; init; }

        /// <summary>
        /// The threat the unit poses through its economy score, which the game generates when it
        /// loads the blueprint.
        /// </summary>
        public double? EconomyThreatLevel { get; init; }

        /// <summary>
        /// The threat the unit poses to submarines, which the game generates from its anti-navy
        /// weapons when it loads the blueprint.
        /// </summary>
        public double? SubThreatLevel { get; init; }

        /// <summary>
        /// The threat the unit poses to surface units, which the game generates from its direct fire,
        /// indirect fire and bombs when it loads the blueprint.
        /// </summary>
        public double? SurfaceThreatLevel { get; init; }

        internal static BlueprintUnitDefense Read(LuaTableReader t) => new BlueprintUnitDefense
        {
            Raw = t.Table,
            ArmorType = t.String("ArmorType"),
            Health = t.Number("Health"),
            MaxHealth = t.Number("MaxHealth"),
            RegenRate = t.Number("RegenRate"),
            Shield = t.Section("Shield", BlueprintUnitShield.Read),
            AirThreatLevel = t.Number("AirThreatLevel"),
            EconomyThreatLevel = t.Number("EconomyThreatLevel"),
            SubThreatLevel = t.Number("SubThreatLevel"),
            SurfaceThreatLevel = t.Number("SurfaceThreatLevel"),
        };
    }

    /// <summary>
    /// The shield of a unit (<c>Defense.Shield</c>). Where the file leaves a value out, the game
    /// uses the default noted on the property.
    /// </summary>
    public sealed record BlueprintUnitShield : BlueprintTable
    {
        /// <summary>
        /// The shield's maximum health; the game uses 250 when absent.
        /// </summary>
        public double? ShieldMaxHealth { get; init; }

        /// <summary>
        /// The health the shield regenerates per second while it takes no damage; the game uses 1 when absent.
        /// </summary>
        public double? ShieldRegenRate { get; init; }

        /// <summary>
        /// Seconds after taking damage before the shield regenerates; the game uses 5 when absent.
        /// </summary>
        public double? ShieldRegenStartTime { get; init; }

        /// <summary>
        /// Seconds to come back up after collapsing; the game uses 10 when absent.
        /// </summary>
        public double? ShieldRechargeTime { get; init; }

        /// <summary>
        /// The diameter of a bubble shield, in ogrids; the game uses 10 when absent.
        /// </summary>
        public double? ShieldSize { get; init; }

        /// <summary>
        /// How far the shield sits above (or below, when negative) the unit's centre, in ogrids; the
        /// game uses -1 when absent.
        /// </summary>
        public double? ShieldVerticalOffset { get; init; }

        /// <summary>
        /// Seconds the shield takes to come back after switching off for lack of energy; the game uses
        /// 10 when absent.
        /// </summary>
        public double? ShieldEnergyDrainRechargeTime { get; init; }

        /// <summary>
        /// Whether the shield is a personal shield: it changes the owner's collision mesh instead of
        /// creating a shield entity.
        /// </summary>
        public bool? PersonalShield { get; init; }

        /// <summary>
        /// Whether the shield is a personal bubble around the unit.
        /// </summary>
        public bool? PersonalBubble { get; init; }

        /// <summary>
        /// Whether the shield only blocks weapons that artillery shields block.
        /// </summary>
        public bool? AntiArtilleryShield { get; init; }

        /// <summary>
        /// Whether the shield protects every unit attached to the owner, in a transport.
        /// </summary>
        public bool? TransportShield { get; init; }

        internal static BlueprintUnitShield Read(LuaTableReader t) => new BlueprintUnitShield
        {
            Raw = t.Table,
            ShieldMaxHealth = t.Number("ShieldMaxHealth"),
            ShieldRegenRate = t.Number("ShieldRegenRate"),
            ShieldRegenStartTime = t.Number("ShieldRegenStartTime"),
            ShieldRechargeTime = t.Number("ShieldRechargeTime"),
            ShieldSize = t.Number("ShieldSize"),
            ShieldVerticalOffset = t.Number("ShieldVerticalOffset"),
            ShieldEnergyDrainRechargeTime = t.Number("ShieldEnergyDrainRechargeTime"),
            PersonalShield = t.Bool("PersonalShield"),
            PersonalBubble = t.Bool("PersonalBubble"),
            AntiArtilleryShield = t.Bool("AntiArtilleryShield"),
            TransportShield = t.Bool("TransportShield"),
        };
    }

    /// <summary>
    /// The <c>Physics</c> section of a unit. Speeds are in ogrids per second, accelerations in
    /// ogrids per second squared.
    /// </summary>
    public sealed record BlueprintUnitPhysics : BlueprintTable
    {
        /// <summary>
        /// E.g. <c>RULEUMT_Land</c>, <c>RULEUMT_Air</c>, <c>RULEUMT_Amphibious</c>, <c>RULEUMT_None</c> (structures).
        /// </summary>
        public string? MotionType { get; init; }

        /// <summary>
        /// The alternate method of locomotion, in the same terms as <see cref="MotionType"/>.
        /// </summary>
        public string? AltMotionType { get; init; }

        /// <summary>
        /// The layers it can be built on, e.g. <c>LAYER_Land</c>.
        /// </summary>
        public IReadOnlySet<string> BuildOnLayerCaps { get; init; } = new HashSet<string>();

        /// <summary>
        /// The top speed.
        /// </summary>
        public double? MaxSpeed { get; init; }

        /// <summary>
        /// The top speed in reverse; the game uses <see cref="MaxSpeed"/> when absent.
        /// </summary>
        public double? MaxSpeedReverse { get; init; }

        /// <summary>
        /// The greatest acceleration.
        /// </summary>
        public double? MaxAcceleration { get; init; }

        /// <summary>
        /// The greatest braking acceleration.
        /// </summary>
        public double? MaxBrake { get; init; }

        /// <summary>
        /// How fast the unit turns, in degrees per second.
        /// </summary>
        public double? TurnRate { get; init; }

        /// <summary>
        /// The turn radius in world units, used when the next waypoint is further away than this and
        /// it turns faster than <see cref="TurnRate"/>; 0 disables it.
        /// </summary>
        public double? TurnRadius { get; init; }

        /// <summary>
        /// The preferred height above (or, when negative, below) the land or water surface, in ogrids.
        /// </summary>
        public double? Elevation { get; init; }

        /// <summary>
        /// How long the unit's fuel lasts, in seconds.
        /// </summary>
        public double? FuelUseTime { get; init; }

        /// <summary>
        /// How fast the unit refuels, in fuel per second.
        /// </summary>
        public double? FuelRechargeRate { get; init; }

        /// <summary>
        /// The speed multiplier on land for units whose script uses it, e.g. while a sniper bot reloads.
        /// </summary>
        public double? LandSpeedMultiplier { get; init; }

        /// <summary>
        /// The speed multiplier the unit gets when it enters the water layer.
        /// </summary>
        public double? WaterSpeedMultiplier { get; init; }

        /// <summary>
        /// The width of a structure's construction pad (its skirt), in ogrids.
        /// </summary>
        public double? SkirtSizeX { get; init; }

        /// <summary>
        /// The length of a structure's construction pad (its skirt), in ogrids.
        /// </summary>
        public double? SkirtSizeZ { get; init; }

        /// <summary>
        /// Where the skirt starts, from the footprint's corner (negative: it reaches beyond it).
        /// </summary>
        public double? SkirtOffsetX { get; init; }

        /// <summary>
        /// Where the skirt starts along z, from the footprint's corner (negative: it reaches beyond it).
        /// </summary>
        public double? SkirtOffsetZ { get; init; }

        /// <summary>
        /// How much the ground under the skirt may rise and fall for the structure to be built, in game
        /// units; the engine's default, 1, when absent.
        /// </summary>
        public double? MaxGroundVariation { get; init; }

        /// <summary>
        /// Whether the structure levels the ground under its skirt when built (then the edge around
        /// the skirt is what the engine checks for flatness).
        /// </summary>
        public bool? FlattenSkirt { get; init; }

        internal static BlueprintUnitPhysics Read(LuaTableReader t) => new BlueprintUnitPhysics
        {
            Raw = t.Table,
            MotionType = t.String("MotionType"),
            AltMotionType = t.String("AltMotionType"),
            BuildOnLayerCaps = t.Flags("BuildOnLayerCaps"),
            MaxSpeed = t.Number("MaxSpeed"),
            MaxSpeedReverse = t.Number("MaxSpeedReverse"),
            MaxAcceleration = t.Number("MaxAcceleration"),
            MaxBrake = t.Number("MaxBrake"),
            TurnRate = t.Number("TurnRate"),
            TurnRadius = t.Number("TurnRadius"),
            Elevation = t.Number("Elevation"),
            FuelUseTime = t.Number("FuelUseTime"),
            FuelRechargeRate = t.Number("FuelRechargeRate"),
            LandSpeedMultiplier = t.Number("LandSpeedMultiplier"),
            WaterSpeedMultiplier = t.Number("WaterSpeedMultiplier"),
            SkirtSizeX = t.Number("SkirtSizeX"),
            SkirtSizeZ = t.Number("SkirtSizeZ"),
            SkirtOffsetX = t.Number("SkirtOffsetX"),
            SkirtOffsetZ = t.Number("SkirtOffsetZ"),
            MaxGroundVariation = t.Number("MaxGroundVariation"),
            FlattenSkirt = t.Bool("FlattenSkirt"),
        };
    }

    /// <summary>
    /// The <c>Intel</c> section of a unit. Radii are in ogrids.
    /// </summary>
    public sealed record BlueprintUnitIntel : BlueprintTable
    {
        /// <summary>
        /// How far the unit sees above water and land; the game uses 10 when absent.
        /// </summary>
        public double? VisionRadius { get; init; }

        /// <summary>
        /// How far the unit sees underwater; the game uses 10 when absent.
        /// </summary>
        public double? WaterVisionRadius { get; init; }

        /// <summary>
        /// The radar coverage.
        /// </summary>
        public double? RadarRadius { get; init; }

        /// <summary>
        /// The sonar coverage.
        /// </summary>
        public double? SonarRadius { get; init; }

        /// <summary>
        /// The omni coverage.
        /// </summary>
        public double? OmniRadius { get; init; }

        /// <summary>
        /// The radius of the scrying vision of the Eye of Rhianne.
        /// </summary>
        public double? RemoteViewingRadius { get; init; }

        /// <summary>
        /// Whether the unit itself is hidden from radar.
        /// </summary>
        public bool? RadarStealth { get; init; }

        /// <summary>
        /// Whether the unit itself is hidden from sonar.
        /// </summary>
        public bool? SonarStealth { get; init; }

        /// <summary>
        /// Whether the unit itself is cloaked.
        /// </summary>
        public bool? Cloak { get; init; }

        /// <summary>
        /// The radius in which the unit hides other units from radar.
        /// </summary>
        public double? RadarStealthFieldRadius { get; init; }

        /// <summary>
        /// The radius in which the unit hides other units from sonar.
        /// </summary>
        public double? SonarStealthFieldRadius { get; init; }

        /// <summary>
        /// The radius in which the unit cloaks other units.
        /// </summary>
        public double? CloakFieldRadius { get; init; }

        /// <summary>
        /// The number of fake blips a jammer produces, at most 255.
        /// </summary>
        public double? JammerBlips { get; init; }

        /// <summary>
        /// The <c>JamRadius = { Min = ..., Max = ... }</c> range of a jammer: the lower bound of the
        /// distance in which it creates fake blips.
        /// </summary>
        public double? JamRadiusMin { get; init; }

        /// <summary>
        /// The upper bound of the distance in which a jammer creates fake blips.
        /// </summary>
        public double? JamRadiusMax { get; init; }

        internal static BlueprintUnitIntel Read(LuaTableReader t)
        {
            LuaTableReader jam = t.SectionOrEmpty("JamRadius", jam => jam);
            return new BlueprintUnitIntel
            {
                Raw = t.Table,
                VisionRadius = t.Number("VisionRadius"),
                WaterVisionRadius = t.Number("WaterVisionRadius"),
                RadarRadius = t.Number("RadarRadius"),
                SonarRadius = t.Number("SonarRadius"),
                OmniRadius = t.Number("OmniRadius"),
                RemoteViewingRadius = t.Number("RemoteViewingRadius"),
                RadarStealth = t.Bool("RadarStealth"),
                SonarStealth = t.Bool("SonarStealth"),
                Cloak = t.Bool("Cloak"),
                RadarStealthFieldRadius = t.Number("RadarStealthFieldRadius"),
                SonarStealthFieldRadius = t.Number("SonarStealthFieldRadius"),
                CloakFieldRadius = t.Number("CloakFieldRadius"),
                JammerBlips = t.Number("JammerBlips"),
                JamRadiusMin = jam.Number("Min"),
                JamRadiusMax = jam.Number("Max"),
            };
        }
    }

    /// <summary>
    /// The <c>Display</c> section of a unit.
    /// </summary>
    public sealed record BlueprintUnitDisplay : BlueprintTable
    {
        /// <summary>
        /// The abilities listed in the unit view, e.g. <c>&lt;LOC ability_radar&gt;Radar</c>.
        /// </summary>
        public IReadOnlyList<string> Abilities { get; init; } = [];

        /// <summary>
        /// The mesh written inline in the section.
        /// </summary>
        public BlueprintDisplayMesh? Mesh { get; init; }

        /// <summary>
        /// The mesh blueprint used to display the unit, e.g. <c>/units/uel0101/uel0101_mesh</c>.
        /// </summary>
        public string? MeshBlueprint { get; init; }

        /// <summary>
        /// The factor the mesh is scaled by. It changes only the picture: the hitbox
        /// (<see cref="BlueprintEntity.SizeX"/> and the others) has to follow.
        /// </summary>
        public double? UniformScale { get; init; }

        internal static BlueprintUnitDisplay Read(LuaTableReader t) => new BlueprintUnitDisplay
        {
            Raw = t.Table,
            Abilities = t.Strings("Abilities"),
            Mesh = t.Section("Mesh", BlueprintDisplayMesh.Read),
            MeshBlueprint = t.String("MeshBlueprint"),
            UniformScale = t.Number("UniformScale"),
        };
    }

    /// <summary>
    /// The <c>Air</c> section of a unit: how an aircraft flies. Speeds are in ogrids per second,
    /// distances in ogrids.
    /// </summary>
    public sealed record BlueprintUnitAir : BlueprintTable
    {
        /// <summary>
        /// Whether the unit can fly.
        /// </summary>
        public bool? CanFly { get; init; }

        /// <summary>
        /// Whether the unit uses wings for forward flight.
        /// </summary>
        public bool? Winged { get; init; }

        /// <summary>
        /// The maximum airspeed.
        /// </summary>
        public double? MaxAirspeed { get; init; }

        /// <summary>
        /// The minimum airspeed in combat.
        /// </summary>
        public double? MinAirspeed { get; init; }

        /// <summary>
        /// The regular turn speed.
        /// </summary>
        public double? TurnSpeed { get; init; }

        /// <summary>
        /// The maximum turn speed for special manoeuvres in combat.
        /// </summary>
        public double? CombatTurnSpeed { get; init; }

        /// <summary>
        /// The distance to the target at which the unit begins to engage it in an attack task.
        /// </summary>
        public double? EngageDistance { get; init; }

        /// <summary>
        /// The distance after which the unit breaks off before turning round for another attack run.
        /// </summary>
        public double? BreakOffDistance { get; init; }

        /// <summary>
        /// The distance from the target at which the unit starts turning to line up with it.
        /// </summary>
        public double? StartTurnDistance { get; init; }

        /// <summary>
        /// How high a transport stays when picking units up and dropping them off, in ogrids.
        /// </summary>
        public double? TransportHoverHeight { get; init; }

        internal static BlueprintUnitAir Read(LuaTableReader t) => new BlueprintUnitAir
        {
            Raw = t.Table,
            CanFly = t.Bool("CanFly"),
            Winged = t.Bool("Winged"),
            MaxAirspeed = t.Number("MaxAirspeed"),
            MinAirspeed = t.Number("MinAirspeed"),
            TurnSpeed = t.Number("TurnSpeed"),
            CombatTurnSpeed = t.Number("CombatTurnSpeed"),
            EngageDistance = t.Number("EngageDistance"),
            BreakOffDistance = t.Number("BreakOffDistance"),
            StartTurnDistance = t.Number("StartTurnDistance"),
            TransportHoverHeight = t.Number("TransportHoverHeight"),
        };
    }

    /// <summary>
    /// The <c>Transport</c> section of a unit.
    /// </summary>
    public sealed record BlueprintUnitTransport : BlueprintTable
    {
        /// <summary>
        /// How many slots the unit takes in a transport: 1 (small) to 4; the type of attach point a
        /// transport needs for it.
        /// </summary>
        public int? TransportClass { get; init; }

        /// <summary>
        /// The number of class 1 attach points the unit provides (note the name differs from the
        /// other classes).
        /// </summary>
        public int? Class1Capacity { get; init; }

        /// <summary>
        /// The number of class 2 attach points the unit provides.
        /// </summary>
        public int? Class2AttachSize { get; init; }

        /// <summary>
        /// The number of class 3 attach points the unit provides.
        /// </summary>
        public int? Class3AttachSize { get; init; }

        /// <summary>
        /// The number of internal storage slots, on top of the attach points.
        /// </summary>
        public int? StorageSlots { get; init; }

        /// <summary>
        /// The number of external docking slots for air staging platforms.
        /// </summary>
        public double? DockingSlots { get; init; }

        /// <summary>
        /// Whether the unit can only land on air staging platforms.
        /// </summary>
        public bool? AirClass { get; init; }

        /// <summary>
        /// Whether the unit can fire while it is in a transport.
        /// </summary>
        public bool? CanFireFromTransport { get; init; }

        /// <summary>
        /// The share of maximum health that attached units are repaired by per second; the game's
        /// annotation says it seems to have no effect.
        /// </summary>
        public double? RepairRate { get; init; }

        internal static BlueprintUnitTransport Read(LuaTableReader t) => new BlueprintUnitTransport
        {
            Raw = t.Table,
            TransportClass = t.Integer("TransportClass"),
            Class1Capacity = t.Integer("Class1Capacity"),
            Class2AttachSize = t.Integer("Class2AttachSize"),
            Class3AttachSize = t.Integer("Class3AttachSize"),
            StorageSlots = t.Integer("StorageSlots"),
            DockingSlots = t.Number("DockingSlots"),
            AirClass = t.Bool("AirClass"),
            CanFireFromTransport = t.Bool("CanFireFromTransport"),
            RepairRate = t.Number("RepairRate"),
        };
    }

    /// <summary>
    /// The kills a unit needs for each veterancy level, in the old kill-based system.
    /// </summary>
    public sealed record BlueprintUnitVeterancy : BlueprintTable
    {
        /// <summary>
        /// The kills needed for veteran level 1.
        /// </summary>
        public int? Level1 { get; init; }

        /// <summary>
        /// The kills needed for veteran level 2.
        /// </summary>
        public int? Level2 { get; init; }

        /// <summary>
        /// The kills needed for veteran level 3.
        /// </summary>
        public int? Level3 { get; init; }

        /// <summary>
        /// The kills needed for veteran level 4.
        /// </summary>
        public int? Level4 { get; init; }

        /// <summary>
        /// The kills needed for veteran level 5.
        /// </summary>
        public int? Level5 { get; init; }

        internal static BlueprintUnitVeterancy Read(LuaTableReader t) => new BlueprintUnitVeterancy
        {
            Raw = t.Table,
            Level1 = t.Integer("Level1"),
            Level2 = t.Integer("Level2"),
            Level3 = t.Integer("Level3"),
            Level4 = t.Integer("Level4"),
            Level5 = t.Integer("Level5"),
        };
    }

    /// <summary>
    /// The <c>Wreckage</c> section of a unit: the wreck it leaves behind.
    /// </summary>
    public sealed record BlueprintUnitWreckage : BlueprintTable
    {
        /// <summary>
        /// The prop blueprint of the wreck, e.g. <c>/props/DefaultWreckage/DefaultWreckage_prop.bp</c>.
        /// </summary>
        public string? Blueprint { get; init; }

        /// <summary>
        /// The share of the unit's mass cost left in the wreck.
        /// </summary>
        public double? MassMult { get; init; }

        /// <summary>
        /// The share of the unit's energy cost left in the wreck.
        /// </summary>
        public double? EnergyMult { get; init; }

        /// <summary>
        /// The wreck's health as a multiple of the unit's build time; it lets area damage hurt the wreck.
        /// </summary>
        public double? HealthMult { get; init; }

        /// <summary>
        /// The time to reclaim the wreck, as a multiple of the unit's build time.
        /// </summary>
        public double? ReclaimTimeMultiplier { get; init; }

        /// <summary>
        /// The layers on which a wreck is left, e.g. <c>Land</c>, <c>Seabed</c>.
        /// </summary>
        public IReadOnlySet<string> WreckageLayers { get; init; } = new HashSet<string>();

        internal static BlueprintUnitWreckage Read(LuaTableReader t) => new BlueprintUnitWreckage
        {
            Raw = t.Table,
            Blueprint = t.String("Blueprint"),
            MassMult = t.Number("MassMult"),
            EnergyMult = t.Number("EnergyMult"),
            HealthMult = t.Number("HealthMult"),
            ReclaimTimeMultiplier = t.Number("ReclaimTimeMultiplier"),
            WreckageLayers = t.Flags("WreckageLayers"),
        };
    }

    /// <summary>
    /// An enhancement of a unit, such as a commander's upgrade (an entry of its <c>Enhancements</c>
    /// table). The <c>New...</c> fields are the values the unit has once the enhancement is installed.
    /// </summary>
    public sealed record BlueprintUnitEnhancement : BlueprintTable
    {
        /// <summary>
        /// The display name, e.g. <c>&lt;LOC enhancements_0037&gt;Tech 2 Engineering Suite</c>.
        /// </summary>
        public string? Name { get; init; }

        /// <summary>
        /// The name of the icon shown for the enhancement.
        /// </summary>
        public string? Icon { get; init; }

        /// <summary>
        /// <c>Back</c>, <c>LCH</c> (left arm) or <c>RCH</c> (right arm).
        /// </summary>
        public string? Slot { get; init; }

        /// <summary>
        /// The enhancement that has to be installed first.
        /// </summary>
        public string? Prerequisite { get; init; }

        /// <summary>
        /// The enhancements this one removes; set on the "...Remove" entries.
        /// </summary>
        public IReadOnlyList<string> RemoveEnhancements { get; init; } = [];

        /// <summary>
        /// The energy it costs to build the enhancement.
        /// </summary>
        public double? BuildCostEnergy { get; init; }

        /// <summary>
        /// The mass it costs to build the enhancement.
        /// </summary>
        public double? BuildCostMass { get; init; }

        /// <summary>
        /// The time it takes to build the enhancement, in build-power seconds.
        /// </summary>
        public double? BuildTime { get; init; }

        /// <summary>
        /// Categories added to what the unit can build, e.g. <c>BUILTBYTIER2COMMANDER UEF</c>.
        /// </summary>
        public string? BuildableCategoryAdds { get; init; }

        /// <summary>
        /// The unit's new health.
        /// </summary>
        public double? NewHealth { get; init; }

        /// <summary>
        /// The unit's new health regeneration, per second.
        /// </summary>
        public double? NewRegenRate { get; init; }

        /// <summary>
        /// The unit's new build power.
        /// </summary>
        public double? NewBuildRate { get; init; }

        /// <summary>
        /// The new maximum range of the unit's weapon, in ogrids.
        /// </summary>
        public double? NewMaxRadius { get; init; }

        /// <summary>
        /// The new rate of fire of the unit's weapon, in shots per second.
        /// </summary>
        public double? NewRateOfFire { get; init; }

        /// <summary>
        /// The new damage radius of the unit's weapon, in ogrids.
        /// </summary>
        public double? NewDamageRadius { get; init; }

        /// <summary>
        /// The unit's new vision radius, in ogrids.
        /// </summary>
        public double? NewVisionRadius { get; init; }

        /// <summary>
        /// The unit's new omni radius, in ogrids.
        /// </summary>
        public double? NewOmniRadius { get; init; }

        /// <summary>
        /// The energy the enhancement produces per second.
        /// </summary>
        public double? ProductionPerSecondEnergy { get; init; }

        /// <summary>
        /// The mass the enhancement produces per second.
        /// </summary>
        public double? ProductionPerSecondMass { get; init; }

        /// <summary>
        /// The energy the enhancement consumes per second to stay active.
        /// </summary>
        public double? MaintenanceConsumptionPerSecondEnergy { get; init; }

        /// <summary>
        /// The maximum health of the shield the enhancement adds; see <see cref="BlueprintUnitShield.ShieldMaxHealth"/>.
        /// </summary>
        public double? ShieldMaxHealth { get; init; }

        /// <summary>
        /// The size of the shield the enhancement adds; see <see cref="BlueprintUnitShield.ShieldSize"/>.
        /// </summary>
        public double? ShieldSize { get; init; }

        /// <summary>
        /// The regeneration of the shield the enhancement adds; see <see cref="BlueprintUnitShield.ShieldRegenRate"/>.
        /// </summary>
        public double? ShieldRegenRate { get; init; }

        /// <summary>
        /// The recharge time of the shield the enhancement adds; see <see cref="BlueprintUnitShield.ShieldRechargeTime"/>.
        /// </summary>
        public double? ShieldRechargeTime { get; init; }

        internal static BlueprintUnitEnhancement Read(LuaTableReader t) => new BlueprintUnitEnhancement
        {
            Raw = t.Table,
            Name = t.String("Name"),
            Icon = t.String("Icon"),
            Slot = t.String("Slot"),
            Prerequisite = t.String("Prerequisite"),
            RemoveEnhancements = t.Strings("RemoveEnhancements"),
            BuildCostEnergy = t.Number("BuildCostEnergy"),
            BuildCostMass = t.Number("BuildCostMass"),
            BuildTime = t.Number("BuildTime"),
            BuildableCategoryAdds = t.String("BuildableCategoryAdds"),
            NewHealth = t.Number("NewHealth"),
            NewRegenRate = t.Number("NewRegenRate"),
            NewBuildRate = t.Number("NewBuildRate"),
            NewMaxRadius = t.Number("NewMaxRadius"),
            NewRateOfFire = t.Number("NewRateOfFire"),
            NewDamageRadius = t.Number("NewDamageRadius"),
            NewVisionRadius = t.Number("NewVisionRadius"),
            NewOmniRadius = t.Number("NewOmniRadius"),
            ProductionPerSecondEnergy = t.Number("ProductionPerSecondEnergy"),
            ProductionPerSecondMass = t.Number("ProductionPerSecondMass"),
            MaintenanceConsumptionPerSecondEnergy = t.Number("MaintenanceConsumptionPerSecondEnergy"),
            ShieldMaxHealth = t.Number("ShieldMaxHealth"),
            ShieldSize = t.Number("ShieldSize"),
            ShieldRegenRate = t.Number("ShieldRegenRate"),
            ShieldRechargeTime = t.Number("ShieldRechargeTime"),
        };
    }
}
