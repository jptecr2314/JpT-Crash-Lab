# Jp.T Crash Lab 0.7.2

**By Jp.T** · [Credits](#credits)

[Download 0.7.2](https://github.com/jptecr2314/JpT-Crash-Lab/releases/tag/v0.7.2) · [Source](https://github.com/jptecr2314/JpT-Crash-Lab/tree/v0.7.2/src/CrashLab) · [Report an issue](https://github.com/jptecr2314/JpT-Crash-Lab/issues)

An offline damage-testing laboratory inside Nuclear Option. No external launcher,
separate game copy or PowerShell is required to use the mod.
Draw routes for up to six aircraft, record several camera angles, edit
the footage and inspect debris in 3D. Tested on Nuclear Option 0.35.4.

**Upgrading?** Update the existing `jpt.crashlab` package in NOMM. If you
installed an older standalone copy, disable it first. The
BepInEx plugin GUID remains `jp.nuclearoption.crashlab` so your existing
configuration, presets and recordings stay in place.

## Draw a scene

From the offline lab choose **Open scene editor**. Use **M** to switch
between the aerial map and the 3D view. Drag a numbered start or a waypoint,
drag empty space to pan, and use the wheel to zoom. **Add point** appends
waypoints. **Undo** reverses the last route edit. Heights are metres above sea
level. **Roads** and **Aerial** switch the background. The aerial view is cached
while running. The 5 s ticks restart at each leg. The colour on each P1–P6
button matches its route. When starts are close together, numbered markers
replace overlapping labels. Zoom in for more room or select the aircraft in
the sidebar. Arrows show the direction of flight. The corner
brackets below the zoom buttons fit every route. **Focus** centres the
predicted encounter. Select **3D view** to check the approach in the world.

* Click the aircraft card marked **Change** for a searchable gallery with native icons and crew counts. Set speed in m/s, bank, fuel, engine power, gear, paint and
  station loads. Add up to six aircraft. Use fixed-wing aircraft for automatic
  routes. **Copy** duplicates the plane 160 m to the east. **+ Add**
  sets up a crossing course with the selected aircraft.
* In **Route**, choose another aircraft under **Intercept target**, including
  P2 as the target for P1. Enable **Lead moving target during flight** to
  keep correcting the approach. Pick the arrival time, then choose a wing
  or the centre and adjust right, above and forward offsets in metres. Wing
  presets use 32% of the aircraft's listed width from its origin. Press
  **Rebuild approach** after editing. This replaces the selected plane's
  route. Lead guidance updates through the autopilot until contact, coasting
  or the end of the path. It assumes constant target velocity each step and
  keeps the drawn route if there is no intercept solution. Use automatic flight.
  A region is an aim point. A protruding engine can touch first. Check FirstPart
  and FirstRight in scene-result.json for the observed contact in local space.
* **End at surface** sets the final height using a vertical probe at the last
  point. In 3D, **Start**, **Impact** and **Preview** show the planned route.
  Hold the right mouse button to look, use WASD to move, E to rise, Q to
  descend and Shift to move faster. **+ Plane from here** adds a plane at
  the camera, flying towards the crosshair. **Move P… here** replaces its
  route. **Aim at crosshair** changes only the destination. Leave enough
  separation between the two starting positions.
* The red cross estimates a surface hit or the two reference points passing within 15 m at
  the same time. It assumes constant speed and straight legs. The autopilot
  steers the real aircraft during the run. Wind, terrain, control limits, banking,
  commands and the actual aircraft shapes can change the outcome.
* **Fly this plane** hands one plane to the game's flight inputs. Hide the panel
  to fly. Full cockpit HUD and avionics are outside this diagnostic view.
  **Timed commands** are relative to release. The pilot controls can supersede
  timed changes. **Coast** and **Resume route** apply to automatic routes.
* **Prepare** pauses before release. **Run scene** rebuilds and starts the
  scene. **Results and saved scenes** uses the same named presets as the
  single-vehicle lab. **Lab tools** opens the original tabs, including weapons,
  video settings and timeline. The piloted plane, or P1 by default, is the
  primary vehicle for the detailed damage log and missile tools.
* The live bar switches aircraft and camera. **Seats** cycles through the
  available crew positions. Use the rate controls, pause, resume or finish
  without opening the full editor. **Editor** expands the panel.
* **Cameras** can start MP4 recording at release. Configure the FFmpeg
  executable under **Lab tools → Files**. Each extra camera generates a separate
  MP4 at the same frame rate, up to four extra views. **Crew** uses a numbered seat relative to the pilot eye, with an external fallback after cockpit loss. **Ground**, **Overhead** and **Far** add wide shots. Start with one low-resolution
  view on slower hardware. Encoding and readback affect frame times.
* In 3D select **Pin camera** to save the current position and heading.
  Under **Cameras**, choose its aircraft and optionally enable **Track
  aircraft from this position**. Preview or replace it before recording.
* The optional Kelly's Replay Mod bridge requires a running, compatible KRM
  manager. KRM 1.0.0 and 1.1.0 RC1 failed during their own startup in the
  0.35.4 test profile. Leave it off on these versions. KRM is not bundled.
* Each take includes the planned scene, a per-plane track in **scene-track.csv**,
  and the estimate and measured outcomes in **scene-result.json**. Contacts
  are callbacks per part, so two planes can report the same impact.

## Review and edit a take

After a run, open **Replay** in the scene editor. Use the arrows to
browse takes. **Compare** overlays speed and G from two runs by simulation
time. The A and B labels give the recording times. A vertical line in each
trace's colour marks its first contact, measured from release.
The primary cockpit trace comes from
**scene-load.csv** at physics rate. Older recordings use sampled telemetry.
Comparison works without video.

For video, set the path to a local FFmpeg build with xstack and libx264 support
and enable **Record MP4 on release**. No other replay plugin is needed.
**All views** shows the selected camera above synchronized thumbnails.
Select a thumbnail or a camera in the sidebar to cut at the current frame.
Each segment on the timeline matches its camera colour. Drag across the
timeline and release to seek. The red mark shows first contact. Use **Go to
impact** to jump there, or step by one frame or two seconds.
Speed choices apply from the current frame to the next cut. Use the play
button to preview the edit. **Remove cut** deletes the current segment boundary. **Clear edits**
resets the edit to the main camera. The original videos are kept.
Up to 32 segments are saved automatically beside the main MP4 as .cuts.json.

**Export MP4** creates a new H.264 MP4. **Effects audio for film export**
captures the general and heavy effects buses to a stereo .fx.wav file. Select
**Export effects audio** to encode them as AAC, with the same cuts and
speed changes. A silent or unavailable track leaves video-only export
available. The source videos and preview are silent. Voice chat, microphone
and menu music are outside the capture. Wait for the saved filename before
exiting. The editor uses 640×360 previews per angle and opens the last
recording session in each take.

**3D replay** records part positions and rotations independently of video.
Choose **Explore in 3D** to move around a paused impact, rewind or play the
motion at reduced speed. Use **Center** to find the selected plane. This view
requires the aircraft models from the original profile. It reconstructs
sampled rigid parts without replaying physics. Fire, smoke, exact paint,
moving subassemblies and avionics may differ or be absent. Motion capture
stops at 128 MiB per take. The film editor exports the recorded video angles.

## Install and open

Built for Nuclear Option 0.35.4 and BepInEx 5. Aircraft mods keep their own
dependencies. Blueprinter is not required for testing vanilla vehicles.

- Catalogue installation: when the entry is published, install **Jp.T Crash
  Lab** in NOMM. The release ZIP is a plugin-folder archive, not a game-root
  archive or a modpack.
- Local installation through NOMM: extract the ZIP, then use **Add From Files**
  and select `NativeCrashLab.dll`. NOMM can enable/disable this local DLL. Do not
  select the ZIP itself: that command copies files and does not extract it.
- To retain the supplied NOMM metadata for a manual/local installation, place
  all ZIP contents in `BepInEx/plugins/jpt.crashlab/`, then refresh
  NOMM. Do not keep another copy of the DLL active elsewhere.

Close the game before installing or updating. On the main menu, click
**CRASH LAB** directly below **WORKSHOP** in the left column. The Jp.T logo appears when you open the panel. Choose one of three profiles.

- **Without mods** runs vanilla vehicles and Jp.T Crash Lab only.
- **Choose mods** lets you search enabled packages by name or ID. Check
  the selected count before starting the session.
  Required package and plugin dependencies are included automatically.
- **All enabled mods** uses every mod already loaded in this game.

The first two options prepare a private BepInEx profile and restart the game
into the laboratory. Ending that session restarts the normal game with its
original mod set. This unloads unselected mod assemblies instead of merely
hiding vehicles in the catalog. The all-mods option starts in the current process.
Normal plugin files, enabled states and configuration files are not edited.
Profiles copy the loader and chosen mod files locally under the results folder;
game data is reused from the installation. No game files or third-party mods
are included in this release ZIP. Do not use the BepInEx directory as the results
folder. Profiles and their logs remain available there for inspection.

No keyboard shortcut
is assigned by default. Use **Hide panel** and **Show Crash Lab controls** during
a trial. Old F8 bindings are cleared automatically. It deliberately does not
start from an existing mission or multiplayer.
The laboratory creates its own named offline mission. It does not copy the game
or overwrite ordinary missions.

In **Setup**, find a vehicle by name or code and adjust its starting conditions.
Correct any highlighted numbers before starting. Use **Prepare** and **Release**
to inspect the start, or **Run trial** to begin immediately. Loadout and paint
changes apply to the next prepared vehicle. **Pause** and **Resume** control
an active trial. **Leave lab and return to menu**
restores the normal interface and session settings. An isolated mod profile also
restarts the normal game; the all-mods session returns to the menu directly.

Enable **Free run · finish manually** in **Setup** to run without the trial
timer. **Finish & save** stops the simulation at its current pose and saves the
trial, even while paused. Timed scenarios can also be ended early. Batch runs
require a duration. Preparing another trial or leaving the lab saves an active
trial before the scene is cleared.

The **Timeline** tab shows the first contact, first damage and detachment,
observed native ejections, and removal of tracked pieces. Each row shows
the event time, type and affected part. Use **Older** and **Newer** for
trials with more than 24 entries. The same entries are
saved in `timeline.json` with the trial. A removal entry means a tracked physical
object ceased to exist. The lab does not infer a cleanup cause or treat a piece
leaving the camera view as removal. Free runs keep a rolling frame sample of up
to 60,000 frames and report any older samples dropped from the performance report.

In **Setup**, enable **Fly toward a waypoint** and click the arena map or
enter X/Z offsets and altitude. The native fixed-wing autopilot steers the test
aircraft on the next run. For a powered turn, set an initial speed, turn the
engines on and set throttle. The panel shows distance, signed normal G load and
the peak absolute load. The same values are saved in `telemetry.csv`.

In **Files**, enter a name and choose **Save preset** or **Load preset**.
The panel shows the presets folder and the path of the file saved or loaded.
Presets go to `Presets/<name>.json` inside the results folder. Load **Default**
to read an existing `preset.json` when there is no named Default file yet.

In **Missile**, **Launch from ground** fixes the launch position at the prepared
bearing and distance, on the terrain or test arena floor. The position needs
solid ground. The automatic delay schedules the first shot. Use **Fire missile
now** after the previous missile is gone, or **Retire active missile** to retry
after a miss. Missile reports identify each shot.

## Camera and camera-fired weapons

- **Free**: WASD moves, Q/E lowers/raises the camera; Shift boosts speed.
  Hold RMB to look. Speed and mouse sensitivity are adjustable in the Camera tab.
  Free-camera position is stored in the game's global coordinates, so floating
  origin shifts do not snap it back to an old local position. Movement works while paused.
- **Follow / Orbit**: manual controls are disabled by default. To opt in, set
  **Camera > Manual Follow and Orbit controls** to `true` in Configuration Manager,
  or edit `BepInEx/config/jp.nuclearoption.crashlab.cfg` while the game is closed:

  ```ini
  [Camera]
  Manual Follow and Orbit controls = true
  ```

  With this enabled, W/S moves closer/farther, A/D and Q/E adjust the position
  around the target, Shift boosts movement, RMB orbits and the mouse wheel zooms.
  Both views keep tracking the target; Orbit's automatic rotation stops.
  These are the laboratory's Free-view controls, not bindings imported from the
  game's control settings. Camera-tab speed and sensitivity also apply here.
  Manual offsets are temporary: applying a camera preset, preparing/repeating a
  trial or disabling the setting restores the preset. The saved scenario is not
  overwritten. The initial setting is recorded in each take's `camera-settings.json`.
  Leave this option disabled to retain the preset Follow and automatic Orbit views.
- **C** toggles cockpit/free view. Cockpit uses the vehicle's native seat viewpoint
  and follows its structure; it is a diagnostic view without the full flight HUD/MFD system.
  Vehicles without a cockpit viewpoint fall back to Free.
- **K** launches the selected missile from the camera in its current direction.
  Native seeker, guidance, fuze and damage remain active. One missile can be in
  flight at a time, and you can fire again in the same trial when it is gone.
- **J** fires one round from the selected native ballistic gun/ammunition.
  BulletSim supplies trajectory, penetration and damage; guided gun projectiles
  are excluded from this ballistic list. At most 64 camera-fired shells can be active.

Select ammunition in the Camera tab. Camera firing requires a running, unpaused
trial and a muzzle point outside the test vehicle. Buttons provide the same actions.
Hotkeys ignore text entry and unfocused game windows; they are configurable in
the mod configuration and remain inactive outside the laboratory. F8 is not used.

## Results and capture

By default, results are saved in `NuclearCrashLab` under the game's persistent
data folder. The output directory and panel key are configurable in
`BepInEx/config/jp.nuclearoption.crashlab.cfg`.

Each trial saves scenario/configuration, native damage and joint events,
contacts, missile tracking and wall-clock frame timing. Actual seeker tracking
and detonation evidence must be checked separately from simple proximity.
Repeatable starting conditions do not guarantee identical physics outcomes.
The ballistic prediction is approximate and omits future aerodynamic forces.

PNG screenshots use a floating-point HDR target through native post processing,
then convert to SDR sRGB. Native exposure and shared volume profiles are preserved.
If the native camera has no tonemapping, a private Neutral SDR fallback is
recorded in the capture receipt. Capture requires an HDR-capable rendering preset.

MP4 is optional. Supply your own trusted FFmpeg executable in the panel's
**Files** tab or configuration. No encoder is downloaded or bundled. A bounded
background writer drains queued frames; if it cannot keep up, recording stops
with an explicit error rather than silently dropping frames. Try 1280x720/30
first. Video uses a fixed simulation capture cadence: exported video FPS is
not real-time game FPS. Leave recording off when measuring real-time performance.

## Scope and source

This is a single-player offline diagnostic tool, not a multiplayer gameplay mod.
Physics, damage, missiles and vehicle resistance are handled by the native game
and the enabled aircraft mods. Lab patches apply only during the lab session;
native cockpit-only UI is replaced by the laboratory camera and panel.

The accompanying source archive contains the runtime and reproducible build
script. Build using your own game/BepInEx managed assemblies and C# compiler:

```powershell
./tools/crash-lab/build.ps1 -GamePath 'C:/Games/Nuclear Option' -CompilerPath 'C:/SDK/Roslyn/csc.exe' -OutputPath './artifacts'
```

Only the plugin is built by default. Historical WinForms launcher sources are
not required or included in this distribution. No game/Unity binaries, original
game levels, third-party plugins or FFmpeg binaries are redistributed.

Developed with substantial AI assistance. Game, BepInEx, Harmony and optional
aircraft/encoder dependencies retain their respective ownership and terms.
Source is supplied for review; no new project-wide open-source license is implied.

Scene editor tested on Windows with representative native aircraft. This does not certify every aircraft, operating system or weak-PC workload.

## Credits

Special thanks to [@Rhett73step](https://github.com/Rhett73step) for testing
Crash Lab, suggesting manual controls for the Follow and Orbit cameras, and
sharing `CrashTestSim` and `CrashEffects` as references for development.
