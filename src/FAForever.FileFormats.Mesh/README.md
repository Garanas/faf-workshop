# FAForever.FileFormats.Mesh

Reads and writes the meshes of Supreme Commander: Forged Alliance (`.scm`, version 5): the bones,
the vertices and the triangles of a unit or a prop. A mesh can be written back to the same bytes,
written as glTF 2.0 (`.glb`) and read from it, and drawn into a small picture without a graphics
card, shaded as the game's `effects/mesh.fx` does. The library is pure managed code, so it also
runs in WebAssembly.

```
dotnet add package FAForever.FileFormats.Mesh
```

## Example

```csharp
using FAForever.FileFormats.Mesh;

Scm mesh = ScmParser.Parse(File.OpenRead("UEL0001_lod0.scm"));
Console.WriteLine($"{mesh.Bones.Count} bones, {mesh.TriangleCount} triangles");

byte[] scm = ScmWriter.Write(mesh);          // the game's layout again
byte[] glb = GlbWriter.Write(mesh);          // for Blender, glTF viewers and engines
Scm fromGlb = GlbReader.Read(glb);           // and back

RgbaImage picture = MeshPreview.Render(mesh, new PreviewTextures());
// picture.Width, picture.Height and picture.Pixels (RGBA, rows from the top)
```

`ScmParser` throws `ScmFormatException` for a file that is not a version 5 mesh, `GlbReader` throws
`GlbFormatException` for a glTF file it cannot turn into one, and the writers throw
`ArgumentException` for a mesh the game could not draw (more than 65,535 vertices, a bone before
its parent, more than 80 skinned bones).

## What it does not do

- Animations (`.sca`) are not read or written.
- Textures (`.dds`) are not read: `MeshPreview` takes them as decoded `RgbaImage`s, and the `.glb`
  carries no material.

## More

- Source and issues: <https://github.com/Garanas/faf-workshop>
- The library's guide, with the layout of the `.scm` file as the engine reads it and the glTF
  conventions: <https://github.com/Garanas/faf-workshop/blob/main/src/FAForever.FileFormats.Mesh/AGENTS.md>

MIT license.
