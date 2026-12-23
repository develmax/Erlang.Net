# Part 2666 validation

Windows x64, SDK 10.0.400, OTP 29.2.1, Visual Studio 2026 Community 18.11 and VS Code. The package source was a local copy of the part 2665 feed with a newly packed SDK. Tests used isolated caches and editor profiles.

## Results

| Area | Checks | Evidence |
| --- | ---: | --- |
| Shared language service | 34 | [Protocol and reference checks](language.txt) include unsaved transitive updates, clause guards, tuples, lists, literal maps, arithmetic, contracts, recursive widening and loose files inside projects. |
| VS Code | 15 | [Extension host](editorfinal.txt) inferred a remote parameter pattern without a spec. |
| Visual Studio 2026 | 11 | [Desktop host](semantic-vs.txt) showed an inferred remote return warning alongside missing callbacks. Applying the callback action preserved the independent warning. Replacing the call with 42 cleared it. OTP erlc -Werror accepted the saved file. |
| Desktop MSBuild and EUnit | 2 | [Templates](vtest.txt) built and both EUnit tests passed. |
| Debugger | 39 | [CLR, BEAM and mixed sessions](debug.txt) include stepping, variables, tail calls, exceptions and publish separation. |
| Packaged SDK | 10 | [Build and reference tests](ci.txt) cover warnings, errors, opt-out, standalone target, invalid mode, header recovery, clean publish and cache invalidation. |

[Package fingerprints](packages.json) compare all 95 server files between the extensions and the 93 shared files in the SDK, including the analyzer, compiler, callback catalog and headers. The SDK omits the interactive completion catalog and already includes the upstream license. The debugger and template tests ran before the final loose-file workspace fix. That fix affects interactive document opening only. Both editor hosts, the protocol checks and packaged analysis tests ran against the final build.

## Reference comparison

The [three-module fixture](../../../tools/validate-erlang-analysis.ps1) builds debug-info BEAM files with installed erlc. OTP Dialyzer 6.1 uses a disposable minimal PLT containing erlang.beam. The PLT build warns about omitted dependencies, so accept exit 2 only with an actual PLT and require the expected diagnostics on a separate run. The [OTP output](dialyzer.txt) and [SDK SARIF](warning.sarif) agree on the following five failures. URIs in the archived report are relative to the fixture. Original SDK output uses absolute file URIs.

| Problem | OTP line | SDK line | SDK code |
| --- | ---: | ---: | --- |
| Guarded integer function called with bad through another module | 3 | 3 | ERL1006 |
| Declared integer result versus inferred atom | 4 | 5 | ERL1001 |
| Impossible case pattern | 6 | 6 | ERL1009 |
| Atom used in arithmetic | 7 | 7 | ERL1008 |
| Recursive return incompatible with spec | 8 | 9 | ERL1001 |

OTP also reports two functions without a local return. The SDK reports the failing operations. This comparison establishes neither full success-typing equivalence nor a general false-positive rate. No PLT is read in the SDK. The SDK updates its clean marker only after rechecking input digests. [Clean replay](repeat.sarif) and [strict failure after changing source with a preserved timestamp](invalidated.sarif) exercise cache behavior.

## Reproduction

Use a restored tree. Set Feed to the absolute local feed and OtpRoot to the installed OTP directory. Each test creates a disposable work directory. Run editor sessions serially if they compete for focus.

```powershell
dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q
dotnet build src/Integration/Erlang.LanguageServer --no-restore -c Release -m:1 -p:BuildProjectReferences=false
dotnet pack src/Integration/Erlang.Net.Sdk --no-restore -c Release -m:1 -p:BuildProjectReferences=false -o $Feed
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
py -3 tools/validate-erlang-language.py --erlc "$OtpRoot/bin/erlc.exe"
py -3 tools/validate-erlang-language.py --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --erlc "$OtpRoot/bin/erlc.exe"
pwsh -NoProfile -File tools/validate-erlang-analysis.ps1 -Feed $Feed -OtpRoot $OtpRoot
pwsh -NoProfile -File tools/validate-erlang-ide.ps1 -Feed $Feed
pwsh -NoProfile -File tools/validate-erlang-debug.ps1 -Feed $Feed -Python py
pwsh -NoProfile -File tools/validate-erlang-vs2026.ps1 -Feed $Feed
```

Follow the [desktop fixture setup](../part-2664/README.md) with a fresh copy of SdkCompilerDebug, insight.erl and the new server folder in the dedicated ErlangNetValidation profile. The test creates inferred.erl and semantic.erl.

```powershell
pwsh -NoProfile -File tools/validate-erlang-visualstudio.ps1 -ProcessId $TestId -Sample $Sample -IntelliSense -Semantics
& "$OtpRoot/bin/erlc.exe" -Werror -o $Sample "$Sample/semantic.erl"
py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output artifacts/otp2666/bindings.json
dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2666/readiness
```

## Recovery and boundaries

Removed duplicate dependency metadata during packing. Verified cache hits via SARIF because ordinary MSBuild verbosity hid the tool message. The first VS Code harness expected the previous count of 14 checks. Updated it to require the new fifteenth assertion. The first Visual Studio run could only see callback warnings when opened from src without a project root. Added nearest-project discovery, a regression test and a fresh desktop run.

A second build exposed a test race between creating a provider and indexing a file notification. Create contract fixtures before initialization, keeping the independent file creation and deletion test. The final 34 checks passed on both the solution build and the staged Visual Studio server. Count them once. The full LSP suite requires the VSIX completion catalog. Running the interactive hover test directly from the SDK tool folder failed due to the intentionally absent otp.api.json. The SDK batch command does not use that file.

The [Release solution build](build.txt) completed with zero errors and zero warnings in 9m 58.84s. It started before the loose-file fix. The language server was rebuilt and packaged separately after that fix. Scoped C# layout verification passed. [5423 source bindings](bindings.json) checked. Rebuilt [readiness](../../MODULE_READINESS.md) using the existing 10746-test report and the unchanged part-2636-literals comparison. No new runtime export, full runtime rerun, external CI dispatch or package publication. See [configuration and limitations](../../ERLANG_SDK.md#static-analysis-in-the-sdk-and-ci).
