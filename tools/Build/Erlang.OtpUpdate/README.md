# OTP release updater

Run from the Erlang.Net root with Git and the SDK in global.json. Choose a fresh output directory outside both repositories. All candidate files stay there. The source snapshot is the current Git HEAD of this project. Keep the local reference-baseline.json and Original tree consistent with HEAD. Uncommitted compiler edits do not enter the snapshot.

## Compare releases

The commands below reproduce the 29.1.1 to 29.2.1 transition. For this regression, use a clean checkout of Erlang.Net commit `3291e3f703da496991f76972db85201c579d2978` for the entire procedure, including test-update.ps1. The promoted tree already pins 29.2.1 and rejects that target as the current baseline. For a subsequent upgrade, start from the promoted tree and substitute the newer release, its archives and its installed paths throughout. Review the release-specific assertions separately.

```powershell
dotnet run --project tools/Build/Erlang.OtpUpdate -- analyze 29.2.1 C:/otp-git C:/work/otp-plan
```

Use a trusted full Git checkout or bare repository containing the baseline, target, intermediate release tags and ancestry. Use the literal **official** instead of C:/otp-git for a new private partial clone from github.com/erlang/otp. This mode requires network access and can fetch substantial history. No checkout of OTP is required. Local mode trusts the specified repository's target tags. Verify their peeled commits independently when importing a mirror.

The tool resolves release tags, checks the baseline SHA, OTP_VERSION and ancestry, and uses otp_versions.table for per-application versions. It writes endpoint and per-step path lists, BIF/opcode/header and application descriptor differences, Erlang source changes and a pin search. The pin search includes historical data. Never bulk-replace its results. A changed application set needs an explicit mapping review.

## Prepare a candidate

```powershell
dotnet run --project tools/Build/Erlang.OtpUpdate -- stage 29.2.1 C:/otp-git C:/work/otp-stage
```

This downloads the official Windows x64 ZIP and checks the SHA-256 from GitHub release metadata. With a cached ZIP and an independently trusted digest, use the offline form.

```powershell
$hash = 'de29ffc872567d271d1ef94a8d174dbfcd63e44700540e3130571ced09eabb8f'
dotnet run --project tools/Build/Erlang.OtpUpdate -- stage 29.2.1 C:/otp-git C:/work/otp-offline C:/cache/otp_win64_29.2.1.zip $hash
```

Only run staging with trusted inputs. It builds the project's generator, translates target OTP sources to C# and builds and runs the resulting compiler tool. Dotnet child commands run in the output directory. Check sdkUsed against baseline.sdk before accepting results. The process returns 2 for usage errors and 1 for failed checks or builds. Failed runs preserve intermediate files for diagnosis. Only report.json marks a completed run.

