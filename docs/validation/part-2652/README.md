# Switching between local projects and installed packages

Windows x64, .NET SDK 10.0.400, runtime 10.0.11, OTP 29.2.1. Source base b786cdacc. These are local checks of the ordinary net10.0 PackageReference workflow.

## Reproduction

Use the [feed instructions](../../OTP_PACKAGES.md#build-the-feed) for a new checkout. For this check the feed reused the part 2651 runtime, OTP and language packages. Built tools/Build/Erlang.Otp.Sdk in Release and ran its pack command with the previously verified part 2650 report and original OTP installation. No fresh compiler corpus or public package upload.

Run the following commands from the checkout in PowerShell 7 with the local feed path set in $Feed.

```powershell
pwsh -File tools/validate-otp-switch.ps1 -Feed $Feed
pwsh -File tools/validate-otp-transitive.ps1 -Feed $Feed
pwsh -File tools/validate-otp-packages.ps1 -Feed $Feed
```

## Evidence

* [Switch checks](switch.txt). The first publication uses only ProjectReference before any user packages exist. The second uses only PackageReference. The third uses a local middle project backed by the packaged leaf. The fourth returns to local projects. The same executable project and intermediate directory were used throughout. The application pins lists to Clr and the leaf user module to Beam. All four applications printed 3. Packing the middle library from both reference types yielded the same dependency IDs and versions.
* [Startup plan](plan.json), [inherited declaration](inherited.json), [selected package list](packages.txt) and [inventory](inventory.json). Compared raw file digests across all four builds. The saved text copies use LF for source control. Inventory hashes record the original Windows outputs. All four had the same 112 DLL filenames. The inventory digest uses sorted filenames joined with LF and a final LF. DLL binary equality was outside this check. Compared the leaf declaration bytes with the packaged erlang/net10.0/otp.v1.json entry.
* A C# host sees a library whose path contains a space through an intermediate Microsoft.NET.Sdk project without the OTP target. Adding a second direct route yields a single requirement. A property selects Managed and removes the BEAM VM. A conflict with a Beam package fails restore with both origins. Pinning Clr resolves the conflict. These calls use separate restore and publish --no-restore.
* [Existing transitive suite](graph.txt) passed 15 checks including package production. [OTP package suite](matrix.txt) passed 18. Each script used an isolated workspace and package cache. The early development run failed when a relative library output resolved under the host. MSBuild now rebases target outputs before returning them to the host.
* The scoped Erlang.Style check and git diff --check passed. The [Release solution build](build.txt) passed with zero errors and warnings using `dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q`. The command `dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2652/readiness` passed with the existing test input. Runtime source, MFA classifications and OTP pins are unchanged.

No new full runtime regression, native collection, other operating system, central version management, static graph restore, locked restore or additional target framework results are claimed.
