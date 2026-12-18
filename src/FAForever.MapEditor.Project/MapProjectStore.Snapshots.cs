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
            if (document.Snapshots.IsEmpty && document.PreviewPage is null)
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
            ProjectJson.Write(file, ToDto(document));
        }

        /// <exception cref="MapProjectException">The file does not read.</exception>
        private static MapDocument WithSnapshots(MapDocument document, string folder)
        {
            string file = Path.Combine(folder, MapProjectLayout.SnapshotsFile);
            if (!File.Exists(file))
            {
                return document;
            }
            SnapshotsFileDto dto = ProjectJson.Read<SnapshotsFileDto>(file);
            return document with { Snapshots = ToModel(dto, file), PreviewPage = ChoicesOf(dto.PreviewPage) };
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
                return document.Snapshots.IsEmpty && document.PreviewPage is null
                    ? document
                    : document with { Snapshots = [], PreviewPage = null };
            }
            return ReloadJson(document, file, ToDto(document),
                (d, dto) => d with { Snapshots = ToModel(dto, file), PreviewPage = ChoicesOf(dto.PreviewPage) });
        }

        private static readonly (PreviewLayers Layer, string Name)[] LayerNames =
        [
            (PreviewLayers.Water, "water"),
            (PreviewLayers.Decals, "decals"),
            (PreviewLayers.MapWideDecals, "mapWideDecals"),
            (PreviewLayers.Props, "props"),
            (PreviewLayers.UnitsAndWrecks, "unitsAndWrecks"),
            (PreviewLayers.Sky, "sky"),
        ];

        private static PreviewPageChoicesDto? ToDto(PreviewPageChoices? choices) => choices is null ? null : new PreviewPageChoicesDto
        {
            Folder = choices.Folder,
            Snapshots = choices.Snapshots is { } ids ? [.. ids] : null,
            Include = choices.Include == PreviewLayers.All
                ? null
                : [.. LayerNames.Where(l => choices.Include.HasFlag(l.Layer)).Select(l => l.Name)],
            Background = choices.Background == PreviewBackground.Transparent ? "transparent" : null,
            MaxSize = choices.MaxSize == PreviewPageChoices.DefaultMaxSize ? null : choices.MaxSize,
        };

        /// <summary>
        /// The choices a file holds; a size that is none of the four goes back to the default and a layer that
        /// is not known is ignored.
        /// </summary>
        private static PreviewPageChoices? ChoicesOf(PreviewPageChoicesDto? dto)
        {
            if (dto is null)
            {
                return null;
            }
            PreviewLayers include = dto.Include is null
                ? PreviewLayers.All
                : LayerNames
                    .Where(l => dto.Include.Contains(l.Name, StringComparer.OrdinalIgnoreCase))
                    .Aggregate(PreviewLayers.None, (all, l) => all | l.Layer);
            return new PreviewPageChoices
            {
                Folder = dto.Folder,
                Snapshots = dto.Snapshots is null ? null : [.. dto.Snapshots],
                Include = include,
                Background = string.Equals(dto.Background, "transparent", StringComparison.OrdinalIgnoreCase)
                    ? PreviewBackground.Transparent
                    : PreviewBackground.Sky,
                MaxSize = dto.MaxSize is int size && PreviewPageChoices.MaxSizes.Contains(size) ? size : PreviewPageChoices.DefaultMaxSize,
            };
        }

        private static SnapshotsFileDto ToDto(MapDocument document) => new SnapshotsFileDto
        {
            PreviewPage = ToDto(document.PreviewPage),
            Snapshots = [.. document.Snapshots.Select(snapshot => new SnapshotDto
            {
                Id = snapshot.Id,
                Name = snapshot.Name,
                // places to a hundredth of an ogrid and angles to a tenth of a degree: what a drag leaves over
                // in a double (676.3858642578125) is noise in the file, and no picture differs by it
                X = Math.Round(snapshot.X, 2),
                Z = Math.Round(snapshot.Z, 2),
                Distance = Math.Round(snapshot.Distance, 2),
                Yaw = Math.Round(snapshot.Yaw, 1),
                Pitch = Math.Round(snapshot.Pitch, 1),
                FieldOfView = Math.Round(snapshot.FieldOfView, 1),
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
