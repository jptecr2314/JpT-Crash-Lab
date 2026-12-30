"""Crash Lab MCP, CLI and JSON-lines adapter. Python 3.10+, standard library only."""
import argparse
import json
import os
from pathlib import Path
import re
import sys
import time
import uuid

VERSION = "0.7.5"
PROTOCOLS = ("2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05")
ID = {"type": "string", "pattern": "^[0-9a-f]{32}$"}
TAKE = {"type": "string", "pattern": "^[0-9]{8}-[0-9]{6}-[0-9]{3,}-[a-f0-9]{6}$"}
TEXT = {"type": "string", "maxLength": 200}
BOOL = {"type": "boolean"}


def obj(fields=None, required=()):
    schema = {"type": "object", "properties": fields or {}, "additionalProperties": False}
    if required:
        schema["required"] = list(required)
    return schema


def array(items, lo, hi):
    return {"type": "array", "minItems": lo, "maxItems": hi, "items": items}


def num(lo, hi, integer=False):
    return {"type": "integer" if integer else "number", "minimum": lo, "maximum": hi}


def enum(*values):
    return {"type": "string", "enum": values}


PAGE = {"limit": num(1, 100, True), "offset": num(0, 100000, True)}
SEARCH = {**PAGE, "search": TEXT}
FAULTS = ("Engine failure", "Wheel failure", "Control loss")
TEMPLATES = ("Belly landing", "Engine failure", "Partial gear", "Ditching", "Obstacle strike",
             "Control loss", "Ejection", "Asymmetric landing", "Heavy landing", "Crossing aircraft",
             "Combined faults", "Progressive pull", "Survival", "Rollover", "Debris watch")
CAMERAS = ("Auto", "Follow", "Orbit", "Fixed", "Free", "Cockpit")
ITEM = obj({
    "Kind": enum("Aircraft", "Vehicle", "Block"), "Key": TEXT,
    "X": num(-550, 550), "Y": num(0, 1500), "Z": num(-550, 550),
    "Pitch": num(-90, 90), "Yaw": num(-360, 360), "Roll": num(-180, 180),
    "Speed": num(0, 600), "Gear": BOOL, "Width": num(.5, 200), "Height": num(.5, 150),
    "Depth": num(.5, 200)}, ["Kind", "X", "Y", "Z"])
PLAN = obj({"Objects": array(ITEM, 1, 20), "Seconds": num(0, 180), "Rate": num(.05, 2), "Video": BOOL}, ["Objects"])
SETTINGS = obj({
    "Altitude": num(2, 2500), "SpeedKmh": num(0, 2500), "Pitch": num(-90, 90), "Descent": num(-90, 90),
    "Roll": num(-180, 180), "Yaw": num(-360, 360), "Fuel": num(0, 1), "Throttle": num(0, 1),
    "X": num(-10000, 10000), "Z": num(-10000, 10000), "GearDown": BOOL, "EngineOn": BOOL,
    "Duration": num(1, 180), "AutoSlow": BOOL, "TimeScale": num(.05, 2), "BuildLabel": {**TEXT, "maxLength": 96},
    "Environment": enum("Flat", "Obstacles", "Wall", "Ramp", "NativeWater", "NativeTerrain", "NativeRunway"),
    "PhysicsPreference": enum("Base", "New"), "Profile": enum("Lightweight", "Balanced", "Cinematic"),
    "Failure": enum("None", "Eject", *FAULTS), "FailureIndex": num(0, 127, True), "FailureAt": num(0, 180),
    "Record": BOOL, "RecordWidth": num(640, 3840, True), "RecordHeight": num(360, 2160, True),
    "RecordFps": num(10, 60, True), "CameraMode": enum(*CAMERAS, "Missile"),
    "CameraX": num(-2000, 2000), "CameraY": num(-2000, 2000), "CameraZ": num(-2000, 2000),
    "CollisionAngle": num(25, 180), "Equip": BOOL, "LiveryIndex": num(-1, 10000, True),
    "Weapons": array(TEXT, 0, 64), "MissileEnabled": BOOL, "MissileKey": TEXT, "MissileDistance": num(100, 10000),
    "MissileDelay": num(0, 180), "MissileBearing": num(0, 360), "MissileFromGround": BOOL,
    "Scene": {"type": "object", "description": "Crash Lab ScenePlan. Use Planes with Key, Speed in m/s and Path (X,Y,Z in metres ASL). Pilot -1. No Kelly."}
})
TRIAL = {"scenario_id": ID, "aircraft": TEXT, "template": enum(*TEMPLATES), "settings": SETTINGS}
TOOLS = {}


