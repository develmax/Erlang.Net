# Part 2671 validation

Windows x64, .NET SDK 10.0.400, OTP 29.2.1, VS 2026 Community and VS Code. Local package feed and isolated editor profiles. No public publication or user profile installation.

## Evidence

| Group | PASS lines | Evidence |
| --- | ---: | --- |
| Per-process DAP on CLR and BEAM-on-.NET | 8 | [Processes](processes.txt) |
| Single and mixed engines, stepping, conditions, watch paths, references, publish | 49 | [Debug](debug.txt) |
| Native VS windows and editor | 12 | [Visual Studio](vs2026.txt) |
| VS Code extension host | 20 | [VS Code](vscode.txt) |
| Exact debugger preview source from SDK | 16 | [Deep and shared values](stress.txt) |
| VS Code deterministic scheduling | 3 | [Preview scheduling](scheduling.txt) |
| Shared language server | 37 | [Language](language.txt) |

## Process load and safety

The app creates 2,000 actors parked in receive, a parent and a registered worker. After warmup the Python client times ten successive DAP threads requests with perf_counter, including pipe transport, serialization and JSON parsing. Mean round trip for 2,002 entries was 12.7 ms on CLR and 10.2 ms on BEAM-on-.NET. This measures enumeration on this machine. It does not measure all-runnable throughput, graphical rendering of 2,002 stacks, or relative slowdown against uninstrumented execution.

Repeated mailbox reads leave the queued message for the application. The test checks link, monitor, ancestry and parent group, process paging, PID plus thread conditions, message history, separate stops and preserved child frame after resuming the parent. It probes expired frames and absent threads. Both programs finish through selective receive and monitor DOWN. No global message recording runs by default. History follows only a mailbox opted in via expansion, until process exit. An attached debugger can change scheduling and a breakpoint can affect application timeouts.

The SDK rejects packing or publishing instrumented code. Normal CLR and BEAM outputs still run after a debug build. Tail calls keep depth two at the conditional stop after 19,998 iterations. The isolated harness processed 6,000 previews in 15 ms. Fast stop/resume and hover-only idle scheduling produced no extension preview requests in the mock.

## Editor coverage

An initial automation run timed out while polling GetExpression although Locals displayed N. The final run reads the selected frame locals directly, activates the source before Add Watch, and waits for breakpoint cleanup. Visual Studio automation checks native TreeGrid rows for Args and N in Autos, Acc in Locals and N after Add Watch in Watch 1, with N=20000 verified through the debugger at the included source. VS Code exercises the real hover provider, its setting, default inline state and distinct token categories. Native tooltips, perceptual contrast across custom themes, other numbered Watch panes and high-load UI responsiveness were not measured. The process load test uses DAP directly.

## Artifacts and checks

[Package hashes](packages.json) cover both VSIX files, Runtime.Core, SDK and the unchanged analysis library. The VSIX files agree on 96 server files. Compared 94 shared SDK payloads and verified the four debug templates, editor sources, extension assembly and runtime binary. The first comparison caught a stale copy of Erlang.Runtime.dll in the language server output. Rebuilt with the current runtime and verified again.

The Mailbox.cs binding change covers only three internal callback setters for on-demand tracing. No MFA classification was upgraded. [Current source bindings](bindings.json) and regenerated readiness use existing runtime test evidence. This is a scoped validation, not a fresh full repository or hosted CI run.

## Reproduction

Use a fresh working directory for each run and the same local feed for all components. The VS script requires the dedicated test instance described in the [SDK guide](../../ERLANG_SDK.md).

```powershell
./tools/validate-erlang-processes.ps1 -Feed $feed -Work "$work/actors" -Workers 2000
./tools/validate-erlang-debug.ps1 -Feed $feed -Work "$work/debug" -Python py
./tools/validate-erlang-values.ps1 -Feed $feed -Work "$work/stress"
node tools/validate-erlang-previews.js
./tools/validate-erlang-ide.ps1 -Feed $feed -Work "$work/editor"
./tools/validate-erlang-visualstudio.ps1 -ProcessId $testInstance -Sample $sample -IntelliSense
py -3 tools/validate-erlang-language.py --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --erlc "$otp/bin/erlc.exe" --package-project $legacy
```
