
namespace FAForever.FileFormats.Blueprints
{
    /// <summary>
    /// The faction indices as the lobby stores them in the replay header; the FAF API uses
    /// the same numbering. 5 is the lobby's "random" slot; civilian armies carry it too.
    /// </summary>
    public enum Faction
    {
        /// <summary>The United Earth Federation.</summary>
        Uef = 1,

        /// <summary>The Aeon Illuminate.</summary>
        Aeon = 2,

        /// <summary>The Cybran Nation.</summary>
        Cybran = 3,

        /// <summary>The Seraphim.</summary>
        Seraphim = 4,

        /// <summary>The lobby's random slot.</summary>
        Random = 5,
    }

    /// <summary>
    /// Extension methods for <see cref="Faction"/>.
    /// </summary>
    public static class FactionExtensions
    {
        /// <summary>
        /// The name shown to players: <c>UEF</c>, <c>Aeon</c>, <c>Cybran</c>, <c>Seraphim</c> or
        /// <c>Random</c>; the number as text for a value outside the enum.
        /// </summary>
        public static string DisplayName(this Faction faction) => faction switch
        {
            Faction.Uef => "UEF",
            Faction.Aeon => "Aeon",
            Faction.Cybran => "Cybran",
            Faction.Seraphim => "Seraphim",
            Faction.Random => "Random",
            _ => faction.ToString(),
        };
    }
}
