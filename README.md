# Pillars Above

Prototype foundation for a vertical stone-pillar building game inspired by Townscaper-style one-click creation, but built around a lower-weight 3D grid carved into a sea pillar.

## Current Engine Slice

- An irregular quadrilateral grid for the water, stone pillar, and building cells.
- Building cells expand from the selected face into a neighboring grid cell.
- Authored building tiles deform to the shape of each cell and update as neighbors change.
- Orbit, pan, zoom, and vertical camera movement around the pillar.
- Procedural water, shore foam, lighting, and fog.

## Try It

Open `Assets/Scenes/SampleScene.unity` and press Play.

- Left click the water or a block face to place one block.
- Right click a building or stone block to remove it.
- Hold the middle mouse button and move the mouse to orbit. Hold Shift and the middle mouse button to pan.
- Use the mouse wheel to zoom and Q / E to move vertically.
- Hold Backspace to show the grid.

## Next Engine Work

- Replace the first-pass procedural panels with authored isolated/connected meshes for each structure type.
- Add slope/roof/window rules so building clusters merge more like a city toy.
- Add mesh-morphing or SDF-style blending for wider bases when adjacent supports touch.
- Save and load grid state.
- Add stronger visual distinction between carved interiors, terraces, and attached buildings.
- Add stair paths and bridge constraints on top of the current supports and entrances.

## Terrain

Island terrain uses seeded layered Perlin noise, domain distortion, and coastal falloff. Heights align to building bands for placement and carving. Adjust relief, slope, roughness, and random seed in the Inspector, then regenerate the grid. Disable Terraces to use the original cylinder.
