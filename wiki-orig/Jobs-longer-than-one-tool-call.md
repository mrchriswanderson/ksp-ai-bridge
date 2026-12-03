# Jobs longer than one tool call

Claude's apps limit how long a single tool call may run (the desktop app has been reported to cut calls at about a minute), and a Mun transfer takes longer than that. Three things keep that from mattering:

* **Flight plans.** `ksp_flight_plan` hands the game a list of steps ("launch, reach orbit, transfer, capture, save") and the plugin runs them one after another by itself. Nothing is waiting on a call.
* **A measured call budget.** The server does not guess the limit. It starts at a safe 45 seconds, tries longer waits when nothing is at stake, notices when the client cancels or abandons a call, and remembers the result per client in `PluginData/mcp_call_limits.json`. `ksp_wait` accepts timeouts up to an hour and simply returns "call again" at the measured budget. `ksp_call_limit` shows or re-measures it.
* **A raised ceiling where the client allows it.** `setup.sh` writes `"timeout": 3600000` for the server in `.mcp.json`, and for clients with a shell there is `python3 mcp/ksp_mcp.py wait '{"sequence_done": true}' 1800`, which blocks in the background until the game reports the condition.

## Watching values through a wait (since 0.10.0)

An AI is slow beside a rocket and hears nothing between its calls. kRPC's answer for its clients is streams: a value the client asked to watch, sent each tick. The bridge's is `watch` on `ksp_wait`: name the values, and the reply brings back how each went through the wait, not only where it ended:

```
ksp_wait {"until": {"apoapsis_above": 80000}, "timeout_s": 300, "watch": ["altitude", "apoapsis", "pitch", "dynamic_pressure"]}
```

gives, besides the usual reply, `"watched": {"t_s": [0, 7.4, ...], "altitude": [...], "apoapsis": [...], ...}`: game seconds from the first sample, at most 120 samples (the wait over 40 apart unless `every_s` says otherwise; past 120, evenly thinned), across however many slices the server split the wait into. A value that does not apply (the apoapsis on an escape path, the distance to a target with none) is null. The values: altitude, height (above the ground), surface_speed, orbital_speed, vertical_speed, apoapsis, periapsis, time_to_apoapsis, time_to_periapsis, mach, dynamic_pressure (kPa), throttle, thrust (kN), mass (t), pitch, heading, roll, g_force, distance_to_target, relative_speed, dv_left. An unknown name is refused with the list.
