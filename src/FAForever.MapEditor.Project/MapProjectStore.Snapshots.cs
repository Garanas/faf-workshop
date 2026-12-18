using System.Collections.Immutable;
using FAForever.MapEditor.Project.Files.InMemory;
using FAForever.MapEditor.Project.Files.Serialized;

namespace FAForever.MapEditor.Project
{
    // The map's snapshots (user story V-6): an optional file of the project, never exported.
    public static partial class MapProjectStore
    {
        /// <summary>
        /// Writes <c>snapshots/snapshots.json</c>; a map without snapshots gets no such file, and the folder goes with it.
        /// </summary>
        private static void SaveSnapshots(MapDocument document, string folder)
        {
            string file = Path.Combine(folder, MapProjectLayout.SnapshotsFile);
            if (document.Snapshots.IsEmpty)
            {
                string directory = Path.Combine(folder, MapProjectLayout.SnapshotsFolder);
                if (Directory.Exists(directory))
                {
                    File.Delete(file);
                    if (!Directory.EnumerateFileSystemEntries(directory).Any())
                    {
                        Directory.Delete(directory);
                    }
                }
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            ProjectJson.Write(file, ToDto(document.Snapshots));
        }

        /// <exception cref="MapProjectException">The file does not read.</exception>
        private static MapDocument WithSnapshots(MapDocument document, string folder)
        {
            string file = Path.Combine(folder, MapProjectLayout.SnapshotsFile);
            return File.Exists(file) ? document with { Snapshots = ToModel(ProjectJson.Read<SnapshotsFileDto>(file), file) } : document;
        }

        /// <summary>
        /// The document with its snapshots read again after the file changed or went; a file that holds
        /// what the document has changes nothing, so the editor's own saves are no edits.
        /// </summary>
        private static MapDocument ReloadSnapshots(MapDocument document, string folder)
        {
            string file = Path.Combine(folder, MapProjectLayout.SnapshotsFile);
            if (!File.Exists(file))
            {
                return document.Snapshots.IsEmpty ? document : document with { Snapshots = [] };
            }
            return ReloadJson(document, file, ToDto(document.Snapshots), (d, dto) => d with { Snapshots = ToModel(dto, file) });
        }

        private static SnapshotsFileDto ToDto(ImmutableArray<Snapshot> snapshots) => new SnapshotsFileDto
        {
            Snapshots = [.. snapshots.Select(snapshot => new SnapshotDto
            {
                Id = snapshot.Id,
                Name = snapshot.Name,
                X = snapshot.X,
                Z = snapshot.Z,
                Distance = snapshot.Distance,
                Yaw = snapshot.Yaw,
                Pitch = snapshot.Pitch,
                FieldOfView = snapshot.FieldOfView,
                Frame = SnapshotFrames.Text(snapshot.Frame),
                Portrait = snapshot.Portrait,
            })],
        };

        /// <exception cref="MapProjectException">Two snapshots have one id, or a frame is none of the known ones.</exception>
        private static ImmutableArray<Snapshot> ToModel(SnapshotsFileDto dto, string file)
        {
            HashSet<int> ids = [];
            ImmutableArray<Snapshot>.Builder snapshots = ImmutableArray.CreateBuilder<Snapshot>(dto.Snapshots.Count);
            foreach (SnapshotDto snapshot in dto.Snapshots)
            {
                if (!ids.Add(snapshot.Id))
                {
                    throw new MapProjectException($"{file}: two snapshots have the id {snapshot.Id}");
                }
                if (!SnapshotFrames.TryParse(snapshot.Frame, out SnapshotFrame frame))
                {
                    throw new MapProjectException($"{file}: the snapshot {snapshot.Name} has the frame \"{snapshot.Frame}\", which is none of 3:2, 4:3, 16:9, 2:1, 1:1 and A");
                }
                snapshots.Add(new Snapshot
                {
                    Id = snapshot.Id,
                    Name = snapshot.Name,
                    X = snapshot.X,
                    Z = snapshot.Z,
                    Distance = snapshot.Distance,
                    Yaw = snapshot.Yaw,
                    Pitch = snapshot.Pitch,
                    FieldOfView = snapshot.FieldOfView,
                    Frame = frame,
                    Portrait = snapshot.Portrait,
                }.Clamped());
            }
            return snapshots.MoveToImmutable();
        }
    }
}
