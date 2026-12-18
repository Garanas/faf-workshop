using System.Numerics;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.Project.Editing
{
    /// <summary>
    /// Where a snapshot's camera is and what it sees of the ground (user story V-6), worked out from
    /// its state with the formulas of the 3D view's camera (<c>EditorCamera</c>), so that a view drawn
    /// from here is the picture the snapshot takes. The ground is taken flat at the pivot's height.
    /// </summary>
    public static class SnapshotGeometry
    {
        /// <summary>
        /// A corner of the picture above the horizon is cut off at this many times the camera's distance.
        /// </summary>
        public const double ReachFactor = 4;

        /// <summary>
        /// The direction the camera looks: down by the pitch and across the ground against the yaw
        /// (yaw 0 looks towards smaller z).
        /// </summary>
        public static Vector3 Forward(Snapshot snapshot)
        {
            (double sinYaw, double cosYaw) = Math.SinCos(snapshot.Yaw * Math.PI / 180);
            (double sinPitch, double cosPitch) = Math.SinCos(snapshot.Pitch * Math.PI / 180);
            return Vector3.Normalize(new Vector3((float)(-sinYaw * cosPitch), (float)-sinPitch, (float)(-cosYaw * cosPitch)));
        }

        /// <summary>
        /// The camera's place: behind and above the pivot, <see cref="Snapshot.Distance"/> away.
        /// </summary>
        /// <param name="groundHeight">The height of the ground at the pivot.</param>
        public static Vector3 Eye(Snapshot snapshot, float groundHeight) =>
            new Vector3((float)snapshot.X, groundHeight, (float)snapshot.Z) - Forward(snapshot) * (float)snapshot.Distance;

        /// <summary>
        /// The direction of the ray through a point of the picture: <paramref name="x"/> from -1 (left) to 1
        /// (right) and <paramref name="y"/> from -1 (bottom) to 1 (top), the picture as wide as the
        /// snapshot's <see cref="Snapshot.Aspect"/> says.
        /// </summary>
        public static Vector3 Ray(Snapshot snapshot, float x, float y)
        {
            Vector3 forward = Forward(snapshot);
            (double sinYaw, double cosYaw) = Math.SinCos(snapshot.Yaw * Math.PI / 180);
            // straight down the screen's up is the direction the yaw faces, as the view has it
            Vector3 up = snapshot.Pitch > 89.9 ? new Vector3((float)-sinYaw, 0, (float)-cosYaw) : Vector3.UnitY;
            Vector3 right = Vector3.Normalize(Vector3.Cross(forward, up));
            Vector3 above = Vector3.Cross(right, forward);
            float half = (float)Math.Tan(snapshot.FieldOfView * Math.PI / 360);
            return Vector3.Normalize(forward + right * (x * half * (float)snapshot.Aspect) + above * (y * half));
        }

        /// <summary>
        /// The ground under the picture's corners (x, z), top left, top right, bottom right, bottom
        /// left, on the plane at <paramref name="groundHeight"/>; a corner above the horizon is cut off
        /// at <see cref="ReachFactor"/> times the distance.
        /// </summary>
        public static Vector2[] Footprint(Snapshot snapshot, float groundHeight)
        {
            Vector3 eye = Eye(snapshot, groundHeight);
            float reach = (float)(snapshot.Distance * ReachFactor);
            (float X, float Y)[] corners = [(-1, 1), (1, 1), (1, -1), (-1, -1)];
            return [.. corners.Select(corner =>
            {
                Vector3 ray = Ray(snapshot, corner.X, corner.Y);
                float t = ray.Y < -1e-4f ? Math.Min((eye.Y - groundHeight) / -ray.Y, reach) : reach;
                Vector3 place = eye + ray * t;
                return new Vector2(place.X, place.Z);
            })];
        }
    }
}
