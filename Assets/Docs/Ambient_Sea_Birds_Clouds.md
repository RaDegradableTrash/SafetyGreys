# Stochastic sea, seabirds and offshore clouds

Open `Assets/Scenes/SampleScene.unity` and enter Play. The first flock appears
after about eight seconds, then returns at random 22–48 second intervals after
each pass. A pass takes 5.5–8 seconds, followed by a 1.5 second exit margin.

## Sea

The shared CPU/GPU water function uses a compact 16-mode gravity spectrum:
seeded uniform phases, bounded Rayleigh magnitudes, irregular frequency bands,
wind spreading and crossing components. The coefficient construction follows
the stochastic spectral approach in
[Tessendorf's course notes](https://jtessen.people.clemson.edu/reports/papers_files/coursenotes2004.pdf).
This is a finite spectral approximation, not a full FFT ocean simulation.
Dispersion remains `omega = sqrt(g*k)`. Displacement changes Y only; logical
grid positions and coast-distance depth colours remain fixed in X/Z.

## Birds

`ArtSource/Seabird.blend` is the editable source; `build_seabird.py` rebuilds the
FBX using Blender. The gull has a shaped torso, neck, head, bill, eyes, tail
feathers, wing airfoils, individual flight feathers and coverts. Its body and
two independent wing meshes share four palette materials. Runtime wing beats,
gliding and banking have individual phases. No Unity primitive bird proxies.

`AmbientBirdFlock` runs artificial fish swarm decisions at 10 Hz: sampled prey
search, improving neighbourhood-centroid swarming, and best-neighbour following
with a crowding guard. Acceleration and separation turn decisions into continuous
flight. Food waypoints cross the camera's foreground in a loose flock of 9–16;
instances are pooled, with an upper bound of 18.
[AFSA behaviour reference](https://pmc.ncbi.nlm.nih.gov/articles/PMC4321098/).

Visual references: [Airborne Kingdom](https://www.airbornekingdom.com/),
[Bad North](https://www.badnorth.com/),
[over the hill](https://www.funselektor.com/overthehill),
[DREDGE](https://www.dredge.game/press-kit), and [RAFT](https://raft-game.com/).
The interpretation uses readable gull silhouettes, a restrained ivory/slate
palette and brief environmental flybys. Assets are original, not extracted.

## Clouds

The same 48-sample volume integration runs on sky and distant sea. Overlapping
raised billows, three scales of 3D erosion and height/upper-density lighting add
silhouette and internal detail. Far banks lower toward the horizon and blend
into the existing haze. The offshore exclusion keeps the island's play area
clear. Clouds are procedural volumes, not flat cloud cards.

## Validation

Run the editor audits in an isolated project copy:

- `CameraWaterMotionAudit.Run`: 4,096 GPU samples; matching water/grid/waterline
  height, no X/Z or depth-colour drift; camera clearance and restored distance.
- `AmbientWorldVisualAudit.Run`: automatic spawn, authored body/wing meshes,
  all three AFSA behaviours, visible centre crossing, despawn and 64 captures.
- `SeaAtmosphereAudit.Run`: eight day/night camera poses; island visibility and
  sea/sky horizon matching.
- `WorldPerformanceAudit.Run`: idle, active birds and full grid, plus placement,
  hover, removal and terrain carving. Timings include a synchronous GPU readback
  and are diagnostic samples, not a guaranteed player FPS.
