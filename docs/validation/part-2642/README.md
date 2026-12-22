# Part 2642 · OTP 29.2.1 pre-promotion checks

Windows x64, 2026-12-22. The updater worktree keeps OTP 29.1.1. The separate CI branch `tooling/otp-updater-29.2.1-ci` holds the trial import of OTP-29.2.1 at 6c3c93a67d57d665c2fe204fcf587cb22eaf328f. It contains additional target-specific changes. A refresh alone does not reproduce that branch.

## Final hosted validation

[Workflow 51030126047](https://github.com/develmax/Erlang.Net/actions/runs/51030126047) completed successfully on 2026-12-22 for [e91cacf499b653f623d3fe927332958e3804c36b](https://github.com/develmax/Erlang.Net/commit/e91cacf499b653f623d3fe927332958e3804c36b). All 15 jobs passed. The Windows runtime shards passed 7,861 platform, 1,696 terms and 1,189 tooling tests. The exact disjoint join accepted all 10,746 names. The joined readiness and original OTP comparison passed. Linux exercised the original resource controls. It did not run a second copy of the entire Windows suite.

This single-revision run supersedes the intermediate hosted failures below. The package job validated local outputs. No release, pull request or update of the default baseline was performed.

## Provider and library checks

Run from the updater root against the detached candidate and the extracted official provider. Use a fresh output directory. The candidate and source stage must match the prepared receipt.

```powershell
$tools = "tools/Validation/Erlang.OtpUpdateAudit"
dotnet "$work/repo/tests/Erlang.Tests/bin/Debug/net10.0/Erlang.Tests.dll" --list --report "$out/catalog.json"
pwsh -NoProfile -File "$tools/test-manifests.ps1" -Work $work -Stage $stage -Output "$out/manifests.json" -TestCatalog "$out/catalog.json"
pwsh -NoProfile -File "$tools/prepare-library-tests.ps1" -Work $work
```

The [manifest report](manifests.json) records archive identity, 6,427 installed files, 3,051 imported paths, 35 provenance manifests, 175 stdlib additions and 11 process images. These sets overlap. Removing an import from a copied receipt failed validation. The BackendSelection variant remains a frozen 29.1.1 fixture. Changing its manifest requires review. The preparation command writes observer fixtures inside the detached candidate. Review nested fixtures and source-specific assertions separately.

## Runtime

The [behavior results](behavior.json) compare 16 success and error cases with ERTS for io, io_lib, erl_parse, erl_scan and dets. The selection is unbooted and receives the reference feature keywords. Separate runtime tests cover embedded code loading and absent DETS tables on both selections. The existing comparison matrix matched 3,844 outcomes per backend. These tests do not establish complete application behavior.

The trial exposed changed PCRE2 continuation values, error stack locations and Unicode segmentation. The updater checks the reviewed regex transition and keeps the stack-safe string trim continuation only for the reviewed method hashes. The native metadata fixture still uses the line from its own embedded BEAM. Its location is independent of the provider. The trial branch also carries target-specific changes to Unicode, string handling, BIF expectations, compiler inputs and observer resources.

## Compiler and test scope

See [part 2641](../part-2641/README.md) for the 1,366-file target-profile comparison. Additional independent deterministic compile:file checks matched 1,651 recorded inputs. This is a sample, distinct from both the corpus and the complete historical oracle table. A stack overflow during the test run required replaying the entire 100-case batch after repairing trim. Count the last normal test result per name. Exclude diagnostic builds that use a live compiler in place of stored expectations. Local totals combine Debug and Release executions across successive revisions.

Promotion requires a clean CI run on the candidate, a decision on retained historical evidence and revalidation of affected native providers. Neither the experiment nor its reports change the active release.

## Intermediate trial revision

[7c934d950](https://github.com/develmax/Erlang.Net/commit/7c934d95017f8ae4c81741205d79af715fb765f7) was pushed only to the CI branch for [Windows and Linux validation](https://github.com/develmax/Erlang.Net/actions/runs/51024803710). The updater itself stays local. No release was promoted.

- The [batch inventory](sweep.json) records the exact report hashes and last observation counts. All 10,746 distinct names passed after targeted retries. The 4,823 compiler tests include a grouped test with hundreds of inline compilations. The candidate uses 1,083 independently obtained inline reference rows. Historical entries without new evidence remain in the separate 29.1.1 table. A missing active identity fails the assertion.
- The full-file oracle for erl_tracer needs two checks. Pin the shipped image by SHA-256. Generate the Docs chunk using compile:noenv_file on the admitted source with binary, return, the original source path, the installed kernel include directory and all original options except host include paths. Replace only Docs using beam_lib:build_module. The resulting SHA-256 is 8AD9E4D67C15A52A5627D7F1A290F8C10AF52ED4052E8587C85B9D32DB791F0D. All remaining chunks are checked against the shipped file. This does not establish whole-file equality with the prebuild.
- Eight validate-*-original.ps1 checks passed for dynamic apply, float store, closed wait, frames, comparison, receive, receive length and regex captures. The latter covers 176 complete observations plus nine portable native results and the map protocol. The new behavior and manifest reports were identical on replay.
- Local preflight covered 5,412 source bindings, 4,887 dependencies in the resource plan and 23 CI reuse tests on a temporary commit of the staged tree. These checks do not exercise the Linux or Windows native loaders.

## Corrective checks

The first hosted run exposed stale test resource bindings outside the initial reruns. An identical old hash occurred in multiple BIF cases, although only case p5 changed. Replaced the two p5 bindings by key, restored the other cases and verified each named file independently. The expanded manifest pass covers 1,728 file digests in test fixtures. A two-file negative control rejected a copied digest and accepted the correct pair. This count is independent of the compiler oracle row count.

All 994 compiler/beam cases passed across ten unmodified Release batches. Subsequent Debug batches passed 81 BIF, regex and counters tests and 209 native and artifact checks, with overlap. The [sweep report](sweep.json) accounts for those repeats. The Windows retirement protocol matched its goldens. Both dynamic-apply profiles, the compiled map worker, monitor, regex, spawn, float, integer, ordinary reference and loader map comparisons passed in focused local checks. The reviewed PCRE2 and string trim step made four edits on an isolated previous candidate, none on replay, and rejected an unknown engine. The historical backend variant still uses its own earlier source pin.

## Readiness inputs

Generate otp-inventory.json and otp-inventory.md with the candidate Erlang.Tool inventory command against the verified OTP source tag. Run the manifest check with the full test catalog after updating supported-mfas.json and mfa-compatibility.json. The audit checks both version markers and compares all direct test names with both registries. It does not change compatibility classifications. The 745 direct registrations include erts_internal:cmp_term/4. Its status remains Needs verification. A local readiness preview accepted the full union of observed results and the 1,289-row inventory. Use the CI join for a single-revision result.
