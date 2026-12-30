# Crash Lab MCP 0.7.5

Optional local companion to Jp.T Crash Lab by Jp.T. Use Python 3.10 or newer. No third-party Python packages, external API keys, network listener or model-specific runtime required.

## Connect

1. Install the **separate** Jp.T Crash Lab 0.7.5 mod in NOMM. Extract this companion to a regular folder outside the game.
2. In Nuclear Option choose **CRASH LAB**, choose your content profile and wait for **Ready**. Open **Lab tools** or **Sandbox** and click **Agents / Off**. The button turns green. Access ends when disabled or on leaving the lab. A new session has fresh IDs.
3. Configure a local stdio MCP server using the host's configuration format. Replace both example paths with absolute paths on your computer. Keep your existing servers.

```json
{
  "mcpServers": {
    "crash-lab": {
      "command": "C:/Python314/python.exe",
      "args": ["-B", "D:/Tools/CrashLab/crashlab.py", "mcp"]
    }
  }
}
```

For hosts that accept TOML, the equivalent entry is

```toml
[mcp_servers.crash-lab]
command = "C:/Python314/python.exe"
args = ["-B", "D:/Tools/CrashLab/crashlab.py", "mcp"]
```

Tools are discoverable even with no game running. For tool calls the host must run locally as the same Windows user. A web-only chat needs a host capable of launching local tools. The adapter uses [MCP stdio](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports) and [tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools). No service starts with Windows.

## Terminal and JSON

From this folder in PowerShell 7, run

```powershell
python -B crashlab.py tools
python -B crashlab.py capabilities
python -B crashlab.py list_aircraft '{"search":"Vortex"}'
$job = python -B crashlab.py --wait 15 run_test '{"aircraft":"SmallFighter1","template":"Debris watch","settings":{"Duration":4,"Record":false}}' | ConvertFrom-Json
while ($job.status -in 'queued','accepted','running') {
    $job = @{id=$job.id;wait=5} | ConvertTo-Json -Compress | python -B crashlab.py get_request - | ConvertFrom-Json
}
if ($job.status -ne 'completed') { throw $job.error }
@{take=$job.result.take} | ConvertTo-Json -Compress | python -B crashlab.py get_damage_report -
```

CLI exit codes are 0 for completed, 1 for failed, cancelled or disconnected, and 2 for pending. A wait timeout does not cancel the test. Store its ID. The JSON-lines interface accepts one UTF-8 object per line on stdin and returns one receipt per line. Run `python -B crashlab.py json` and send e.g.

```json
{"name":"get_status","arguments":{}}
{"name":"list_aircraft","arguments":{"kind":"Ground vehicle","limit":5}}
```

Discovery returns the same input schemas to all three interfaces. `get_request` reads an existing receipt. Job IDs change for each new call. Do not reissue a run to poll it. A rejected launch reports an error. The original run remains active. Use the batch outcome to check all its takes. With `prepare` wait for Armed before `control` release. For video set Record true and configure a trusted FFmpeg path in the game. Export returns a separate silent H.264 file.

## Sandbox example

Use `sandbox_edit` with this JSON. The first object is the lead. Optional extra ground vehicles use Kind Vehicle and an exact ground vehicle key. Blocks are static. Position is in metres from the flat arena centre, Y up. Heading zero points north, positive pitch points down. Speed is in m/s in Sandbox, compared with SpeedKmh in ordinary tests. The plan supports 20 objects total including up to six aircraft and six ground vehicles. The origin clearance check does not guarantee full mesh clearance.

```json
{
  "action": "set",
  "plan": {
    "Seconds": 6,
    "Rate": 1,
    "Video": false,
    "Objects": [
      {"Kind":"Aircraft","Key":"SmallFighter1","X":0,"Y":65,"Z":-160,"Speed":85,"Pitch":20},
      {"Kind":"Block","X":0,"Y":12,"Z":0,"Width":45,"Height":24,"Depth":6,"Pitch":0}
    ]
  }
}
```

Call `sandbox_run` with `{}` and read its receipt. For a free run set Seconds to 0. Use `control` with action pause, resume, rate, layout, view, camera or finish. A fault such as `{"index":0,"fault":"Engine failure","component":0}` is requested via `trigger_fault` during a live trial. The UI numbers from one. The API counts from zero, including obstacles. Save the plan from get_sandbox before closing. Changing the layout takes effect on the next spawn. A restart creates a new take. The game retains its own solver, contacts and deformation.

## Trust and limits

This switch grants local processes under your account access to the offline session. Enable it only for trusted software. Files under %LOCALAPPDATA%/JpT-Crash-Lab hold discovery and job receipts, including local paths. Jobs are bounded to the tool list. The protocol neither accepts arbitrary file paths nor exposes shell, installation, compilation, publication, game exit or multiplayer actions. The lab reports data from its current access window. Existing recordings and completed receipts stay on disk. Closing access stops new requests. An accepted trial or encoder may continue. If the game stops responding, check it before retrying. Timings, engine faults and recorded identifiers are observations from the game. Some third-party plugins and data-only aircraft require manual verification. Keep video off for real-time baselines.
