# User package variant selection

Local Windows x64 checks from 5a0e0af66 with .NET SDK 10.0.400 and OTP 29.2.1. Follow [feed setup](../../OTP_PACKAGES.md#build-the-feed) on a fresh checkout. This run reused the part 2652 local feed with both SDKs rebuilt. No external package publication.

## Commands

```powershell
$Feed = "artifacts/otp2653/feed"
dotnet pack src/Integration/Erlang.Net.Sdk -c Release -o $Feed
dotnet build tools/Build/Erlang.Otp.Sdk -c Release
dotnet tools/Build/Erlang.Otp.Sdk/bin/Release/net10.0/Erlang.Otp.Sdk.dll pack-sdk . $Feed
pwsh -File tools/validate-erlang-variants.ps1 -Feed $Feed
pwsh -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle
pwsh -File tools/validate-otp-switch.ps1 -Feed $Feed
pwsh -File tools/validate-otp-transitive.ps1 -Feed $Feed
pwsh -File tools/validate-otp-packages.ps1 -Feed $Feed
```

Set $Oracle to the pinned installation's erl.exe. The OTP SDK catalog equals the previous catalog after JSON parsing. The SDK-only pack reads 1,323 generated CLR assemblies in 34 packages. The [archive inventory](inventory.json) records dependencies, module catalogs and DLLs from the six new fixture packages.

## Results

* [Delivery](final.txt) uses a separate NuGet cache and publish folder for each case. Packing orders first uses PackageReference and then ProjectReference. The latter preserves the mathlib catalog as a dependency in all three nuspecs. The app references only Sample.orders from the first feed. Its dependency Sample.mathlib has two modules. Seven Erlang publications check package and DLL presence, engine inventory and absence of build assets. Each process returns 42 with price and fee module_info(md5) values. The mixed runs compare each loaded identity against the corresponding single-backend run for this fixture. The C# case checks delivery only.
* [Local middle project](local.txt) is a separate manual check using the same fixture. Replace the orders reference with `<ProjectReference Include="../orders/orders.erlproj"/>` in app/local.erlproj, select Clr and remove overrides. Publish with a fresh cache and run local.dll. The output included orders.dll and Sample.mathlib.Clr.dll. The cache contained no Sample.mathlib.Beam.
* [Partial user feed](partial.txt) contains only the two catalogs and their Clr siblings. A fresh Clr publish and execution succeeded. Restoring that project with `-p:ErlangLibraryBackend=Beam` identified both missing packages with NU1101.
* [Language SDK](base.txt), [project switching](switch.txt), [transitive packages](graph.txt) and [OTP variants](matrix.txt) use independent workspaces. The saved transcripts retain PASS lines without machine paths.
* [Source plans](plans.json) record hash and length checks. [MFA bindings](bindings.json) cover raw evidence only. [Build](build.txt) records the Release solution result.

The OTP, switch and transitive suites ran before the last change scoping Split child names to the packed project. Both Split suites were rerun with the final SDK. The solution build overlapped this MSBuild-only fix. Readiness used the existing artifacts/tests.json.

No fresh full runtime suite, hosted CI, native observations, static graph restore, central package management, locked restore or cross-platform validation in this part.
