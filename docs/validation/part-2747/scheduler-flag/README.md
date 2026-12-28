# Dirty CPU scheduler controls

Run from the repository root after applying the scheduler patch. Keep the sibling `managed/NoOriginal.targets`.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe
```

The runner checks OTP 29.2.1, compiles the small caller with that installation and creates isolated output, fixture and log directories below artifacts. .NET replay has no OTP variables or PATH entries. The strict build has no BEAM engine, retained helpers or BEAM files and checks the runtime guard. The separate mixed build uses the same BEAM caller as OTP and records its source.

| OTP flags | Normal | Dirty CPU | Dirty I/O | .NET replay |
| --- | ---: | ---: | ---: | --- |
| `+S 1:1 +A 1` | 1 | 1 | 10 | Strict |
| `+S 2:2` | 2 | 2 | 10 | Strict and mixed |
| `+S 2:2 +SDcpu 1:1 +SDio 1` | 2 | 1 | 1 | Strict default worker settings and mixed |
| `+S 4:4 +SDcpu 3:3 +SDio 2` | 4 | 3 | 2 | Strict |
| `+S 4:4 +SDcpu 4:4 +SDio 2` | 4 | 4 | 2 | Strict |

ProcessRuntimeOptions and RuntimeLibraryStartupOptions retain one dirty CPU and one dirty I/O worker by default. Use DirtyCpuSchedulerCount and DirtyIoSchedulerCount to match a particular OTP configuration. The CPU pool starts online, has at least one worker and cannot exceed the normal scheduler capacity or 1024.

Each profile checks 29 calls in order. Valid writes return the prior requested count. Invalid writes preserve state and have the same error class, reason and erlang:system_flag frame. The oracle waits for the expected online state according to OTP-29.2.1 erts_set_schedulers_online before capturing it. The runtime also has a bounded wait for its independently observed current count. Normal scheduler changes use both integer percentage truncations, including same-count requests. The harness restores the original counts and checks CPU and I/O microstate IDs, wall time scheduler IDs, nonnegative times with active bounded by total, and queue list dimensions before, during and after parking. Absolute timing and transient sequences depend on the host.

The permanent managed tests also hold two real CPU workers, request suspension while they remain busy, verify a queued CPU job cannot run on an offline lane, verify separate I/O progress and wake that same CPU lane. Other cases cover scheduling blocks, invalid configuration and shutdown after a failure starting the second CPU worker. No external native callback library is required.
