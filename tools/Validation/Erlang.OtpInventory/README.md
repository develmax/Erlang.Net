# OTP runtime inventory

Compare the **installed Windows x64 OTP 29.2.1** export tables with actual .NET registrations and [the per-MFA ledger](../../../docs/mfa-compatibility.json). The [summary](../../../docs/remaining-work/OTP_RUNTIME_INVENTORY.md) and [machine report](../../../docs/remaining-work/otp-runtime-inventory.json) keep registration, original image admission, native bindings and contract verification separate.

## Reproduce

Use PowerShell 7 from the repository root. Supply the matching unmodified Git reference, the installed OTP root and .NET 10 SDK selected by global.json. The example assumes the SDK host is on PATH. A Git checkout with only the proper tagged objects is sufficient.

```powershell
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$reference = "../otp"
$oracle = "$env:USERPROFILE/otp-review-1221/oracle"
$project = "tools/Validation/Erlang.OtpInventory"
$work = "artifacts/otp-inventory"
$output = "docs/remaining-work"
New-Item -ItemType Directory -Force $work | Out-Null
dotnet build tools/Build/Erlang.Tool -c Release -m:1
dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll inventory $reference $work
& "$oracle/bin/escript.exe" "$project/capture.escript" "$work/capture.json"
dotnet build $project -c Release -m:1
$dll = "$project/bin/Release/net10.0/Erlang.OtpInventory.dll"
dotnet $dll . $oracle "$work/capture.json" "$work/otp-inventory.json" $output
dotnet $dll . $oracle "$work/capture.json" "$work/otp-inventory.json" $output --check
py -3 "$project/check-inventory.py" "$work/capture.json" "$output/otp-runtime-inventory.json" "$work/otp-inventory.json" docs/mfa-compatibility.json
```

The first call generates the two documents. Run just the second call on previously generated output for a read-only check with the same build. The report includes assembly hashes, so independent builds with different product metadata can differ. Review such changes before updating the snapshot. The independent Python checker reconstructs every registration gap, checks all ledger identities and dependencies, and rejects corrupted controls including the quoted BIF for division.

## Inputs and limits

- `capture.escript` reads the actual installation located by `code:root_dir/0`. It collects every .app list, every installed BEAM export and import table, live preloaded export lists, built-in flags and the VM static native list. Paths under `lib/*/ebin` are primary. Optional property adapters and examples are supplementary. Escript includes its temporary module in `code:all_available/0`, so only its own exact name is removed from that cross-check.
- The C# tool requires a matching baseline tag and commit, explicit exports from the source inventory, a complete bif.tab match, and agreement between the preloaded modules, installed files and capture. For every packaged image it compares the actual installed and packaged bytes by SHA-256 against the catalog. Directory names, file identities and module names are compared ordinally. Installed .erl sources and .app files with vendor counterparts are checked independently.
- `sourceOnly` retains source declarations that are absent from the installed module set. These include documentation examples and build inputs. `sourceOnlyDeclarations` and `imageOnlyExports` compare explicitly written exports before preprocessing with compiled exports. Generated OTP source and conditional exports can legitimately differ. `schema` records a same-name ASN.1 input where present.
- Each module's `original.exports` includes both module_info arities. API fields omit only those two. Signatures use the last slash before the decimal arity. Qualified names use the first colon as the separator. This preserves operators such as `erlang://2` and `erlang:=:=/2`.
- `defaultRuntime`, `readinessRegistry`, `selectedManaged`, `hostComponent` and `catalogAdditions` come from separate live registrations. Each C# entry must have no foreign source owner. A direct registration under one profile does not guarantee availability under another. `missingDirectMfa` is the exact complement of their union. The three host probes follow the public code, dets and io component registration paths, without relying on original helpers to obtain exports.
- `startupRequires` is the set enforced by the public Managed choice constructor. A fixed point excludes choices lacking one or more requested dependencies. The surviving choices start together. Their reported backend, source identity, actual exports, primitive delegates and managed assemblies are checked or recorded. `strictStartup` detects the public Managed-only API when present. It starts the same selection with that policy and checks for violations. A partial API or a strict startup error aborts capture. Earlier builds explicitly record that this check is unavailable.
- `beamRequirement` describes the minimum execution path indicated by the probed profiles. It does not infer success of arbitrary function bodies. Original code may be selected explicitly in mixed deployments. Embedded BEAM resources are listed even when public ownership is managed. `externalRuntime` is null where transitive runtime calls are unaudited. This tool never starts the external VM while measuring C# registrations. Original capture is a separate command.
- `originalPreparation` uses the public RegisterCatalog profile with no additional driver or regex services. It prepares and disposes each image without publishing it, starting an application or running an on_load callback. A refusal is retained only if the runtime reports missing native signatures. Other errors fail the measurement. Optional native services require the [configured validator](../Erlang.OtpCatalogValidation/README.md).
- `nativeOnlyBehindBeam` lists captured primitive signatures without a direct registration. `nativeSignals` identifies direct static and dynamic native markers, port imports and calls to nif_error in the upstream image, including private functions. These are not all stubs. `stubSignal` reports an actual unbound native stub under the measured profile. The marker scan records literal .NET exception and executable-name occurrences in runtime and managed libraries, with NotSupportedException restricted to the managed libraries. A zero literal count cannot prove the absence of placeholder behavior or indirect delegation.
- `verification`, `verifiedMfa`, `pendingInLedger`, `divergentMfa` and `differentialInLedger` report only historical ledger decisions and evidence. `comparisonTool` identifies a matching module-specific validator by project name. Existence does not imply a pass. A null tool does not exclude other tests. `earlierBaselineInScope` flags explicit mentions of OTP 29.1.1. Each promotion still requires a fresh assessment of the underlying contracts.
- The module total with a direct C# registration includes two disjoint implementation categories. Generated rows require the checked [translation manifest](../../Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json), matching OTP source and image, a compiled entry point, measured assembly ownership and full strict startup export coverage. Other direct registrations have partial acceptance. Full standalone compatibility and per-call execution require separate, reviewed evidence. `BEAM-only` includes modules with private native support but no direct public registration. `Missing` means neither a direct registration nor a packaged primary image. It is separate from missing C# signatures.
- `dependencyGroups` contracts cycles of original imports missing a public C# registration. An edge targets a signature exported by the reference, omits self-dependencies and excludes generated metadata. Among groups with no outstanding predecessor, the next group maximizes the number of distinct external callers. Group numbering starts at one. Missing or dynamic calls and runtime-only dependencies require separate review.
