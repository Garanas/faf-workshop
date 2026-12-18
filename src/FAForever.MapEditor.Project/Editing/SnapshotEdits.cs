using System.Collections.Immutable;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.Project.Editing
{
    /// <summary>
    /// Edits of the map's snapshots (user story V-6), each a function from one version of the document
    /// to the next for <see cref="EditSession.Edit"/> or <see cref="EditTransaction.Apply"/>. A snapshot
    /// is named by its id. Snapshots are not part of the map: symmetry never mirrors them and the
    /// export never holds them.
    /// </summary>
    public static class SnapshotEdits
    {
        /// <summary>
        /// The snapshot with that id, or null.
        /// </summary>
        public static Snapshot? FindSnapshot(this MapDocument document, int id) =>
            document.Snapshots.FirstOrDefault(snapshot => snapshot.Id == id);

        /// <summary>
        /// The name for a new snapshot: <c>Snapshot n</c>, with the least n no snapshot is called.
        /// </summary>
        public static string FreeSnapshotName(this MapDocument document)
        {
            for (int number = document.Snapshots.Length + 1; ; number++)
            {
                string name = $"Snapshot {number}";
                if (!document.Snapshots.Any(snapshot => snapshot.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    return name;
                }
            }
        }

        /// <summary>
        /// Adds a snapshot at the end of the list with the next free id (whatever id it came with), its
        /// values kept in their ranges, named <see cref="FreeSnapshotName"/> when it has no name.
        /// </summary>
        /// <param name="added">The snapshot as added.</param>
        public static MapDocument AddSnapshot(this MapDocument document, Snapshot snapshot, out Snapshot added)
        {
            added = (snapshot with
            {
                Id = document.NextSnapshotId(),
                Name = string.IsNullOrWhiteSpace(snapshot.Name) ? document.FreeSnapshotName() : snapshot.Name.Trim(),
            }).Clamped();
            return document with { Snapshots = document.Snapshots.Add(added) };
        }

        /// <summary>
        /// Changes a snapshot; the result is kept in its ranges.
        /// </summary>
        /// <exception cref="KeyNotFoundException">No snapshot has the id.</exception>
        public static MapDocument UpdateSnapshot(this MapDocument document, int id, Func<Snapshot, Snapshot> update)
        {
            int index = IndexOf(document, id);
            return document with { Snapshots = document.Snapshots.SetItem(index, (update(document.Snapshots[index]) with { Id = id }).Clamped()) };
        }

        /// <exception cref="KeyNotFoundException">No snapshot has the id.</exception>
        public static MapDocument RemoveSnapshot(this MapDocument document, int id)
        {
            int index = IndexOf(document, id);
            return document with { Snapshots = document.Snapshots.RemoveAt(index) };
        }

        private static int IndexOf(MapDocument document, int id)
        {
            for (int index = 0; index < document.Snapshots.Length; index++)
            {
                if (document.Snapshots[index].Id == id)
                {
                    return index;
                }
            }
            throw new KeyNotFoundException($"No snapshot has the id {id}");
        }

        /// <summary>
        /// Removes the snapshots with these ids; ids no snapshot has are ignored.
        /// </summary>
        public static MapDocument RemoveSnapshots(this MapDocument document, IReadOnlySet<int> ids) =>
            document with { Snapshots = [.. document.Snapshots.Where(snapshot => !ids.Contains(snapshot.Id))] };

        /// <summary>
        /// Moves the pivots of these snapshots over the ground by (<paramref name="dx"/>, <paramref name="dz"/>) ogrids.
        /// </summary>
        public static MapDocument MoveSnapshots(this MapDocument document, IReadOnlySet<int> ids, double dx, double dz) =>
            document with
            {
                Snapshots = [.. document.Snapshots.Select(snapshot => ids.Contains(snapshot.Id) ? snapshot with { X = snapshot.X + dx, Z = snapshot.Z + dz } : snapshot)],
            };

        /// <summary>
        /// Turns the snapshots about the ground point (<paramref name="aboutX"/>, <paramref name="aboutZ"/>) by
        /// <paramref name="radians"/>, clockwise in the top view as <see cref="ObjectEdits.RotateObjectsAbout"/>
        /// turns things: the heading grows by the angle and the pivot goes round the point. About a
        /// snapshot's own pivot the pivot stays.
        /// </summary>
        public static MapDocument TurnSnapshots(this MapDocument document, IReadOnlySet<int> ids, double aboutX, double aboutZ, double radians)
        {
            (double sin, double cos) = Math.SinCos(radians);
            return document with
            {
                Snapshots = [.. document.Snapshots.Select(snapshot =>
                {
                    if (!ids.Contains(snapshot.Id))
                    {
                        return snapshot;
                    }
                    double dx = snapshot.X - aboutX;
                    double dz = snapshot.Z - aboutZ;
                    return (snapshot with
                    {
                        X = aboutX + dx * cos - dz * sin,
                        Z = aboutZ + dx * sin + dz * cos,
                        Yaw = snapshot.Yaw - radians * 180 / Math.PI,
                    }).Clamped();
                })],
            };
        }

        /// <summary>
        /// Moves the snapshots with the map when it is resized: its old corner lies (<paramref name="dx"/>,
        /// <paramref name="dz"/>) ogrids from the new one.
        /// </summary>
        public static ImmutableArray<Snapshot> Moved(ImmutableArray<Snapshot> snapshots, double dx, double dz) =>
            [.. snapshots.Select(snapshot => snapshot with { X = snapshot.X + dx, Z = snapshot.Z + dz })];
    }
}