def tool(name, description, fields=None, required=()):
    TOOLS[name] = dict(name=name, description=description, inputSchema=obj(fields, required))


tool("capabilities", "Check the connected offline lab, available profiles, physics and encoder.")
tool("get_status", "Check live phase, simulation time, active job, batch progress and contacts.")
tool("get_request", "Read a previous request by its id. Pending is not success. Never resubmit a pending run.",
     {"id": ID, "wait": num(0, 15)}, ["id"])
tool("list_aircraft", "Find loaded aircraft by name/code. Set kind to Ground vehicle, Ship or All for other units. Use Key.",
     {**SEARCH, "kind": enum("Aircraft", "Ground vehicle", "Ship", "All")})
tool("list_mods", "List loaded BepInEx plugins, versions and declared dependencies. Data-only mods may not appear.", SEARCH)
tool("create_scenario", "Validate a new or modified trial without launching it. Reuse the scenario_id in this access session.", TRIAL)
tool("run_test", "Run one timed trial or prepare it for release. Defaults to a 5-second FS-20 test. Poll get_request by id for final take.",
     {**TRIAL, "prepare": BOOL})
tool("run_batch", "Run 1–25 timed tests serially. Poll get_request until the batch and all take reports are complete.",
     {"trials": array(obj(TRIAL), 1, 25)}, ["trials"])
tool("list_tests", "List completed take IDs from this access session only.", PAGE)
tool("inspect_structure", "Page through parts with body, recorded parent, separation and HP. Negative event times mean unobserved.",
     {**SEARCH, "take": TAKE}, ["take"])
tool("get_damage_report", "Get primary damage counts, investigation data for each vehicle, files and camera evidence.", {"take": TAKE}, ["take"])
tool("get_performance", "Get frame-time percentiles and impact windows. Video capture changes simulation cadence.", {"take": TAKE}, ["take"])
tool("detect_anomalies", "List review cues including bounds gaps and frame spikes. Not proof of a defect.",
     {**PAGE, "take": TAKE}, ["take"])
tool("compare_tests", "Compare two completed takes. Deltas are other minus take.", {"take": TAKE, "other": TAKE}, ["take", "other"])
tool("capture_view", "Capture the live 3D view to a PNG. Optional world XYZ offset from the lead in metres switches to Follow.",
     {"offset": array(num(-2000, 2000), 3, 3)})
tool("export_video", "Export a new silent H.264 MP4 from the main angle of a completed recorded take. Requires local FFmpeg.",
     {"take": TAKE}, ["take"])
tool("get_sandbox", "Read the current draft and its zero-based object slots.")
tool("sandbox_edit", "New creates a lead and block. Set replaces plan. Add and move take a complete item. Duplicate/remove/move require index. First item is aircraft. Speed m/s, XYZ metres, Y above floor. Seconds 0 means manual finish.",
     {"action": enum("new", "set", "add", "move", "duplicate", "remove", "close"), "aircraft": TEXT,
      "plan": PLAN, "index": num(0, 19, True), "item": ITEM}, ["action"])
tool("sandbox_run", "Prepare or launch the Sandbox. Restart saves the current sandbox run and spawns a fresh copy. Finish free play via control.",
     {"prepare": BOOL, "restart": BOOL})
tool("trigger_fault", "Issue a native fault to the indexed aircraft in the live Sandbox. Slots and components start at zero.",
     {"fault": enum(*FAULTS), "index": num(0, 19, True), "component": num(0, 127, True)}, ["fault"])
tool("control", "Control the offline trial. Use release after prepare, rate for 0.05–2x, camera with mode, layout or view for Sandbox.",
     {"action": enum("release", "pause", "resume", "finish", "cancel-batch", "rate", "camera", "layout", "view"),
      "rate": num(.05, 2), "mode": enum(*CAMERAS)}, ["action"])


