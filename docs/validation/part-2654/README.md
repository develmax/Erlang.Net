# Publication report checks

Windows x64, .NET SDK 10.0.400, OTP 29.2.1, source base fe95ddbf4. Local application publishing and package tests only.

## Examples

* [Mixed publication](mixed.md) and [JSON](mixed.json). Sample.orders depends on Sample.mathlib. The application pins price to Beam. The default keeps fee on Clr. Both variants of mathlib are listed. Sample.orders only needs Clr. The 21 file paths match the clean publish directory exactly.
* [Local projects with OTP](local.md) and [JSON](local.json). The local switch fixture has a middle project, a leaf and inherited OTP requirements. The 121 paths match the clean output. Project attribution uses the MSBuild project output when NuGet package metadata is empty. The published executable printed 3.
* [ERTS export](export.json). The Orders sample used the split feed, Installed=true and ErlangHost=Otp. Its publish items are exactly ebin/orders.beam and ebin/pricing.beam. Both .NET engines have Published=false. NuGet restore paths remain available for inspection.

## Reproduction

Build the [local feed](../../OTP_PACKAGES.md#build-the-feed) and set $Feed to its directory. This run used the previous OTP and runtime archives, rebuilt the language SDK and ran pack-sdk for the OTP SDK. All user fixtures use isolated caches. Set $Oracle to the pinned erl.exe.

```powershell
pwsh -File tools/validate-erlang-variants.ps1 -Feed $Feed
pwsh -File tools/validate-otp-packages.ps1 -Feed $Feed
pwsh -File tools/validate-otp-switch.ps1 -Feed $Feed
pwsh -File tools/validate-otp-transitive.ps1 -Feed $Feed
pwsh -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle
```

[Variant checks](variants.txt) compare reported choices, inventory, paths and loaded identities. [OTP checks](matrix.txt) compare the generated startup plan with reported choices, origins and providers. [Switch checks](switch.txt) require the direct project or package to own middle.dll and preserve module decisions. [Transitive tests](graph.txt) and [language SDK](base.txt) cover existing application behavior. Only PASS lines are retained in these transcripts.

[Inventory comparison](inventory-checks.json) covers 24 clean publications with 1,203 file entries in aggregate, counting a shared file once per publication. Each reported relative path set matched the corresponding output directory. Each package file was present. Both engine flags matched actual DLL presence. Every node had a recorded parent or a root reason.

Disabling the report with ErlangPublishReport=false and a fresh report destination left that destination absent. The published application returned 42 with the module identities. An additional migration check reused the part 2653 split packages. The reporter recovered all four modules from the new app and legacy DLLs. Repeating publish with --no-build and an alternative report directory produced byte-identical Markdown and JSON in this fixture. Runtime command-line changes are outside the startup snapshot.

See the [build output](build.txt), [raw evidence checks](bindings.json) and [source plans](plans.json). Readiness uses existing test input. No fresh full runtime suite, hosted CI, new OTP corpus compilation, trimming, bundling or cross-platform run is claimed.
