# Jp.T Crash Lab 0.7.5

**By Jp.T** · [0.7.5 credits](#credits)

[Download 0.7.5](https://github.com/jptecr2314/JpT-Crash-Lab/releases/tag/v0.7.5) · [Agent setup](https://github.com/jptecr2314/JpT-Crash-Lab/blob/v0.7.5/tools/crash-lab/agent/README.md) · [Source](https://github.com/jptecr2314/JpT-Crash-Lab/tree/v0.7.5/src/CrashLab) · [Report an issue](https://github.com/jptecr2314/JpT-Crash-Lab/issues)

An offline damage-testing laboratory inside Nuclear Option. No external launcher,
separate game copy or PowerShell is required to use the mod.
Draw routes for up to six aircraft, record several camera angles, edit
the footage and inspect debris in 3D. Tested on Nuclear Option 0.35.4.

**Upgrading?** Update the existing `jpt.crashlab` package in NOMM. If you
installed an older standalone copy, disable it first. The
BepInEx plugin GUID remains `jp.nuclearoption.crashlab` so your existing
configuration, presets and recordings stay in place.

## New in 0.7.5

### Sandbox

Open **Sandbox** in Lab tools or the scene header. Drag the numbered markers on
the flat arena grid. Select an object with its marker or the arrows in the side
panel. Choose aircraft and vehicle models, add a static block, adjust elevation,
orientation, speed and dimensions, or duplicate an object. The orange marker is
the current selection. The launch direction is an initial heading, not a crash
prediction. Inspect placements before releasing. Up to 20 objects can share the
arena, including six aircraft and six ground vehicles. The first slot is always
an aircraft. The initial layout and live camera can be switched independently.

**Prepare** stages the actual units. **Release** starts native simulation. You
can also choose **Run sandbox** directly. Zero duration means free play until
**Finish**. Adjust time from 0.1× to 2× in the panel, switch cameras, pause,
or select an aircraft and trigger a native engine, gear or control failure.
**Restart** saves the previous run and spawns new vehicles at the planned poses.
This can take a moment. Use **Finish** to edit the layout. Settings stay in
memory for this session and each run saves its plan in sandbox.json.

Damage, joints and deformation stay native. Blocks are static arena colliders.
Vehicles are indexed in investigation order, excluding blocks. The sandbox
report maps extra vehicles back to their zero-based object slots. The live
display shows the lead and total contact callbacks. Repeated contacts and a
collision seen on both vehicles can produce multiple callbacks. A fault may
be unavailable on an unsupported vehicle or already damaged component.

### Agent access

The optional **Crash Lab MCP** companion provides MCP over stdio, a JSON-lines
interface and a CLI. The mod works alone. In a ready offline lab, click
**Agents / Off** to grant local programs access to this session. Turn it off
again or leave the lab to revoke access. Keep the switch off on untrusted
computers. The switch does not stop a running test or encoder. A fresh grant
has a new session ID. Manual and automated control share the same simulation.

Unzip the companion separately outside the game. Use Python 3.10+ and run
`python -B crashlab.py capabilities` or configure `python -B crashlab.py mcp`
as a local stdio server. The enclosed README, SKILL.md and AGENTS.md explain
the job lifecycle. Legacy QA file commands are restricted to private fixtures.
A request receipt marked running or accepted is not a final trial result.
Neither interface installs mods or changes multiplayer sessions.

## Features introduced in 0.7.4

### More flight tests

Under **Lab tools → Setup → Scenario templates**, choose an aircraft and apply
one of the following presets. Check the settings before starting. Template names
describe initial conditions. A roll or an intercept can still miss.

| Template | What to review |
| --- | --- |
| Asymmetric landing | Initial bank and the first time each wheel exceeds 1% suspension travel |
| Heavy landing | Fuel request, observed fuel, initial tracked mass and chosen stores |
| Crossing aircraft | Two routes sharing a point. Adjust the angle and rebuild both routes |
| Combined faults | Separate first and second event times and component numbers |
| Progressive pull | A pilot pitch input ramp over eight seconds. Check measured G and the first failures |
| Survival | Native control fault followed by an observed flight window |
| Rollover | Bank beyond 90° at the start |
| Debris watch | Longer observation of contacts on loose parts and later impacts |

Open **Replay → Investigation report → Trial notes**. Survival measures from the
first observed fault or damage to a loss indicator. These indicators include
loss of the cockpit, a static surface impulse on an attached part, airspeed proxy
below 20 m/s or no available monitored control surfaces. The end of the test
can cut the observation short. This is a screening measure of continued flight.
Confirm control response in the replay. Later contacts count callbacks after
50 ms from first contact, including interactions within the aircraft.

The heavy series sweeps fuel from 0 to 100%. Its second half uses selected
stores or the first available mount options. This stays within native loadout
options and cannot guarantee an overweight condition. Crossing series rebuild
the pair from 35° to 160°. Use the normal series sliders with other templates.
The native fuel argument is now set for both the pilot and companion aircraft.
Older takes may have full tanks despite a lower setting in the preset.

### Review a structure

In **Explore in 3D → Analysis**, use **Before / after** to overlay a translucent
copy of the initial part poses aligned to the current airframe. This comparison
uses rigid part poses and the current submesh animation. **Explode** spaces
the replay parts apart. **Section cut** moves a camera-facing clipping plane
through the view. Turn toward the section you want to inspect. **Clear view**
restores normal spacing, clip distance and optics.

**Parent**, **Children** and **Next sibling** navigate recorded connections.
**Scan gaps** restores normal spacing and compares visible renderer bounds
at the selected time. Cycle gaps above 10 cm and check their geometry visually.
Bounding boxes can overlap, and an invisible mount can span a real gap.
Only a completed matching series supplies **Series map**. Colour represents
the share of runs in which that part was observed to separate, including parts
travelling with a parent. Green means 0%, red means 100% and grey means missing
data. Only the primary plane is aggregated. Match by name and occurrence and
keep the model, order and build label consistent.

### Direct and export

Add **Security** to the scene cameras and pin the view at its world location.
You can track an aircraft from that position. **Interior** offsets start at
the pilot eye, measured in metres along local right, up and forward axes.
The camera switches to chase if the seat cannot be used. Aircraft without
interior geometry or working instruments cannot supply them to a camera.

In **Explore in 3D → Camera & film**, **Largest debris** follows the
mass-weighted centre of the heaviest visible detached group. **Event slow-mo**
reacts to recorded damage and separation events as well as contact. Use the
lens and focus controls for the private replay camera. **Render 3D** records
the current camera setup, including keyframes or tracking. A stationary
camera stays in place and the aircraft may leave the shot. It uses the take's
resolution and frame rate, with a ten-minute output cap. This render is silent.

**Split screen** combines the first two to four synchronized recorded angles.
**Include flight telemetry** overlays time, speed, height and signed G
interpolated from the primary vehicle's recorded samples. The single-view
telemetry button uses the uncut main video. These separate video exports use
FFmpeg with xstack and libass. Keep the accompanying ASS file to edit the
labels. The regular MP4 editor retains its own cuts and audio settings.

### Performance and recovery

Choose **Calibration & compatibility** in the capture profile. Calibration
samples the current preview and runs the encoder probe, then chooses a preset.
It can switch off video when Lightweight is selected. Check recording options
afterward. The disk estimate uses a nominal bitrate and overhead. In a free
run the estimate is per minute. Allow extra room for exports and motion data.

**Compare recording off / on** schedules a pair with the same parameters.
See `recording-comparison.json` in the batch folder. Fixed capture cadence
affects the comparison. Trial notes also flag up to 512 frames of 33.33 ms
or more, with collection counts, camera work and physics steps. These are
coincidences. A high step count alone cannot identify the cause of a stall.

New recordings contain short MP4 fragments. **Files → Exchange & recovery →
Refresh list** checks the 120 most recent take directories for missing or
failed capture receipts. **Recover video fragments** decodes the readable
part into a new silent file. Damaged frames or unfinished fragments may be
lost. The original remains untouched.

### Exchange recordings locally

1. Open **Lab tools → Files** or **Scene → Session**. Expand **Exchange &
   recovery**. Use **Export current preset / scene** to create a `.jptscene`.
2. For a full take choose **Replay → Investigation report → Export recording**.
   A `.jpttake` contains replay data and available source MP4 angles. It omits
   aircraft assets, plugin binaries, effect audio and finished film edits.
   Keep packages below 2 GiB, individual JSON entries below 32 MiB and the
   manifest below 1 MiB. Large packages can pause the menu while reading or saving.
3. Use **Open folder**. Share only files you choose. The manifest includes
   aircraft keys, available dependency hints, plugin IDs and versions.
   Check build labels and recorded footage before sharing. No upload occurs.
4. Place trusted files in the recipient's **Exchange** folder. Refresh and
   import. Imported scenes replace the draft. Save pending edits first.
   Imported recordings get a separate folder. Missing aircraft can prevent
   3D playback even when a video is available. No mods are auto-installed.
5. Use **Check aircraft & plugins** for model, loadout and known plugin checks.
   Data-only aircraft may not expose the supplying mod ID. Review the vehicle
   keys and active plugin list in that case. The check cannot certify every
   third-party combination.

For a small standalone summary use **Open HTML report**. The original take's
`report.html` shows part groups, damage and slow-frame data. Imported takes
provide an HTML view of the shared text summary when available.

### Start a test

Open **Lab tools → Setup → Scenario templates** in single-vehicle mode.
Choose a template, apply it to the draft, review the aircraft and run it.
Templates set initial conditions. Aircraft behaviour and the final outcome
depend on the native simulation. The original templates cover a gear-up landing, a
single engine failure, a partially disabled landing gear, ditching, obstacle
impact, loss of one surface and ejection. Partial gear triggers a native wheel
break on an extended gear. Control loss commands a native surface lock.
The templates leave the aircraft selection, weapons configuration and
capture settings in the draft. They disable automatic missile trials.

**Timed event** and the scene editor's **Timed commands** can schedule
a fault. Index 1 selects the first supported entry in the relevant list.
Gear units are ordered by name then side. Engine order follows the aircraft.
Check the timeline for unavailable components or ejection seats. A component
can be absent on an aircraft or disappear before the scheduled instant.
Only explicitly scheduled faults call the game's failure handlers. No custom
deformation, spring forces, joint limits or damage multipliers are added.
Both physics choices use **Base game**, including saved preview presets.

Use **Camera → Missile** to follow a lab missile during its lifetime.
Select the **Systems** overlay to monitor the primary vehicle during a solo trial.

### Profiles and series

Choose a profile in **Scene → Session** or **Lab tools → Setup**. Changing
the profile sets starting resolutions and telemetry detail. Check **Cameras**
for the actual dimensions and whether recording is on. Selecting Lightweight
turns MP4 off. Other profiles respect the existing recording switch.

| Profile | Motion target | Video preset | Investigation |
| --- | --- | --- | --- |
| Lightweight | 10 Hz | 720p30 | Basic systems, no overlap scan or replay effects |
| Balanced | 30 Hz | 1080p30 | Intersection scan and local mesh transforms |
| Cinematic | Up to 60 Hz | 1440p30, optional 4K | More frequent telemetry and animated transforms |

Motion sampling is limited to actual physics ticks. **Test encoder capacity**
runs parallel synthetic FFmpeg encodes to a null output for the configured
camera count. These results exclude rendering, readback and disk costs.
Allow headroom. Lower the number of views first if the encoder falls behind.

**Test series** runs 5, 10 or 25 timed trials. Each slider sweeps from below
to above the draft value. All three change together, so leave two at zero
to isolate a single variable. Use zero on all sliders for a repeatability
test. The scene version adjusts the primary plane's speed, starting height
and first leg. Each batch runs at 1× without video or automatic slow motion.
Use **Show series files** for batch.json and statistics.json. Statistics
include detached counts, range, mean, median and potential outliers based
on the interquartile range. Peak frame time is empty when no eligible
foreground frames were observed.

### Investigate and share

**Replay → Investigation report** includes eight analysis pages.

* **Propagation** orders HP loss, joint notices, broken mounts, separation and
  removal. Select an entry to inspect the part in a recorded 3D replay.
  Simultaneous events do not establish a causal chain.
* **Impacts** shows the first contact point of each saved collision callback,
  angle to the surface, relative speed and total callback impulse. A physical
  collision can generate many callbacks. Save limits are 128 for Lightweight
  and 2,048 for the other profiles across the scene.
* **Systems** scrubs fuel, RPM, control inputs, controls available and active
  gear units, bodies and colliders from the original aircraft. Up to 12,000
  samples are shared across the scene. Newly spawned objects can fall outside
  the original tracking set.
* **Wreckage** shows last observed positions on a north-up plot. Pick a dot
  or cycle parts to read its mass and position and locate it in 3D.
* **Geometry** checks initial intersections between different parts of one
  aircraft. It stores up to 4,096 bounds and limits candidate pairs to 8,192.
  Overlap is a review cue. Some connections deliberately overlap and some
  pairs ignore collisions. Check attached groups against the model.
* **Performance** charts actual frame times against simulation time. Capture,
  loss of focus, time scaling and real-time intervals are distinguished.
* **Versions** compares aircraft using a baseline selected under **Compare**.
  Enter an aircraft build label before each trial. Matching uses the aircraft
  key, part name and occurrence, so renamed parts and reordered duplicates
  need manual review. Build labels are supplied by the tester.

Share **diagnosis.txt** from the take folder for a compact structural
report. Detailed observations remain in investigation.json. These reports
are local. The lab does not upload them.

### Direct a replay

Inside **Explore in 3D**, cycle **Integrity → HP heat → X-ray → Colliders →
Links**. HP heat shows loss relative to starting HP, in ten steps. Grey means
unavailable. X-ray makes the surfaces transparent and highlights the selected
component. Collider outlines are initial bounds attached to recorded poses.
For non-box shapes they are enclosing boxes. Links follow native attachments.

Select a component and use **Follow part**, even after it detaches. Pause,
move the camera and add keys at different times. **Follow path** interpolates
position and orientation with eased transitions. Remove key deletes the
nearest key. The take stores up to 64 keys in camera-path.json. **Reverse**
and **Impact ramp** control 3D playback. They never rewind the simulation.

Playback resolves recorded material names against locally available materials.
Animated rigid submeshes are sampled with a limit of 2,400 watched transforms
and 60,000 changes. Recordings cannot restore missing models, runtime shader
properties, procedural animations or all livery differences.
Effects use depth-tested world geometry in 3D review. The standard film editor uses
original camera footage. **Monitor effects audio** plays the available
effects track while editing, including pitch changes at reduced speeds.
**Burn in speed graph and peak G** includes a summary graph and first contact
marker on the exported film and requires FFmpeg with drawtext.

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
available. Source MP4s are silent. The editor can monitor their effects sidecar. Voice chat, microphone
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

## Native investigation

**Scene → Session** and **Lab tools → Setup** offer **Base game** and
**New / preview**. Both use native physics in this build. Presets keep the
requested preference. The effective setting stays Base. Other installed mods
can change physics independently. Use the unmodded profile for a stock
reference. The lab detects SeatCam, RangeLab and CrashEffects plugin IDs.
It does not install or control these plugins.

**Replay → Investigation report** separates first contact and peak relative
speed, damage, joint notices, broken mounts, separation and removal.
Select the plane number to switch aircraft. A child can leave in a group
with its parent. Groups use observed links and percentages of initial
tracked part mass. Spread is the mass-weighted RMS distance from the
surviving parts’ centre. Travel is the horizontal distance from first contact
to the largest group's final centre, including airborne motion.
The part index shows final global coordinates in metres for tracked parts.
Crew status reflects observed pilot objects.

**Explore in 3D → Inspect structure** colours replay meshes.
Cycle through parts, focus one or jump to its damage or separation.
The legend totals all recorded planes, excluding ejection seats.
**Effects** toggles projected impact marks, scrapes, dust, sparks, smoke
and water spray. This illustrative layer uses the replay camera depth test. It does
not simulate fire or appear in standard film edits. Both layers start off.
Older takes retain the features supported by their recordings.

In **Compare**, align graphs at release, contact, damage or separation.
**A / B video** plays two different 0.7.3 or newer main recordings at matching FPS
over their common frame range. Choose an event captured in both.
Playback uses source frame time, so different slow-motion settings can
produce different rates of physical time. **Auto cut** chooses available
angles and slows the first recorded impact event. Its cuts live in a
separate `.cuts.json.auto.json` file. Select **Manual** for the original edit.

Each completed take includes `investigation.json`. **Black box** keeps up
to 15 seconds of primary motion before first damage, separation, contact
or water entry, plus up to 5 seconds after. Without a trigger it keeps the
last 15 seconds. Sampling requires a tracked body and ends with the trial.
Disable **Detailed contacts CSV** for a header-only contacts file while
retaining summary counts. The black box can also be disabled.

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

Special thanks to [@Rhett73step](https://github.com/Rhett73step) for sharing
`CrashTestSim` and `CrashEffects` as references for **Jp.T Crash Lab 0.7.5**.

Crash Lab uses its own implementation. Neither plugin is required.
