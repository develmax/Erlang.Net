# Part 2585 — Allocate live definitions across branches

[Inputs](inputs.json) pin commit f1a7dc3e04e087431443a2c7091ddddd4aa1cf3a plus five compiler and one test source hashes, SDK 10.0.400 binaries and Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. The input tree effb42333b3f081083223e2b80421a72d2c34ca1 is identical on merged main e5de79a087c59bea3c61e7fd808acd42f8599e5a. The sibling OTP repository was read only. No release bytes participate in code generation.

## Whole Windows BEAM files

| Explicit selection | Parent Equal / Different | Final Equal / Different | Unsupported | SourceRejected | Gained / lost | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Six targets and six controls](pilot.txt) | 6 / 6 | 6 / 6 | 0 | 0 | 0 / 0 | 12.2 |
| [Four additional, ten transfer, 35 controls and four heavy inputs](extended.txt) | 35 / 18 | 35 / 18 | 0 | 0 | 0 / 0 | 215.04 |

[All 65 paths](combined.txt), [SHA-256 and chunks](tested-images.json), [aggregate](tested-comparison.json), [pilot](pilot-6/report.json) and [extension](extended-6/report.json). Exit 1 means file differences remain. The final compiler rebuilt every selected image with two workers and independent output roots. Baseline comparisons use [twelve refreshed inputs](baseline/report.json), [the other missing inputs](parent-more/report.json) and the [immutable preceding selection](../part-2584-match-retries/confirmed/report.json). The two entries in 07-special.txt concern unrelated source admission or recovery. They are outside this selection.

### Reproduction and original failures

Set DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0 before dotnet. Build Erlang.Compiler and Erlang.Tests with dotnet build -m:1 --no-restore --no-dependencies using isolated prepared outputs. Run the [364 exact case names](selected6-tests.txt) via Erlang.Tests.dll --report and repeated --case arguments. Use [the corpus invocation](compare-control-2.ps1) with the pinned generated inputs and an explicit list. Reuse reference disassembly only for diagnostics. [Source admission](tested-source-admission.json), [resource plan](tested-source-resource.json), [MFA](tested-mfa.json) and [checksum records](tested-source-bindings.json) cover the changed inputs.

The original [value range](base-case.log), [argument](before-projection.log), [mandatory restore](before-restore.log) and [missing kill](before-kills.log) failures are preserved. The initial [host startup error](format1-write.log) occurred during concurrent builds. Serial staging and the [final layout check](layout6-check.log) passed. The third extension stopped after [11 progress rows](extended-3/report.json.progress.jsonl) without a report. Its rows do not enter the final measurement. The subsequent compiler changed kill placement.

The [initial project test failure](final-0.log) on [the product fixture](product-frames/product_probe.erl) showed three slots in trimmed/1 against one in the parent and OTP. Moving allocation after closed projection simplification restored [one slot](product-frames/compiler6.log). The existing expectation is unchanged. Moving copy propagation with allocation had increased erl_types:t_fun/2 from one home to two. [The reduced record input](guard2/guarded_construction.erl) also required [two slots](guard2/compiler5.log) against [one in OTP](guard2/otp.log). Separating early copy propagation from later allocation restored [one](guard2/compiler6.log). The [permanent regression](before-guard.log) failed on that intermediate compiler. The final focused suite extends the test assembly used for the recovered case with this additional fixture. The final compiler was rebuilt and all selected cases and releases were rechecked. ERTS checks were repeated for the four images changed since candidate four. The other 20 results were reused after verifying matching whole-file SHA-256 values.

### Instructions and execution

The [normalized instruction comparison](tested-instructions.json) covers 2549 OTP functions in 24 different files. Matches moved from 958 to 958, gaining 0 and losing 0. Width arrays list OTP, parent, candidate. 25 functions use fewer slots. 3 new frame widths agree with OTP and 0 previously matching widths changed. The diagnostic excludes equal files.

In demo:init/1, 10 slots became 9. The first mismatch moved from an omitted y7 kill at normalized index 93 after allocation to an extra save at 151 before heap construction. [The next diagnostic queue](heap-review.json) identifies possible adjacent heap checks around make_fun3 in the preceding candidate. A candidate pair is a lead for review and does not establish that combining it is safe. The two remaining differing functions are init/1 and handle_event/2. The latter still allocates before constructor dispatch. All section comparisons are in tested-images.json.

[13 focused cases](test-pilot-6.json), [180](tested-1.json), [168](tested-2.json) [two whole-module cases](tested-0.json) and the [recovered case](recovery-6.json) passed. The final expanded regression also covers overlap, missing definitions, guard failure, a GC barrier, and a required restore. [All 24 different images](native6/results.json) loaded and executed module_info in separate ERTS processes. The [SNMP driver](usm/check.eval) produced identical results for 64 local no-authentication inputs under OTP, parent and candidate. The [compiler driver](driver6/results.json) reproduced the same compiled pattern_matrix image digest and four results with erl_lint and beam_core_to_ssa in all three variants. These checks do not exercise the wx GUI or prove all paths.

[Readiness](summary-readiness.json) compares with the historical full Part 2129 report. No full project regression, native matrix or uncached 1,366-file acceptance was run in this focused iteration.
