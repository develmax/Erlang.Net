# SDK entry discovery, shared tasks and layouts

Local Windows x64 validation on source base 20c048fff with .NET SDK 10.0.400 and OTP 29.2.1. The language and OTP SDKs and standalone task package were rebuilt locally. The runtime and OTP application archives came from the previous local baseline. No package upload.

## Reproduction

Use the [SDK feed](../../ERLANG_SDK.md#package-the-solution-locally) and [OTP feed](../../OTP_PACKAGES.md#build-the-feed) instructions. Set $Feed to the combined directory and $Oracle to the pinned erl.exe. Use an unused directory for each test workspace.

```powershell
pwsh -File tools/validate-erlang-layouts.ps1 -Feed $Feed -Work "$env:TEMP/SDK layout $([guid]::NewGuid())"
pwsh -File tools/validate-erlang-variants.ps1 -Feed $Feed
pwsh -File tools/validate-otp-packages.ps1 -Feed $Feed
pwsh -File tools/validate-otp-switch.ps1 -Feed $Feed
pwsh -File tools/validate-otp-transitive.ps1 -Feed $Feed
pwsh -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle
```

## Evidence

* [Entry and layout cases](layouts.txt). Clr and Beam both discover main/0. Both discovers main/1 through an included header, deduplicates the two images and prefers it over another module's main/0. Two main/1 candidates fail with their names. An explicit other:start/0 works. Comments and private main functions are ignored. In the package tests a library exports main/1 and the app runs its own main/0. All valid consumers check the absence of the task, compiler, MSBuild and SDK assemblies.
* [Seven library archives](packages.json). Single Clr and Single Beam each contain a single assembly with the corresponding runtime dependency. Unified Both and a second Unified library with mixed per-module backends carry both dependencies. Split produces a catalog plus two implementation packages. The mixed executable returned 50 with math on Clr and vat on Beam.
* [Task assembly identity](tasks.json). All three NuGet archives were opened, checked for integrity and compared by the SHA-256 of the task DLL. The standalone package was consumed through PackageReference from a plain .NET project. Its layout task inferred Unified from different source modes.
* [Template smoke check](templates.txt). In an isolated DOTNET_CLI_HOME and package cache, install the templates and follow the dotnet new, run and pack commands in the SDK guide. The console has no explicit entry. Only the relevant output is retained.
* [Variants](variants.txt), [OTP packages](matrix.txt), [reference switching](switch.txt), [transitive resolution](graph.txt) and [language SDK](base.txt) exercise existing publish, package, selection and failure contracts. Saved test transcripts contain PASS lines only.
* [Solution](build.txt), [source plans](plans.json) and [raw bindings](bindings.json) are separate checks. The solution build overlapped the final ToolTask change. The final SDK packages were rebuilt and the focused suites exercised the updated build tasks. Readiness uses existing test input.

No new full runtime regression, cross-platform run, hosted CI, native observation collection or original OTP corpus regeneration is claimed.
