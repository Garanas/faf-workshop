using System.Numerics;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Rendering;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// The camera of the model probe (<see cref="ModelProbeCamera"/>): the 3D view's model program must see a model
    /// where <see cref="MeshPreview.Render"/> puts it, so the two pictures can be compared pixel by pixel.
    /// </summary>
    [TestClass]
    public sealed class ModelProbeTest
    {
        private static Vector3 Project(Matrix4x4 matrix, Vector3 position) => Vector3.Transform(position, matrix);

        [TestMethod]
        [DataRow(-35f, 30f)]
        [DataRow(0f, 0f)]
        [DataRow(120f, 70f)]
        public void PutsTheBoxWhereMeshPreviewFramesIt(float yaw, float pitch)
        {
            Vector3[] corners = [new Vector3(-2, 0, -1), new Vector3(4, 3, 2), new Vector3(0, 1, 0.5f)];
            PreviewView view = MeshPreview.ViewOf(corners, yaw, pitch)!;
            float near = corners.Min(corner => Vector3.Dot(corner, view.ToCamera));
            float far = corners.Max(corner => Vector3.Dot(corner, view.ToCamera));

            Matrix4x4 matrix = ModelProbeCamera.ViewProjection(view, (near, far));

            // the middle of the framed box lands in the middle of the picture
            Vector3 middle = view.Right * view.MiddleX + view.Up * view.MiddleY;
            Vector3 centre = Project(matrix, middle);
            Assert.AreEqual(0, centre.X, 1e-4);
            Assert.AreEqual(0, centre.Y, 1e-4);
            // the longer side fills the picture less the margins on both sides
            float half = 1 - 2 * PreviewView.Margin;
            Vector3 edge = Project(matrix, middle + view.Right * (view.Extent / 2));
            Assert.AreEqual(half, edge.X, 1e-4);
            // nearer to the camera is a smaller depth, and all depths lie within the clip volume
            Vector3 nearest = corners.OrderByDescending(corner => Vector3.Dot(corner, view.ToCamera)).First();
            Vector3 farthest = corners.OrderBy(corner => Vector3.Dot(corner, view.ToCamera)).First();
            Assert.IsTrue(Project(matrix, nearest).Z < Project(matrix, farthest).Z);
            Assert.IsTrue(corners.All(corner => Math.Abs(Project(matrix, corner).Z) <= 1));
        }
    }
}
