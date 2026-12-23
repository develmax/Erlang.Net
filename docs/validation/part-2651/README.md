# Transitive OTP package validation

Windows x64, SDK 10.0.400, .NET runtime 10.0.11. Source base 39706493d. No public NuGet upload. The OTP baseline remains 29.2.1.

## Installed consumers

The local feed reused the part 2650 packages and corpus output. Rebuilt Erlang.Otp.Sdk with dotnet build and ran its Release pack command against the existing verified report and matching OTP installation. Repacked Erlang.Net.Sdk with dotnet pack. The [guide](../../OTP_PACKAGES.md) describes preparing a fresh feed.

* [Transitive checks](transitive.txt) from `pwsh -NoProfile -File tools/validate-otp-transitive.ps1 -Feed artifacts/otp2651/feed`. A producer cache is separate from the consumer cache. The script packs temporary user libraries into a separate source. The app references Demo.middle, which references Demo.leaf. Only the leaf declares queue on Beam. The original host prints 3. The [C# startup plan](plan.json) keeps queue on Beam and uses the application's Clr choice for lists. It came from an explicit restore followed by publish --no-restore.
* A second path through Demo.other supplies a conflicting queue choice. The test requires both package versions in the restore diagnostic. Pinning queue to Managed removes the inferred lists dependency and the unneeded OTP variant assemblies. A separate C# declaration package isolates engine delivery from the runtime references of the Erlang libraries.
* The test deliberately gives two implementations of the user module choice different return values. The Beam override yields 42 under the global CLR flag. The Clr override yields 41 under the global BEAM flag. A missing Beam representation for a CLR-only module is rejected at startup.
* [Existing OTP matrix](matrix.txt) from `pwsh -NoProfile -File tools/validate-otp-packages.ps1 -Feed artifacts/otp2651/feed` passed 18 checks.
* [Base SDK matrix](base-sdk.txt) from `pwsh -NoProfile -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle` passed 17 checks with OTP 29.2.1 erl.exe.

## Repository checks

The scoped Erlang.Style check passed. [Nine plans](plans.json) have 21,167 matching source rows including nested plan references. [Early bindings](bindings.json) passed with 5,423 rows. Ran `dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2651/readiness` using the existing test input. No new execution coverage is attributed to those historical results.

Scope is the ordinary .NET 10 PackageReference path on Windows. Other target frameworks, solution-level static graph restore, central version management, locked restore and hosted CI have no new evidence here. Runtime sources were unchanged. The full runtime suite and native observations were outside this SDK checkpoint.
