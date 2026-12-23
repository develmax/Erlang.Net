# Part 2673 validation

Local Windows x64, .NET SDK 10.0.400, OTP 29.2.1 baseline, isolated VS 2026 Community and VS Code profiles. PASS counts include the same scenario on different engines.

| Checks | PASS lines | Evidence |
| --- | ---: | --- |
| CLR and BEAM-on-.NET, 2002 instrumented processes each | 12 | [Processes](processes.txt) |
| Debug adapter, mixed modules, references, tail calls and publish | 49 | [Regression](debug.txt) |
| VS native windows including Observer | 16 | [VS](vs2026.txt) |
| VS Code host and observer refresh on each engine | 25 | [VS Code](vscode.txt) |
| Script-free rendering, label escaping and hidden panel scheduling | 2 | [View harness](webview.txt) |
| Populated ETS and retained heap growth | 2 | [Metrics](ets.txt) |
| Cold hybrid consumer and published execution | 2 | [NuGet](hybrid.txt) |

## Scope

The process fixture requests 62 observations and checks that nine series keep at most 60 entries. It checks the managed heap, process count, message backlog, occupancy bounds, empty ETS and normal selective receive completion. Timings in that log measure thread enumeration, not Observer overhead. No claim of zero overhead or all-runnable throughput.

The first attempt to create an ETS table in the bare debug fixture returned undef. That host does not select the ETS library. A separate C# test uses the current runtime package, explicitly registers ETS and compiles the exact observer logic from the SDK archive. It inserts six objects, verifies the reported table owner, growth warning and unchanged table size. The synthetic test retains 3 MiB per interval and forces four collections in the application only. It checks the retention warning without an additional full GC during sampling. The observer does not diagnose root causes or inspect ETS payloads.

VS automation checks the visible memory, scheduler, mailbox and ETS labels. Verified live updates separately in the VS profile. After an initial selector collision, automation targets toolbar buttons by class. The VS Code extension host checks the sample command. A deterministic webview harness exercises SVG generation, escaping and timer cancellation. No pixel-level or sustained-load benchmark in VS Code.

Compared all 130 package IDs in the preceding and current feeds. Only Erlang.Net changed to Erlang.Net.Hybrid. Both metapackages depend on Erlang.Net.CSharp 0.1.0. A cold consumer used only the new metapackage, compiled arithmetic.erl and called double(21) from published C# without shipping the compiler. [Package hashes](packages.json) include the two extensions, SDK, Runtime.Core, hybrid package and analysis dependency. Verified 96 matching server files, 94 shared SDK files and current editor and debugger sources. [Raw bindings](bindings.json) and regenerated readiness use existing runtime evidence. No full repository run, hosted CI or public package publication.

## Reproduction

Use fresh work folders. The VS test requires the dedicated experimental instance from the [SDK guide](../../ERLANG_SDK.md).

```powershell
./tools/validate-erlang-processes.ps1 -Feed $feed -Work "$work/actors" -Workers 2000
./tools/validate-erlang-observer.ps1 -Feed $feed -Work "$work/observer"
node tools/validate-erlang-observer.js
./tools/validate-erlang-hybrid.ps1 -Feed $feed -Work "$work/consumer"
./tools/validate-erlang-debug.ps1 -Feed $feed -Work "$work/debug" -Python py
./tools/validate-erlang-ide.ps1 -Feed $feed -Work "$work/editor"
./tools/validate-erlang-visualstudio.ps1 -ProcessId $testInstance -Sample $sample -IntelliSense
```
