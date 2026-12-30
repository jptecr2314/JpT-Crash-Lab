---
name: jpt-crash-lab
description: Operate an authorized, offline Jp.T Crash Lab session through MCP or the bundled Python CLI. Create and compare trials, inspect damage and contacts, run a sandbox and return evidence for Nuclear Option mods.
---

# Jp.T Crash Lab

Prefer the registered MCP tools. If only a shell is available, run `python -B crashlab.py tools` next to this file. A call is `python -B crashlab.py TOOL JSON_OBJECT`. Use `-` for a JSON object on stdin. Use only an authorized session. Never enable access, restart the game, change mods, or replace the player's work implicitly.

## First inspection

1. Request `capabilities` and `get_status`. If unavailable, the player must open the offline lab and switch on Agents. Wait if another experiment owns the lab.
2. Discover exact keys through `list_aircraft` and plugin versions through `list_mods`. Keys are case sensitive. Record a build label and the active mod set. A missing vehicle or disabled encoder needs attention before launching a dependent trial.
3. Use `create_scenario` to check the setup. Example input for a short test is `{"aircraft":"SmallFighter1","template":"Debris watch","settings":{"Duration":4,"BuildLabel":"A","Record":false}}`.
4. Pass its `result.scenario_id` to `run_test`. Use `prepare:true` to inspect before release. Capture with `capture_view` while armed, then call `control` with `{"action":"release"}`. Use the release job to obtain the completed take.
5. For any queued, accepted or running response call `get_request` with `{"id":"<id>","wait":5}` until a terminal status. Never resubmit a pending request. A finished prepare with phase Armed is a staged vehicle. Check for phase Complete and the take ID before reporting a completed trial. If disconnected, inspect the session before retrying.
6. Request `get_damage_report`, `get_performance`, `detect_anomalies` and small pages of `inspect_structure`. Use `take` IDs returned by this session. Cite evidence paths. Separate confirmed detachments, inherited events, missing parts and joint notifications. Bounds gaps and frame spikes require review.
7. Compare similar conditions. Use `run_batch` for 1–25 timed cases and `compare_tests` on two results. Deltas are second minus first. Keep video off for live timing. Report capture cadence separately from real time.

## Sandbox

Read `get_sandbox` before editing. Save a copy of the plan for a retry. `sandbox_edit` accepts a full plan or individual edits. Use zero-based slots, including blocks. The first slot is the lead. Native failure components are also zero-based. Use `sandbox_run`, `control`, `trigger_fault`, then `control` with `{"action":"finish"}` for a free run. A restart saves the previous sandbox trial and launches a fresh instance. Reconcile both job IDs. Read the enclosed README for units, controls and limits.

Both physics preferences use the native game in 0.7.5. The bridge provides no command for arbitrary code, installation or publishing. Editing a mod is a separate task in its authorized development copy.
