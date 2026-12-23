# Part 2674 validation

Windows x64, .NET SDK 10.0.400, OTP 29.2.1 baseline. Local packages only.

## Visual Studio 2026 Community

Built the VSIX and opened a sample Erlang module in an isolated VS profile. The editor settings showed nine color swatches, editable hexadecimal values and three debugger examples. Opened the Changed picker, checked the 24 presets and RGB preview and selected #FFD166. Use color updated the swatch, hex field and Count = 3. Closed without Apply to preserve profile settings. Checked the built extension in the test profile, without a Marketplace installation. Other Windows accessibility themes remain unverified.

## Package and application checks

* Ran PackErlang.proj against local Release builds. Verified 52 primary packages, 50 symbol packages and 109 managed DLL/PDB matches before adding generated OTP variants.
* Verified 1,366 pinned OTP inputs, generated and compiled 1,366 modules with Portable PDBs. The package catalog selects 1,323 generated assemblies. After adding the OTP variants and SDK, Erlang.PackageSymbols verified 123 .nupkg files, 85 .snupkg files and 1,434 DLL/PDB matches including repeated assemblies at different package paths. The other 38 packages contain no project-owned managed binaries. These are compilation and packaging counts only.
* Packed Example.Pricing in Single (CLR), Unified (Both) and Split. Verified one, one and two symbol packages respectively. The Split catalog carries no DLLs. IncludeSymbols=false produced a standalone primary package.
* Replaced the Single PDB in a temporary archive with the Unified PDB at the same path and version. The verifier rejected the CodeView mismatch for lib/net10.0/Pricing.pdb.
* [SDK integration](sdk.txt) covers CLR, BEAM-on-.NET, mixed calls, NuGet restore, original OTP export and expected rejection of a missing BEAM image. Run tools/validate-erlang-sdk.ps1 with -NoBuild and -Oracle pointing at the OTP 29.2.1 erl executable.
* Regenerated readiness and checked [source bindings](bindings.json). The scoped formatter check reported no outstanding changes.

No public symbol-server load, Marketplace deployment or full runtime regression rerun in this part.
