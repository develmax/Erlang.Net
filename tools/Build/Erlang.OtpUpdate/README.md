# OTP release updater

Run from the Erlang.Net root with Git and the SDK in global.json. Choose a fresh output directory outside both repositories. All candidate files stay there. The source snapshot is the current Git HEAD of this project. Keep the local reference-baseline.json and Original tree consistent with HEAD. Uncommitted compiler edits do not enter the snapshot.

## Compare releases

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
