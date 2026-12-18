using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FAForever.MapEditor.Project.Editing;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Workspaces;

namespace FAForever.MapEditor.Project.Checks
{
    /// <summary>
    /// What an army's spawn has nearest to it in reclaim (<see cref="ReclaimChecks.PerArmy"/>).
    /// </summary>
    /// <param name="Spawn">The army's start marker.</param>
    /// <param name="Mass">The props' reclaim mass, added up.</param>
    /// <param name="Energy">The props' reclaim energy, added up.</param>
    /// <param name="Props">How many props lie nearer to this spawn than to any other.</param>
    public sealed record ArmyReclaim(Spawn Spawn, double Mass, double Energy, int Props);

    /// <summary>
    /// Whether the armies' spawns have about the same reclaim around them (user stories P-5,
    /// F-14): the check <c>uneven-reclaim</c>.
    /// </summary>
    public static class ReclaimChecks
    {
        /// <summary>The id of the check, as the Problems tab and automation name it.</summary>
        public const string Id = "uneven-reclaim";

        /// <summary>
        /// How far an army's mass may be from the average of the armies before the check warns, as
        /// a fraction of the average.
        /// </summary>
        public const double Tolerance = 0.25;

        /// <summary>
        /// A difference from the average of less mass than this is no matter, however large as a
        /// fraction: a few rocks more or less.
        /// </summary>
        public const double LeastDifference = 50;

        /// <summary>
        /// The check for the Problems tab: warns for an army whose mass is too far from the average
        /// (<see cref="Uneven"/>); nothing without an asset catalogue.
        /// </summary>
        public static readonly IProblemCheck Check = new ProblemCheck(Id, "Uneven reclaim between armies", context =>
            context.Catalog is AssetCatalog catalog ? Uneven(PerArmy(context.Document, catalog)) : []);

        private sealed record Counted(ImmutableArray<Spawn> Spawns, AssetCatalog Catalog, IReadOnlyList<ArmyReclaim> Armies);

        // Keyed by the array behind the document's props, which a step that leaves the props alone keeps.
        private static readonly ConditionalWeakTable<Prop[], Counted> Cache = [];

        /// <summary>
        /// The reclaim of the props each spawn is nearest to, in the order of the spawns: every prop
        /// counts for one spawn only (the nearest, the first of two equally near), by its
        /// blueprint's values in the catalogue (a blueprint it lacks counts as 0). Counted once per
        /// props, spawns and catalogue, so a step of editing that changes none costs nothing.
        /// </summary>
        public static IReadOnlyList<ArmyReclaim> PerArmy(MapDocument document, AssetCatalog catalog)
        {
            ImmutableArray<Spawn> spawns = document.Markers.Spawns;
            if (spawns.IsEmpty)
            {
                return [];
            }
            Prop[]? key = ImmutableCollectionsMarshal.AsArray(document.Props);
            if (key is not null && Cache.TryGetValue(key, out Counted? counted)
                && ReferenceEquals(counted.Catalog, catalog) && counted.Spawns == spawns)
            {
                return counted.Armies;
            }
            IReadOnlyList<ArmyReclaim> armies = Count(spawns, document.Props, catalog);
            if (key is not null)
            {
                Cache.AddOrUpdate(key, new Counted(spawns, catalog, armies));
            }
            return armies;
        }

        private static IReadOnlyList<ArmyReclaim> Count(ImmutableArray<Spawn> spawns, ImmutableArray<Prop> props, AssetCatalog catalog)
        {
            Vector2[] places = [.. spawns.Select(spawn => new Vector2(spawn.Position.X, spawn.Position.Z))];
            double[] mass = new double[places.Length];
            double[] energy = new double[places.Length];
            int[] counts = new int[places.Length];
            Dictionary<string, AssetEntry?> entries = new Dictionary<string, AssetEntry?>(StringComparer.Ordinal);
            foreach (Prop prop in props)
            {
                if (!entries.TryGetValue(prop.Blueprint, out AssetEntry? entry))
                {
                    entry = catalog.Find(prop.Blueprint) is { Kind: AssetKind.Prop } found ? found : null;
                    entries[prop.Blueprint] = entry;
                }
                Vector2 at = new Vector2(prop.Position.X, prop.Position.Z);
                int nearest = 0;
                float distance = float.MaxValue;
                for (int i = 0; i < places.Length; i++)
                {
                    float d = Vector2.DistanceSquared(places[i], at);
                    if (d < distance)
                    {
                        nearest = i;
                        distance = d;
                    }
                }
                mass[nearest] += entry?.ReclaimMass ?? 0;
                energy[nearest] += entry?.ReclaimEnergy ?? 0;
                counts[nearest]++;
            }
            return [.. spawns.Select((spawn, i) => new ArmyReclaim(spawn, mass[i], energy[i], counts[i]))];
        }

        /// <summary>
        /// A warning for each army whose mass is more than <paramref name="tolerance"/> (a fraction
        /// of the average) away from the average of the armies and at least
        /// <paramref name="leastDifference"/> mass away. Nothing for fewer than two armies or when
        /// the average is 0.
        /// </summary>
        public static IEnumerable<Problem> Uneven(IReadOnlyList<ArmyReclaim> armies, double tolerance = Tolerance, double leastDifference = LeastDifference)
        {
            if (armies.Count < 2)
            {
                yield break;
            }
            double average = armies.Average(army => army.Mass);
            if (average <= 0)
            {
                yield break;
            }
            foreach (ArmyReclaim army in armies)
            {
                double off = (army.Mass - average) / average;
                if (Math.Abs(off) <= tolerance || Math.Abs(army.Mass - average) < leastDifference)
                {
                    continue;
                }
                yield return new Problem(Id, ProblemSeverity.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"{army.Spawn.Army} has {Math.Floor(army.Mass):0} mass of reclaim nearest to it, {Math.Floor(Math.Abs(off) * 100):0}% {(off > 0 ? "above" : "below")} the average of {Math.Floor(average):0}"),
                    ObjectRef.Marker(army.Spawn.Id));
            }
        }
    }
}
