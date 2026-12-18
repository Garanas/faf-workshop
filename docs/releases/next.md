# FAF workshop, next release

What is new since 1.1.0. The notes move to a file named after the version when it is released.

## The map editor

- **Models in the 3D view look as the game draws them.** Units and props are shaded as the game's
  `mesh.fx` shades them: the four factions' units with their own metal, glass and glow, props with their
  normal maps and specular highlight, in the map's own light and reflecting the environment cube the map
  chooses for units (a soft sky gradient when the map has none). Editing the lighting changes the models
  live.
- **Team colours** are the editor's army colours, the same as in the top view; civilians are grey and
  wrecks stay grey and dark.
- The place tool's ghost, the selection and the highlight work over the new shading. A graphics card that
  cannot build the new shading falls back to the earlier, sun-only look (`state.gpu.objects.shading`).
