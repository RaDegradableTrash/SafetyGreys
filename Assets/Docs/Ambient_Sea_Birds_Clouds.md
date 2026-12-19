# Stochastic sea, seabirds and offshore clouds

Open `Assets/Scenes/SampleScene.unity` and enter Play. The first flock appears
after about eight seconds, then returns at random 22–48 second intervals after
each pass. World routes cross the island bounds at a nominal 6 m/s, followed
by a 1.5 second exit margin. Duration follows the route length, not screen width.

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
FBX using Blender. At the user's request the gull is now a simple planar
silhouette: one body and two independently hinged wing polygons. All three
meshes share a pale grey material, rendered on both sides. Runtime wing beats,
gliding and banking retain individual phases.

`AmbientBirdFlock` runs artificial fish swarm decisions at 10 Hz: sampled prey
search, improving neighbourhood-centroid swarming, and best-neighbour following
with a crowding guard. Acceleration and separation turn decisions into continuous
flight. Food waypoints cross world-space island bounds in a loose flock of 9–16;
neither spawning nor flight uses a camera transform. The flock belongs to an
independent world object. Instances are pooled, with an upper bound of 18.
[AFSA behaviour reference](https://pmc.ncbi.nlm.nih.gov/articles/PMC4321098/).

Visual references: [Airborne Kingdom](https://www.airbornekingdom.com/),
[Bad North](https://www.badnorth.com/),
[over the hill](https://www.funselektor.com/overthehill),
[DREDGE](https://www.dredge.game/press-kit), and [RAFT](https://raft-game.com/).
The interpretation uses readable gull silhouettes and environmental flybys.
Assets are original, not extracted.

## Clouds

The same 64-sample volume integration runs on sky and distant sea. Overlapping
raised billows, three scales of 3D erosion and height/upper-density lighting add
silhouette and internal detail. Far banks lower toward the horizon and blend
into the existing haze. The offshore exclusion keeps the island's play area
clear. Density, bank height and noise coordinates are stationary world fields;
only perspective and optical integration change when the camera moves.

## Camera and lighting

WASD cruises at 390 world units per second at the default distance (Shift is
still 3x); velocity accelerates and decelerates smoothly over about 0.22 seconds.
Scroll updates a requested zoom distance and converges over about 0.20 seconds.
Collision correction remains separate and can recover the requested distance.

The island shaders blend explicit sun and moon radiance continuously instead
of inheriting a sudden ForwardBase main-light colour change. The terrain's
ambient emission is applied once. Water uses an absorbed body colour, a
day/night sky Fresnel reflection and sun/moon specular highlights. Night
exposure darkens the body and foam without dimming night-sky reflection twice.

## Validation

Run the editor audits in an isolated project copy:

- `CameraWaterMotionAudit.Run`: 4,096 GPU samples; matching water/grid/waterline
  height, no X/Z or depth-colour drift; camera clearance and restored distance.
- `AmbientWorldVisualAudit.Run`: planar body/wing meshes, camera-independent
  seeded world routes, 6 m/s cruise and 7 m/s upper bound, all three AFSA behaviours and despawn.
- `WorldViewRevisionAudit.Run`: camera acceleration/release/zoom convergence,
  GPU cloud-density invariance, 256-phase island colour continuity, and near-sea
  day/night brightness plus rendered captures.
- `SeaAtmosphereAudit.Run`: eight day/night camera poses; island visibility and
  sea/sky horizon matching.
- `WorldPerformanceAudit.Run`: idle, active birds and full grid, plus placement,
  hover, removal and terrain carving. Timings include a synchronous GPU readback
  and are diagnostic samples, not a guaranteed player FPS.