def validate(value, spec, path="arguments"):
    kind = spec["type"]
    types = {"string": (str,), "number": (int, float), "integer": (int,), "boolean": (bool,), "object": (dict,), "array": (list,)}
    if type(value) not in types[kind]:
        raise ValueError(f"{path} expects {kind}")
    if kind == "object":
        for key in spec.get("required", []):
            if key not in value:
                raise ValueError(f"Missing {path}.{key}")
        for key, val in value.items():
            if key.startswith("$"):
                raise ValueError("Metadata keys are unsupported")
            if "properties" in spec:
                if key not in spec["properties"]:
                    raise ValueError(f"Unknown {path}.{key}")
                validate(val, spec["properties"][key], f"{path}.{key}")
    elif kind == "array":
        if not spec["minItems"] <= len(value) <= spec["maxItems"]:
            raise ValueError(f"Invalid length for {path}")
        for i, val in enumerate(value):
            validate(val, spec["items"], f"{path}[{i}]")
    elif kind == "string":
        if (len(value) > spec.get("maxLength", 200) or ("enum" in spec and value not in spec["enum"]) or
                not re.fullmatch(spec.get("pattern", ".*"), value) or "\x00" in value):
            raise ValueError(f"Invalid value for {path}")
    elif kind in ("number", "integer") and not spec["minimum"] <= value <= spec["maximum"]:
        raise ValueError(f"Out of bounds: {path}")


def encode(value):
    return json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(",", ":"))


def read(path):
    if path.is_symlink() or path.stat().st_size > 4194304:
        raise ValueError("Unexpected session file")
    for attempt in range(4):
        try:
            return json.loads(path.read_text(encoding="utf-8-sig"))
        except PermissionError:
            if attempt == 3:
                raise
            time.sleep(.02)


def fail(error, uid=None):
    return {"status": "failed", "error": str(error), "id": uid}


def connect(home):
    try:
        info = read(home / "active.json")
        key = info["session"]
        validate(key, ID, "session")
        root = home / key
        if root.resolve() != home.resolve() / key:
            raise ValueError("Unexpected link in agent path")
        for name in ("in", "out"):
            if (root / name).resolve() != root.resolve() / name:
                raise ValueError("Unexpected link in queue")
        live = read(root / "session.json")
        if (live.get("session") == key and live.get("protocol") == 1 and live.get("enabled") is True
                and abs(time.time() - live["heartbeat"]) < 25):
            return root
    except FileNotFoundError:
        pass
    raise RuntimeError("No active session. Open CRASH LAB offline and switch Agents on in Lab tools or Sandbox.")


def wait_for(root, uid, seconds):
    end = time.monotonic() + seconds
    result = {"id": uid, "session": root.name, "status": "queued"}
    file = root / "out" / (uid + ".json")
    while True:
        if file.exists():
            result = read(file)
            if result["id"] != uid or result["session"] != root.name:
                raise ValueError("Mismatched job receipt")
            if result["status"] not in ("accepted", "running"):
                return result
        elif not (root / "in" / (uid + ".json")).exists():
            if file.exists():
                continue
            return fail("Unknown request in this session", uid)
        if time.monotonic() >= end:
            return result
        info = read(root / "session.json")
        if not info["enabled"] or abs(time.time()-info["heartbeat"]) >= 25:
            return {"id": uid, "status": "disconnected", "error": "Session ended or stalled. Do not resend automatically."}
        time.sleep(.10)


def call(home, name, arguments, wait=2):
    uid = None
    try:
        if name not in TOOLS:
            raise ValueError("Unknown tool. Use tools for discovery.")
        validate(arguments, TOOLS[name]["inputSchema"])
        root = connect(home)
        if name == "get_request":
            uid = arguments["id"]
            return wait_for(root, uid, arguments.get("wait", 0))
        uid = uuid.uuid4().hex
        data = encode({"session": root.name, "id": uid, "expires": int(time.time())+60, "name": name, "arguments": arguments}).encode()
        if len(data) > 262144:
            raise ValueError("Request exceeds 256 KiB")
        inbox = root / "in"
        if sum(1 for _ in inbox.glob("*.json")) >= 32:
            raise RuntimeError("Lab queue is full")
        tmp = inbox / (uid + ".tmp")
        with tmp.open("xb") as stream:
            stream.write(data)
        tmp.rename(tmp.with_suffix(".json"))
        return wait_for(root, uid, wait)
    except (ValueError, OSError, RuntimeError, KeyError, TypeError) as e:
        return fail(e, uid)


