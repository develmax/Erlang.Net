# Part 2168 — Partition folds and list facts across calls

Base 26e586fe60a7262f57bd0cf6b5f009456156a9f8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 36C67813F239A89AE0DDC794AE9EBB552761749D06CA313317808626613AB751, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [30-path sample](package/byte-check.json) | 2 | 28 | 0 | 0 | 16.608 |
| [Earlier matches](controls/byte-check.json) | 767 | 0 | 0 | 0 | 190.927 |

New whole-file matches are ct_make, make. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2167, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 769 equal and 28 different on 797 distinct paths. These measurements exclude 569 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 335 to 382 of 1004 on 30 residuals from [Part 2167](../part-2167-state-columns/README.md), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 5 pairs. Release probes ran all and files with noexec on isolated source directories. Tests covered a nonempty input, an empty file list and malformed options. No BEAM was written by these probes. Independent programs tested proper and improper generator inputs, both branches of a partition, unknown pair elements, nested guards, one and two captures and errors on open inputs. All five pairs produced identical output. Strict [fixture listings](initial/package/) match 5/11 partition_rows, 2/17 beam_grouped_cursor and 7/14 beam_list_flow including label numbers. No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [parent](initial/parent-focused.log) failed the new partition assertion. A repeated success label after the boolean selector broke [both builds](initial/a/report.json). The first diagnostic source lacked include resolution. Using the kernel record declarations [located the duplicate](initial/stack2.log) in the projection graph. Temporary instruction diagnostics [confirmed](initial/b/report.json) two successive identical labels. Removed the redundant emission and diagnostics. [Build c](initial/c/report.json) matched 54/71 functions. [Build d](initial/d/report.json) reached 63/71 with slot, selector and list-tail differences. [Build e](initial/e/report.json) matched both files. The [explicit selection](selected-tests.txt) first passed 1624/1625. The [generator test](initial/) exposed loss of the nil test when the list spine was proper but the elements had no pair proof. Generated mappers now keep their dedicated failure analysis. The [affected subset](rechecked.txt) then passed 780/780, including the original failure and the new assertions. The remaining 845 cases passed on the preceding package build. Both complete comparison lists and all five ERTS pairs were rerun. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
