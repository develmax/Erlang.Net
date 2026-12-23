# Part 2667 validation

Windows x64 with .NET SDK 10.0.400, OTP 29.2.1, Visual Studio 2026 Community 18.11 and VS Code. Disposable editor profiles, isolated restore caches, private local feeds. No package publication or hosted CI dispatch.

## Results

| Area | Checks | Evidence |
| --- | ---: | --- |
| Persistent interfaces | 12 | [SDK and independent C# client](plt3.txt). Tests cover direct and transitive packages, warm summaries, editing a dependency, corrupt cache recovery, incompatible package format, aliases, callbacks, opaque types, provider removal and package layouts. |
| Shared language server | 35 | [Protocol](language.txt) includes package-only inference, hover and unsaved corrections. |
| VS Code | 16 | [Extension host](editor.txt) includes the restored application. |
| Visual Studio 2026 | 12 | [Desktop host](semantic-vs.txt) includes both source-free diagnostics in the Error List. |
| SDK and reference comparison | 10 | [Analysis regression](ci1.txt) includes strict CI, warning replay, timestamp-independent invalidation, clean publish, external headers and the five OTP Dialyzer fixture checks from [part 2666](../part-2666/README.md). |
| Debugger | 39 | [CLR, BEAM and mixed execution](debug.txt) including publication boundaries. |
| Desktop build and test | 2 | [MSBuild and EUnit](vtest.txt). |

The application references Test.Bridge only. Its restored graph contains Test.Numeric transitively. No dependency .erl files appear in the application or in Test.Numeric. The bridge returns an inferred atom from numeric:read/0. The client passes this through a helper to an integer guard and also calls a function with an incompatible explicit spec. ERL1006 and ERL1002 surface in the build and in both IDEs.

The [sample public projection](analysis.v1.json) is pretty-printed for inspection. The [original byte digests](interfaces.json) agree for Single, Unified and the Split catalog, Clr and Beam packages. Private function private_value/0 is absent. The public type count/0 is present while the opaque definition and optional callback are omitted. The [final SARIF run](consumer.sarif) shows three retained modules and one recomputed module. The application URI prefix is shortened for portability.

[Archive verification](packages.json) found 96 identical server files across the two extensions and 94 identical files in the SDK, including Erlang.Analysis.dll. The standalone nupkg contains the same assembly. The interactive catalog and extra license file are specific to the extension directory layout. No compiler, language server or SDK was required by the standalone consumer. Verified the application publish output contains no analyzer DLL or PLT files.

## Reproduction

Start with an existing local copy of the part 2666 package feed and restored solution prerequisites. Set Feed and OtpRoot to absolute paths. Use a fresh PltWork directory. Run the editor hosts serially if they compete for focus.

```powershell
dotnet restore src/Integration/Erlang.LanguageServer
dotnet restore src/Integration/Erlang.Net.Sdk
dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q
dotnet build src/Compiler/Erlang.Analysis --no-restore -c Release -m:1
dotnet build src/Integration/Erlang.LanguageServer --no-restore -c Release -m:1 -p:BuildProjectReferences=false
dotnet pack src/Compiler/Erlang.Analysis --no-build -c Release -o $Feed
dotnet pack src/Integration/Erlang.Net.Sdk --no-restore -c Release -m:1 -p:BuildProjectReferences=false -o $Feed
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
pwsh -NoProfile -File tools/validate-erlang-plt.ps1 -Feed $Feed -Work $PltWork
$App = Join-Path $PltWork app
py -3 tools/validate-erlang-language.py --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --package-project $App --erlc "$OtpRoot/bin/erlc.exe"
pwsh -NoProfile -File tools/validate-erlang-analysis.ps1 -Feed $Feed -OtpRoot $OtpRoot
pwsh -NoProfile -File tools/validate-erlang-ide.ps1 -Feed $Feed -PackageProject $App
pwsh -NoProfile -File tools/validate-erlang-debug.ps1 -Feed $Feed -Python py
pwsh -NoProfile -File tools/validate-erlang-vs2026.ps1 -Feed $Feed
```

Follow the [desktop host setup](../part-2664/README.md) with a fresh SdkCompilerDebug sample and the staged server in the dedicated ErlangNetValidation profile. The desktop and protocol checks opened the prior successful isolated consumer fixture with the same format and library sources. The final SDK fixture was recreated independently, including the additional layout assertions.

```powershell
pwsh -NoProfile -File tools/validate-erlang-visualstudio.ps1 -ProcessId $TestId -Sample $Sample -IntelliSense -Semantics -PackageProject $App
py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output artifacts/otp2667/bindings.json
dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2667/readiness
```

## Scope

The [solution build](build.txt) began during development. The final scoped build, packaged binaries and focused tests cover the final analysis changes. Scoped C# layout checks and [5423 source bindings](bindings.json) passed. Regenerated [readiness](../../MODULE_READINESS.md) from the existing 10746-test report with part-2636-literals as the comparison snapshot. No full runtime suite rerun. The 745 registered runtime MFAs in 22 modules are unchanged from part 2666.

No claim of compatibility with OTP binary PLTs. An older package without a table remains unknown. Intermediate bodies cannot be re-inferred from public summaries after a version override. See [the guide](../../ERLANG_SDK.md#persistent-lookup-tables) for versioning, input identities and editor limitations.
