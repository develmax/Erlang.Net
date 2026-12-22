# Publication size analysis

Windows x64 with .NET SDK 10.0.400 on source base 5058e4ac8. OTP 29.2.1. Local builds against an isolated feed. Reused existing OTP and runtime packages. Repacked both SDKs including the shared analyzer. No public package upload.

## Comparison results

The [measurements](measurements.json) use uncompressed file lengths. For each publication the relative path to length map in Optimization.FileBytes matched a recursive enumeration of the clean directory. In all six comparisons the predicted removed file set equaled the observed set difference. EstimatedRemovedBytes equaled the sum of those files in the original output. The net column also captures size changes to retained files.

| Original and changed application | Files removed | Estimated package bytes | Measured net bytes saved |
| --- | ---: | ---: | ---: |
| [Both](both.md) to [pinned libraries](keep.md), preserving startup | 2 | 14,848 | 16,274 |
| Both to [Clr](optimized.md) | 4 | 165,376 | 168,879 |
| Both to Beam | 4 | 448,512 | 453,185 |
| [Mixed](mixed.md) to Clr | 3 | 158,208 | 160,963 |
| Reverse mixed to Beam | 3 | 440,320 | 442,515 |
| [OTP aggregate](Meta.md) to [planned Managed packages](Lean.md) | 103 | 23,218,688 | 23,244,764 |

[Before JSON](both.json) and [after JSON](optimized.json) capture the Both to Clr baseline comparison. These are fixture-specific numbers. Do not add alternative scenarios together.

## Reproduction and scope

Use the [feed instructions](../../OTP_PACKAGES.md#build-the-feed), set $Feed to the package directory and $Oracle to the pinned erl.exe. Run the following commands in PowerShell 7.

```powershell
pwsh -File tools/validate-erlang-variants.ps1 -Feed $Feed
pwsh -File tools/validate-otp-packages.ps1 -Feed $Feed
pwsh -File tools/validate-otp-switch.ps1 -Feed $Feed
pwsh -File tools/validate-otp-transitive.ps1 -Feed $Feed
pwsh -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle
```

[Variants](variants.txt) checks measured totals, changed modules, shared core retention and predicted removal against a fresh Clr publication. [OTP](matrix.txt) checks aggregate removal, preservation of Managed and a blocked Beam plan. [Switch](switch.txt), [transitive](graph.txt) and [language SDK](base.txt) check existing contracts. Transcripts retain PASS lines only.

Additional local checks used the generated workspaces and clean output directories.

* [Keep startup](keep.txt) republished the optimized app with ErlangBackend=Both, retaining its three Clr library pins. The result and both returned module identities matched the original Both app.
* [OTP comparison](otp-extra.txt) removed the explicit Erlang.Otp.Stdlib reference from the Meta fixture, kept lists/Managed and compared against the original report via ErlangPublishBaseline. The executable printed lists/Managed.
* [Direct reference and baseline guard](extra.txt) added an explicit Erlang.Net.Terms reference, verified a surviving path and checked rejection of an unrelated baseline application.

[Solution build](build.txt), [source plans](plans.json) and [raw bindings](bindings.json) are separate checks. Readiness used the existing test input. No fresh full runtime suite, hosted CI, native observations, new OTP corpus, trimming, bundling or cross-platform claims.
