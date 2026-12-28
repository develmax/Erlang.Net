# OTP update audit

Use [the full corpus script](../../Build/Erlang.OtpUpdate/README.md) with a trusted official installation, a candidate built against that installation and fresh output directories. The audit executes native code and loads BEAM files. Run the controls only on verified artifacts.

## Runtime

The script generates ETF expectations in a separate ERTS process and three small BEAM fixtures. It checks startup rejection of incomplete init and of missing or undeclared selected calls, and checks undef for an unresolved external call. The strict Beam selection still rejects undeclared imports. The explicit BeamWithRegistryImports option is for trusted images. Inspect runtime.json for external module names. That list does not establish which functions are available.

Run the pin check separately from outside the checkout if the installed SDK differs from global.json. Set $root to either the baseline checkout or the prepared candidate, $audit to this project directory, and $out to an empty directory. Use 2 for OTP-29.1.1 or 4 for OTP-29.2.1.

```powershell
dotnet build $audit -p:CandidateRoot=$root -m:1 -c Release -o $out
dotnet "$out/Erlang.OtpUpdateAudit.dll" --check-pin "$root/src/Otp/Original/Foundation/Erlang.Otp.Erts.Beam/Otp/ebin/erts_internal.beam" 2
```

## Compiler controls for OTP-29.2.1 on Windows x64

Use PowerShell 7 with the OTP-29.1.1 checkout, the admitted installation in $work, the official Git mirror with history in $otpGit, and the completed target profile in $run. Run from the repository root. Supply a new output directory. The diagnostic reads the target results even though target file equality is a failing gate.

```powershell
pwsh -NoProfile -File tools/Validation/Erlang.OtpUpdateAudit/test-pass-differences.ps1 `
    -OtpGit $otpGit -Installation "$work/repo/artifacts/library376-official-compiler/installed" `
    -Report "$run/target-results/modules.json" -Generated "$run/target/report.json.generated" `
    -Output "$run/controls"
```

For all 165 differences the script checks the input hashes and compares executable chunks with the target compiler on abstract forms. It reverts one pass change at a time in extracted source copies. Only the diagnostic VM loads that pass. Never install these copies or use them as production optimizer settings. Source-based documentation controls switch beam_doc alone and omit the local source_path metadata field. Inspect attribution.tsv, native.jsonl, reverse-update.jsonl, reverse-zero.jsonl, current.jsonl and previous.jsonl. The scope assertions and revisions are specific to this pair. A new target requires a new analysis.

## Paired library contracts

Run from the repository root with the pinned SDK and a trusted local installation.

```powershell
pwsh -File tools/validate-managed-contracts.ps1 -Installation C:/otp/installed
```

The script creates a new directory under artifacts/managed-contracts. The capture must come from the same OTP release as the baseline and the ledger. To replay an existing trusted capture, pass the repository root, capture directory and a new output path to the built tool.

```powershell
dotnet $auditDll --contracts $root $capture $report
```

Each selected module must appear in contracts.escript with a live OTP case. Add required test dependencies in ManagedContractAudit.Dependencies. Both modes check the target backend and compare exports. The Beam mode uses trusted registry imports and may use managed dependencies. The persistent_term managed selection requests its own provider. The error_logger profile creates ac_tab explicitly.

The capture also binds the sets image used by original proplists. Capture fresh inputs with this version of contracts.escript. For proplists:get_keys/1 and proplists:from_map/1, successful lists permit reordering only. The report retains both orders, rawEqual and the final equal verdict. Multiplicity, key types and exception results are strict. Other probes require exact term comparison.

Inspect summary.failures before using entries. A null historical field means that the function is outside the default compatibility ledger. casesPerBackend counts scheduled probes. Only results records successful calls, errors and actual backend identity. Neither a matching export nor a passing probe grants semantic acceptance.

The original verify.escript also rejects absent modules, startup failures and missing or extra exports after writing the diagnostics.

Heap probes execute in fresh VMs and change system flags. For timer:sleep spawn cases the recorded outcome is the child's policy, or the asynchronous error reply. The audit matches the spawn reference and kills the temporary child after observation. For process_info the audit_self placeholder refers to the executing process. The original erlang route explicitly selects erts_internal BEAM for the native request entrypoint.
