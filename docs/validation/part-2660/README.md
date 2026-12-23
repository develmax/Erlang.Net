# Erlang test adapter validation

Windows x64, SDK 10.0.400, Microsoft.NET.Test.Sdk 17.14.1, original OTP 29.2.1 and ERTS 17.1.4. [Journal](../../changelog/0220.md#part-2660--2026-12-23--run-eunit-projects-with-dotnet-test) and [guide](../../ERLANG_SDK.md#test-erlang-projects-with-vstest).

## Local setup

Used the part 2659 feed with rebuilt Erlang.Net.Sdk and Erlang.Net.Templates. The isolated local feed also contains Microsoft.NET.Test.Sdk, Microsoft.TestPlatform.TestHost, Microsoft.TestPlatform.ObjectModel and Microsoft.CodeCoverage at 17.14.1, Newtonsoft.Json 13.0.3, System.Reflection.Metadata and System.Collections.Immutable 8.0.0. No public upload. The adapter is internal to the language SDK. The template was installed in an isolated DOTNET_CLI_HOME.

Run [validate-erlang-tests.ps1](../../../tools/validate-erlang-tests.ps1) against the local feed and an installed OTP root. Work must be a new directory. The script uses a separate NuGet cache and captures the dotnet logs and original TRX files under Work. [Checks](tests.txt) list expected exit codes. [TRX summary](trx.json) preserves test names, counts and outcomes while omitting machine identities and absolute paths.

## What the reports mean

* reference runs three functions on both engines plus original OTP. filtered selects one CLR case. Clr, Beam and both disable the reference. mixed uses a dual library via ProjectReference and pins each test module to a different engine.
* skew deliberately changes a returned tuple from {sum,3} to {sum,4} after the build. With --no-build only erlc sees the edit. OTP succeeds, both stale local results fail equality. This tests reporting with controlled inputs.
* assertion intentionally breaks an assertion inside a generator. All three reports for that generator fail. absent selects a missing OTP root, which must fail reference and local comparison. deadline blocks in receive and checks termination on both engines.
* ref and nuget use the sample with arithmetic moved to a separate Both library named calc. Run the comparison command in the guide with a ProjectReference. Pack the library with `dotnet pack lib/calc.erlproj -p:ErlangPackageLayout=Unified -p:Version=1.0.0 -c Release -o local`, add local to the feed list and replace the reference with calc [1.0.0]. Repeat the command. Each run passed all nine cases.
* template comes from `dotnet new erlang-test -n Demo` and `dotnet test Demo/Demo.erlproj -c Release --logger "trx;LogFileName=template.trx"`. selected runs `dotnet vstest bin/Release/net10.0/Demo.dll --TestAdapterPath:bin/Release/net10.0 --Tests:example_tests.sum_test.Beam "--Logger:trx;LogFileName=selected.trx"` inside Demo. No graphical IDE was exercised.

During development the adapter initially failed to load from the SDK directory alone. The final package also copies it next to the test assembly. Two earlier script runs stopped while reading XML diagnostics and checking the library assets path. The final script reads the TestRun node and explicitly binds Select-String parameters. Only the final suite contributes checks.

## Existing regression suites

[Layouts](layouts.txt), [applications](apps.txt), [lifecycle](life.txt), [release](release.txt), [language SDK](base.txt), [variants](variants.txt), [OTP matrix](matrix.txt), [switching](switch.txt) and [transitive references](graph.txt) preserve PASS lines. See also [solution](build.txt), [source plans](plans.json) and [raw bindings](bindings.json). The readiness input is the existing 10,746-test report. No new global runtime run, Unix check or hosted CI run.
