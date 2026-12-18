using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using FAForever.FileFormats.Mesh;
using FAForever.MapEditor.App.Controls;
using FAForever.MapEditor.App.Rendering;
using FAForever.MapEditor.Project.Files.InMemory;

namespace FAForever.MapEditor.App.Automation;

/// <summary>
/// <c>3d.probe {blueprint, army?, yaw?, pitch?, size?, lod?, path}</c>: one model drawn alone with the 3D view's
/// model program, in <see cref="MeshPreview"/>'s camera, light and gradient environment cube, written as a PNG
/// (transparent background, no overlays). The answer names what was drawn (the level, its files, shader and
/// alpha test), so <c>faf-map dev compare-probe</c> can draw the same level with <see cref="MeshPreview"/>.
/// </summary>
public sealed partial class AutomationServer
{
    // the colour MeshPreview draws team colours with when no army is asked for
    private static readonly Vector3 DefaultTeamColour = new MeshPreviewOptions().TeamColour;

    private async Task ProbeModelAsync(JsonObject arguments, JsonObject result)
    {
        if (!model.Shows3DView)
        {
            throw new ArgumentException("The 3D view draws only while it shows: tab name=3d first");
        }
        MapDocument document = model.ShownDocument ?? throw new InvalidOperationException("No map is open");
        string blueprint = Text(arguments, "blueprint");
        string path = Text(arguments, "path");
        Vector3 colour = DefaultTeamColour;
        if (arguments["army"]?.GetValue<string>() is string army)
        {
            uint argb = ViewModels.ArmyColours.Of(document, army);
            colour = new Vector3((argb >> 16 & 0xFF) / 255f, (argb >> 8 & 0xFF) / 255f, (argb & 0xFF) / 255f);
        }
        MeshPreviewOptions defaults = new MeshPreviewOptions();
        ModelProbeRequest request = new ModelProbeRequest(blueprint, colour,
            (float)(Number(arguments, "yaw") ?? defaults.Yaw), (float)(Number(arguments, "pitch") ?? defaults.Pitch),
            (int)(Number(arguments, "size") ?? 256), (int)(Number(arguments, "lod") ?? 0));
        if (request.Size < 1 || request.Size > 4096)
        {
            throw new ArgumentException("size is 1 to 4096 pixels");
        }
        ModelProbeResult probe = await window.View3D.ProbeAsync(request).WaitAsync(TimeSpan.FromSeconds(90));
        TerrainViewGpu.SaveProbe(probe.Image, path);
        result["file"] = Path.GetFullPath(path);
        result["blueprint"] = blueprint;
        result["lod"] = probe.Lod;
        result["lods"] = probe.Lods;
        result["shader"] = probe.Shader.ToString();
        result["alphaTest"] = probe.AlphaTest;
        result["vertices"] = probe.Vertices;
        result["triangles"] = probe.Triangles;
        result["size"] = request.Size;
        result["yaw"] = request.Yaw;
        result["pitch"] = request.Pitch;
        result["teamColour"] = new JsonArray(colour.X, colour.Y, colour.Z);
        if (probe.Files is { } files)
        {
            result["mesh"] = files.Mesh;
            result["albedo"] = files.Albedo;
            result["normals"] = files.Normals;
            result["specular"] = files.Specular;
            result["shaderName"] = files.ShaderName;
        }
    }
}