def write(value):
    sys.stdout.buffer.write((encode(value)+"\n").encode("utf8"))
    sys.stdout.buffer.flush()


def unsuccessful(reply):
    return reply["status"] in ("failed", "disconnected", "cancelled")


def serve(home, mcp):
    initialized = False
    for raw in sys.stdin.buffer:
        request_id = None
        def error(code, message):
            write({"jsonrpc": "2.0", "id": request_id, "error": {"code": code, "message": message}})
        try:
            if len(raw) > 1048576:
                raise ValueError("Message above 1 MiB")
            msg = json.loads(raw)
            if not isinstance(msg, dict):
                raise ValueError("Expected one JSON object")
            if not mcp:
                write(call(home, msg.get("name"), msg.get("arguments", {})))
                continue
            request_id = msg.get("id")
            method = msg.get("method")
            if msg.get("jsonrpc") != "2.0" or not isinstance(method, str):
                error(-32600, "Invalid JSON-RPC request")
                continue
            if "id" not in msg:
                continue
            params = msg.get("params", {})
            if not isinstance(params, dict):
                raise ValueError("Expected named parameters")
            if method == "initialize":
                protocol = params.get("protocolVersion")
                result = {"protocolVersion": protocol if protocol in PROTOCOLS else PROTOCOLS[0],
                          "capabilities": {"tools": {"listChanged": False}},
                          "serverInfo": {"name": "jpt-crash-lab", "version": VERSION},
                          "instructions": "Offline only. Start with capabilities. Queued, accepted and running need get_request(id) before claiming success. Do not replay a pending command."}
                initialized = True
            elif method == "ping":
                result = {}
            elif not initialized:
                error(-32002, "Initialize first")
                continue
            elif method == "tools/list":
                result = {"tools": list(TOOLS.values())}
            elif method == "tools/call":
                if params.get("name") not in TOOLS:
                    error(-32602, "Unknown tool")
                    continue
                fields = params.get("arguments", {})
                early = params["name"] in ("run_test", "run_batch", "sandbox_run", "export_video") or (
                    params["name"] == "control" and isinstance(fields, dict) and fields.get("action") == "release")
                response = call(home, params["name"], fields, wait=.30 if early else 2)
                result = {"content": [{"type": "text", "text": encode(response)}], "isError": unsuccessful(response)}
                if protocol not in ("2024-11-05", "2025-03-26"):
                    result["structuredContent"] = response
            else:
                error(-32601, "Unknown method")
                continue
            write({"jsonrpc": "2.0", "id": request_id, "result": result})
        except (ValueError, KeyError, TypeError, RecursionError) as exc:
            if mcp:
                error(-32700 if isinstance(exc, json.JSONDecodeError) else -32602, str(exc))
            else:
                write(fail(exc))


def main():
    default = Path(os.getenv("LOCALAPPDATA") or Path.home()/"AppData"/"Local")/"JpT-Crash-Lab"
    parser = argparse.ArgumentParser(description="Jp.T Crash Lab offline automation")
    parser.add_argument("--home", type=Path, default=default, help="Agent directory override for a private QA session")
    parser.add_argument("--wait", type=float, default=5, help="Wait up to 0–600 seconds for a receipt, default 5")
    parser.add_argument("command", choices=["tools", "mcp", "json", *TOOLS])
    parser.add_argument("args", nargs="?", default="{}", help="JSON object, or - for stdin")
    options = parser.parse_args()
    if not 0 <= options.wait <= 600:
        parser.error("Invalid wait time")
    if options.command == "tools":
        write({"version": VERSION, "tools": list(TOOLS.values())})
    elif options.command in ("mcp", "json"):
        serve(options.home, options.command == "mcp")
    else:
        try:
            fields = json.loads(sys.stdin.buffer.read(262145) if options.args == "-" else options.args)
            reply = call(options.home, options.command, fields, options.wait)
        except (ValueError, RecursionError) as exc:
            reply = fail(exc)
        write(reply)
        if unsuccessful(reply):
            return 1
        if reply["status"] != "completed":
            return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
