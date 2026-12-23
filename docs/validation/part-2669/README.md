# Part 2669 validation

Windows x64, .NET SDK 10.0.400, OTP 29.2.1. The Release builds of Erlang.Analysis and Erlang.LanguageServer passed with zero warnings and errors. The scoped source layout check was clean. The six check groups below produced 108 PASS lines. Each row can cover multiple assertions.

| Area | Checks | Evidence |
| --- | ---: | --- |
| Language Server including 46 value cases and 42 polymorphism cases | 37 | [Language](language.txt) |
| Source and package comparison, strict replay and reference OTP | 8 | [Value checks](values.txt) |
| PLT, independent consumer, invalidation, Single, Unified and Split | 12 | [Tables](tables.txt) |
| Batch analysis, five existing Dialyzer comparisons, publish exclusions | 10 | [Build checks](batch.txt) |
| Real public v1 and v2 packages | 2 | [Legacy](legacy.txt) |
| CLR, BEAM and mixed debugging | 39 | [Adapter](debug.txt) |

## Cross-package evidence

The [fixture](../../../tools/validate-erlang-polymorphism.ps1) restores a bridge and a transitive producer without Erlang sources or headers. [Six exported entries](constraints.json) were extracted after comparing the producer table with the restored package. Both projects emitted the same [22 diagnostics](diagnostics.json) by file, rule, line and message. Eleven cover value constraints. The others cover higher-order contracts. Strict replay reused both client summaries without new inference and preserved failures.

The initial record checks exposed an incorrect list conversion at the compiler boundary. The initial package check also caught a lost 8-bit range when seeding generic parameters. Fixed both and added signed and unsigned regressions.

OTP executed both good/0 functions. Evaluating the eleven negative value expressions individually produced ten expected runtime errors. The record contract violation returned bad because the tuple tag matched and the implementation did not enforce the declared field type. This distinguishes the static check from runtime enforcement.

## Reproduction

Use a fresh local feed containing the packed tooling and dependencies, an empty work directory and a restored v1 app from part 2667. The server comes from the locally built VSIX staging area.

```powershell
dotnet build src/Compiler/Erlang.Analysis -c Release -m:1
dotnet build src/Integration/Erlang.LanguageServer -c Release -m:1
./tools/validate-erlang-polymorphism.ps1 -Feed $feed -OtpRoot $otp -Work "$work/values"
./tools/validate-erlang-plt.ps1 -Feed $feed -Work "$work/tables"
./tools/validate-erlang-analysis.ps1 -Feed $feed -OtpRoot $otp -Work "$work/batch"
./tools/validate-erlang-debug.ps1 -Feed $feed -Work "$work/debug" -Python py
py -3 tools/validate-erlang-language.py --server artifacts/vs2026/package/server/Erlang.LanguageServer.dll --erlc "$otp/bin/erlc.exe" --package-project $legacy
```

For legacy coverage, open client.erl from part 2667 and poly_client.erl from part 2668 using textDocument/didOpen. Expect two and eleven diagnostics respectively. [Package hashes](packages.json) cover the standalone assembly, SDK and both VSIX files. Verified the same analyzer across all four packages. The debugger test requests variables and evaluates Result at a stop. Visual presentation of highlights was not tested.

[Raw bindings](bindings.json) passed. Readiness regenerated using prior runtime evidence. No full solution or runtime rerun, interactive IDE test, remote CI or public package upload for this part.
