# Part 2670 validation

Windows x64, .NET SDK 10.0.400, OTP 29.2.1, Visual Studio 2026 Community and VS Code. Isolated local package feed and editor test profiles. The compiler, language server and SDK built in Release without warnings or errors. Scoped source layout passed. The 142 checks below count individual PASS lines, including repeated checks for different backends and project layouts.

| Group | Checks | Evidence |
| --- | ---: | --- |
| DAP, mixed modules, project reference, publish and normal execution | 49 | [Debugger](debug.txt) |
| Exact debug preview source extracted from the SDK package | 16 | [Stress](stress.txt) |
| Deterministic editor scheduling and decoration colors | 3 | [Scheduling](scheduling.txt) |
| VS Code extension host | 20 | [VS Code](vscode.txt) |
| VS 2026 editor, debugger and language integration | 17 | [Visual Studio](vs2026.txt) |
| Shared language server including compatibility checks | 37 | [Language](language.txt) |

## Safety evidence

The isolated [preview harness](../../../tools/validate-erlang-values.ps1) constructed a 100,000-deep tuple, a list of 100,000 elements, a shared tuple graph with three references per level, a nested map, an 8 MiB binary and a 100,001-bit integer. No stack overflow occurred. The last Release run measured 13 ms for 6,000 warmed preview calls on this machine. That excludes fixture creation, protocol traffic and UI rendering. It is a local observation without a timing threshold. The harness also followed 257 pages using flat references.

The [scheduling test](../../../tools/validate-erlang-previews.js) simulated 10,000 immediately resumed stops and checked the absence of variable requests. It also covered a late response, process changes and new, changed and unchanged previews. No code is injected by the editors. The compiler emits record layouts alongside existing debug probes. Debug builds retain their normal instrumentation cost.

The adapter integration retrieved record fields and a nested map containing <<255,5:3>> on CLR, BEAM and mixed paths. It checked stable stack frame identifiers, child paging, ordinary output after debugging and the pack and publish protections. The original tuple-only fixture was also exercised during development. The first record probe expected a plain index. The final test checks both the position and the field name.

The original Visual Studio test profile had a stale component catalog. Rebuilt the catalog in the dedicated profile and checked inline adornments through their accessible text on .erl and .hrl. The Visual Studio report combines 13 checks from the main run and four from the resumed editor check. Automation timed out activating quick actions during the unrelated callback test. The focused run used the active fixture and reacquired the document for the edit. The entire sequence was not rerun after this last script adjustment. The settings dialog exposed all four switches and three color inputs. It was closed without changing saved preferences. The VS Code test reads Markdown content through its value property and checks that disabling tips removes the live preview. The tests do not independently inspect every theme, pixel color or interactive tree expansion. General application latency, concurrent process stress and full Runtime regression were outside this local check.

## Reproduction

Use a fresh local feed and work folder. Set $otp to the reference installation. Set $legacy and $poly to restored consumer directories from the PLT and polymorphism fixtures. For the final script start the dedicated ErlangNetValidation experimental instance with a fresh compiler debug sample and insight.erl as described in the [SDK guide](../../ERLANG_SDK.md#debugger-previews-and-colors).

```powershell
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
./tools/validate-erlang-values.ps1 -Feed $feed -Work "$work/stress"
node tools/validate-erlang-previews.js
./tools/validate-erlang-debug.ps1 -Feed $feed -Python py -Work "$work/debug"
./tools/validate-erlang-ide.ps1 -Feed $feed -Work "$work/editor"
py -3 tools/validate-erlang-language.py --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --erlc "$otp/bin/erlc.exe" --package-project $legacy
./tools/validate-erlang-visualstudio.ps1 -ProcessId $testInstance -Sample $sample -IntelliSense -Semantics -PackageProject $legacy -PolymorphicProject $poly
```

[Archive digests](packages.json) cover the SDK, both VSIX files and the unchanged standalone analysis library. Verified the extension sources, VS assembly and debugger templates against the archives, 96 matching server files and 94 matching SDK payloads. [Raw binding checks](bindings.json) passed. Readiness reuses previous runtime evidence. No full solution rebuild, hosted CI or public release.