- **candidate/** contains a disposable subset of the project. Its pin, build recipes, compiler manifests, selected code constants and Original files are updated. The source worktree retains the previous pin. Staging maps existing resource paths first and then unique names within the same application. Missing or ambiguous inputs stop staging. Extra ebin modules are reported for review.
- **import.json** records release entry, target and SHA-256. CandidateImportSha256 binds the import list. An execution admission manifest must be produced independently. Never substitute an import hash for proof that an image executed. Stdlib BackendSelection variants remain separate.
- **inputs.sha256.inputs/** and **asn1.sha256.inputs/** hold exact staged generator inputs. The generator runs against refreshed manifests and embedded make inputs. Previous generated trees are retained alongside the candidate. Run the repository layout tool before taking generated files into a production change.
- **inventory/** and **exports.json** contain the new source inventory and changes to explicit Erlang function declarations before macro expansion. They include internal functions. Check actual BEAM export/import tables and native registrations separately.
- **report.json** records revisions, versions, coverage, commands' generation summaries and review items. Promotion is deliberately disabled. Changes to BIFs, opcodes, native providers, boot atoms, compiler options, Windows build identities, provenance classifications, manifests, fixtures, licenses and CI need review. New release layouts and major-version transitions may need changes to the mappings. Rerun differential and byte comparisons on the target before changing the active baseline.

## Regression test for the 29.1.1 to 29.2.1 transition

```powershell
dotnet build tools/Build/Erlang.OtpUpdate
pwsh -File tools/Build/Erlang.OtpUpdate/test-update.ps1 -Tool tools/Build/Erlang.OtpUpdate/bin/Debug/net10.0/Erlang.OtpUpdate.dll -OtpGit C:/otp-git -Output C:/work/otp-test -Archive C:/cache/otp_win64_29.2.1.zip
```

Use -CompletedStage with a previously completed output to rerun assertions without repeating generation. The regression validates rejection paths, analysis reproducibility, version coverage, selected export changes, every imported file and the generated compiler's ability to produce a BEAM image. This smoke test does not establish corpus-wide compatibility.

See [runtime and compiler controls](../../Validation/Erlang.OtpUpdateAudit/README.md) for the pin checks, trusted import mode and release-specific analysis of differing compiler output.

## Optional independent image audit

Run the target distribution's escript from a trusted, verified OTP installation. This test reads both versions' compiled image tables with beam_lib without loading the modules. It verifies the oracle version, the number of pairs, module identities and filenames. It writes beam-api.tsv once in the completed stage directory. Compare its export changes with exports.json. Generated modules, conditional exports and unbundled applications can affect that comparison.

```powershell
& C:/otp-29.2.1/bin/escript.exe tools/Build/Erlang.OtpUpdate/verify-images.escript $PWD.Path C:/work/otp-offline
```

The regression also checks the complete image digest for a small module against the official Windows erlc +deterministic result. A mismatch in the compiler version stored in CInf fails this check even if the instructions match.

For future releases, compare four independently compiled probes against the matching official installation. This also executes the candidate images on ERTS after byte equality. It does not execute them on Erlang.Net Runtime.

```powershell
pwsh -File tools/Build/Erlang.OtpUpdate/test-oracle.ps1 -Stage C:/work/otp-offline -OtpHome C:/otp-29.2.1 -Output C:/work/otp-comparison
```

## Rehearse a full Windows x64 upgrade

Start from the repository root with PowerShell 7, Git, the .NET SDK, Python 3 via the Windows launcher and tar. Use a short local path with space for several source snapshots and the generated assemblies. The cached ZIP, Git tags, stage, release metadata, work directories and patch must all come from trusted sources. The admitted runtime executes native code. Keep the parent repository and source mirror available while using the local shared clones. Use fresh directories for every run.

```powershell
$tool = (Resolve-Path tools/Build/Erlang.OtpUpdate/bin/Debug/net10.0/Erlang.OtpUpdate.dll).Path
$git = 'C:/otp-git'
$work = 'C:/work/otp-update'
$run = 'C:/work/otp-full'
Invoke-WebRequest 'https://api.github.com/repos/erlang/otp/releases/tags/OTP-29.2.1' -OutFile C:/cache/release.json
dotnet $tool prepare C:/work/otp-offline $git C:/cache/otp_win64_29.2.1.zip C:/cache/release.json $work
if ($LASTEXITCODE) { throw 'Preparation failed' }
pwsh -File tools/Build/Erlang.OtpUpdate/test-corpus.ps1 -Tool $tool -Work $work -OtpGit $git -Output $run -Jobs 4 -Control
```

**Preparation** checks the release metadata, ZIP, baseline, Git tag and import hashes. It creates a detached sparse clone without a remote, rebinds the Windows regex provider, reruns admission, reads PCRE2 from that installation, updates runtime resource hashes and proposes workflow and tool pin changes. It derives the full queue from ZIP entries, exports the existing header inventory at the target revision, regenerates public_key ASN.1 headers and runs the independent verifier. Shard weights estimate work from image size. Review newly required headers, new modules, build flags and platform layouts separately.

**Contracts** checks direct workflow pins. It places JSON proposals in WORK/review outside the patch. WORK/contracts.json lists drafts and retained references. For supported Path/Sha256 records the updater verifies old content before changing a digest or byte count. Missing bindings, indirect hashes, reviews, executions, approvals and historical artifacts require independent review. Never copy the review directory wholesale. Use `contracts WORK OTP_GIT` to refresh these proposals after changing generated files. Use `refresh WORK` to recompute embedded ERTS bindings.

**Corpus** builds the driver and regenerates boot atoms from freshly compiled modules until the table stabilizes. Loader membership starts from the checked-in table. A membership change requires review. The script checks individually selectable Managed modules against actual BEAM exports and compares selected ETF results, including native regex. It recompiles test sources using deterministic flags into a separate directory. Binary-only files and historical source-build proof remain untouched. Run the source-build fixture workflow separately for its original evidence contract.

The script generates and builds per-module C#, loads each definition, compares four directly invoked functions with OTP, and independently compares every generated BEAM byte and chunk with the pinned installation. A nonzero result means at least one gate failed. Inspect failures.json, runtime-summary.json, fixtures/fixtures.json, target-results/summary.json and target-results/modules.json. A process interruption may leave only the progress logs. Never reuse a partial output directory.

Optional `-Control` uses the base project's compiler passes with target release recipes for the prebuilt queue. Prebuild skip lists and assembler sources determine the platform queue before comparison. The combined profiles report uses fresh target outputs for those paths. A further regenerated report independently rebuilds schema-only ASN.1 inputs with the target generator when no intermediate Erlang source ships. Its queue is determined by the installation layout. The base compiler approximates the older Windows build and does not prove the original compiler identity. No comparison selects a result by matching its hash. Both the target and initial control reports remain visible even if the regenerated report matches every byte.

## Inspect, apply and reverse an unpromoted patch

A rehearsal is allowed with reported incompatibilities. It cannot approve a release. Check prepared.json, boot.json, contracts.json, the staged changes and the corpus reports separately. Packaging requires stable boot output and a current contract receipt. Use a fresh prepared tree without unrelated edits. The package includes candidate source changes only. It excludes installed providers, evidence and review drafts.

```powershell
dotnet $tool package $work
pwsh -File tools/Build/Erlang.OtpUpdate/test-transfer.ps1 -Tool $tool -Work $work -Checkout C:/work/otp-rehearsal
dotnet $tool apply $work C:/work/otp-inspection
git -C C:/work/otp-inspection diff --cached --stat
dotnet $tool rollback $work C:/work/otp-inspection
```

The tool checks the patch digest, dedicated checkout marker, detached HEAD, clean worktree and exact Git trees in both directions. Rollback reverses tracked changes. It does not remove ignored build products. The command never advances a branch or publishes a package. The bundle always records promotionReady=false. A trusted reviewer must address remaining gates before any baseline change.

The bundle includes refreshed example project files. The transfer test compares every applied project with its prepared copy and checks each declared BEAM image digest against the applied tree before rollback. To exercise the consumers, apply the patch in a fresh inspection checkout and run `dotnet run --project examples/HelloOtpLibraries`, `dotnet run --project examples/HelloOtpString` and `dotnet run --project examples/HelloOtpUnicode` from that checkout.
