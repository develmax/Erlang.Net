# Part 2672 validation

Windows x64, .NET SDK 10.0.400, OTP 29.2.1. Installed local extensions in isolated VS 2026 Community and VS Code test profiles. Local feed with the current SDK and unchanged Runtime.Core. No marketplace or NuGet publication.

| Checks | PASS lines | Evidence |
| --- | ---: | --- |
| CLR and BEAM-on-.NET with 2,002 actors per run | 10 | [Process load](processes.txt) |
| Debug adapter, mixed modules, references, tail calls and normal publish | 49 | [Regression](debug.txt) |
| Native VS windows and editor on both engines | 14 | [Visual Studio](vs2026.txt) |
| VS Code extension host, named palettes and process view activation | 23 | [VS Code](vscode.txt) |
| Search, filters, cyclic parents and depth guard | 3 | [Tree](tree.txt) |
| Deferred display of debugger values | 3 | [Scheduling](previews.txt) |

## Observations and limits

The load test spawns 2,000 actors waiting for messages, a registered worker and the parent. Two snapshots separated by 5.1 seconds detect an unchanged receive probe with queued mail. An idle empty receive and an intentionally paused process are excluded. The worker's parent, thread, queued message and eventual selective receive are checked. Reported timings are for the previous DAP threads request only. These checks do not measure all-runnable throughput, tree rendering latency or prove deadlock detection.

Activated the toolbar in the VS test profile and inspected the rendered buttons, function selector and source after switching Dark → Light → Dark without restarting. The first tree inherited a black foreground on a dark background. Applied a dynamic item style and confirmed readable rows. Verified the VS preset picker changes all six dark and light color fields from Harbor to Orchard without saving. A transient COM rejection on the transition from CLR to BEAM was addressed by waiting for source activation. Native automation expands the paused main process and its mailbox and checks native variable windows on both engines. VS Code tests request the process view through the refresh command on both backends and switch built-in and personal palettes without changing token counts. The native editor test leaves the user's saved color settings untouched. Custom registry persistence, third-party themes, high contrast, and simultaneous launches in one IDE were not validated end to end.

[Artifact digests](packages.json) include both extension archives, SDK and unchanged supporting packages. Compared the 96 shared server files, 94 common SDK payloads, the VS assembly, JS sources, debug templates and entry point. [Source bindings](bindings.json) and readiness use existing runtime evidence. This is scoped local validation, not a full repository test or hosted CI run.

## Reproduction

Use a new work directory for each command. The native test needs the dedicated experimental profile and example described in the [SDK guide](../../ERLANG_SDK.md).

```powershell
./tools/validate-erlang-processes.ps1 -Feed $feed -Work "$work/actors" -Workers 2000
./tools/validate-erlang-debug.ps1 -Feed $feed -Work "$work/debug" -Python py
./tools/validate-erlang-ide.ps1 -Feed $feed -Work "$work/editor"
./tools/validate-erlang-visualstudio.ps1 -ProcessId $testInstance -Sample $sample -IntelliSense
node tools/validate-erlang-process-view.js
node tools/validate-erlang-previews.js
```
