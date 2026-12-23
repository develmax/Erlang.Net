# Part 2668 validation

On Windows x64 with .NET SDK 10.0.400 and OTP 29.2.1, the [Release solution](build.txt) built with zero warnings and errors. These are 134 local checks counted by PASS lines. A single line can cover multiple assertions.

| Area | Checks | Evidence |
| --- | ---: | --- |
| Higher-order source and NuGet parity, strict replay and OTP execution | 5 | [Package chain](poly3.txt) |
| PLT integrity, incrementality, standalone API and layouts | 12 | [Tables](plt1.txt) |
| Batch analysis, strict CI behaviour and publish | 10 | [SDK](ci1.txt) |
| LSP including the polymorphism matrix and legacy interfaces | 36 | [Protocol](language.txt) |
| Debugger regression | 39 | [CLR and BEAM](debug.txt) |
| VS Code | 17 | [Extension host](editor.txt) |
| Visual Studio 2026 | 13 | [Experimental instance](host3.txt) |
| Templates, desktop MSBuild and EUnit | 2 | [Desktop](vtest.txt) |

## Cross-package check

The [fixture](../../../tools/validate-erlang-polymorphism.ps1) builds a [producer](producer.json) and a [bridge](bridge.json), then restores them without .erl or .hrl files. Both JSON snapshots match the restored tables. The inferred forward/2 applies the callback to its second argument. Instantiating this with the identity function and bad reaches an integer-only callee. The source build and isolated consumer agreed on all eleven [rules, lines and messages](diagnostics.json). Neither reported warnings for good/0. Reusing the consumer summary still failed strict analysis as intended. Original OTP compiled the fixture and executed good/0 with the expected tuple. The five Dialyzer comparisons in the batch suite cover existing cases only.

VS Code checked all eleven package diagnostics. Visual Studio checked the propagated rejection in Error List. Both also read actual v1 packages from part 2667. The first Visual Studio run encountered a mixed line ending prompt. The fixture now avoids appending a platform newline. A later automation call was rejected during a document switch, so document activation and Error List opening use the existing bounded retry helper.

## Reproduction

Use a local feed with the SDK, runtime, tooling and analysis packages and a fresh work directory. Set $otp to the OTP installation and $legacy to a restored part 2667 consumer.

```powershell
dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q
./tools/validate-erlang-polymorphism.ps1 -Feed $feed -Work "$work/poly" -OtpRoot $otp
./tools/validate-erlang-plt.ps1 -Feed $feed -Work "$work/plt"
./tools/validate-erlang-analysis.ps1 -Feed $feed -Work "$work/ci" -OtpRoot $otp
py -3 tools/validate-erlang-language.py --package-project $legacy --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --erlc "$otp/bin/erlc.exe"
./tools/validate-erlang-debug.ps1 -Feed $feed -Python py -Work "$work/debug"
./tools/validate-erlang-vs2026.ps1 -Feed $feed -Work "$work/desktop"
./tools/validate-erlang-ide.ps1 -Feed $feed -Work "$work/editor" -PackageProject $legacy -PolymorphicProject "$work/poly/consumer"
./tools/validate-erlang-visualstudio.ps1 -ProcessId $testInstance -Sample $sample -IntelliSense -Semantics -PackageProject $legacy -PolymorphicProject "$work/poly/consumer"
```

Use the dedicated ErlangNetValidation test instance with a fresh compiler debug sample and insight.erl for the last command. [Package hashes](packages.json) cover both VSIX files, SDK and standalone library. Compared 96 common server files between editors and 94 SDK files, including the same analysis assembly. [Raw binding checks](bindings.json) passed. Readiness reused prior runtime evidence. No full runtime rerun, hosted CI dispatch or public package release.
