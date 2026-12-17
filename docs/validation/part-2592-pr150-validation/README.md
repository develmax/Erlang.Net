# Part 2592 • PR 150 and the compact compiler

The measured revision is `12d2a9a72b567fab427b90bc9a034a775e9eeab7`. GitHub merged [PR 150](https://github.com/develmax/Erlang.Net/pull/150) as `023f3a16cf611affc8fb781b6edcb2f1882ca17f`. Both have tree `426d2092ac6389436b9a318ee9cd3bde47b6cf63`. The oracle is the Windows OTP 29.1.1 release, pinned source `ad05823719d77c8faee87348ea39513d4e2f99c5`. No work-in-progress pass generator or translated compiler participated in these results.

## Regression

- [The original ten failures and the first nine-fix attempt](../part-2591-frame-repair/README.md) precede this measurement. All eleven targeted cases passed. The [52 adjacent controls](controls.txt) [passed](adjacent/report.json) in 86.546 seconds on the same compiler, runtime and test assembly.
- [Full managed report](regression/full-managed.json) contains 10,718 passes and zero failures. `tools/validate.ps1 -Part All -TestRuntimeVersion 10.0.11` ran under SDK 10.0.400. The [first build](regression/initial.log) exhausted Windows commit. [A constrained build](regression/limited.log) exhausted the compiler heap. The recovered run reached the [Syntax library restore](regression/continued.log) after the full harness, catalog, hybrid controls and earlier library packages. It then exhausted disk space. Preserved failure excerpts use logical checkout roots.
- Following removal of superseded binary outputs, the identical validation script and revision supplied [the remaining block](regression/resumed.json). It ran Syntax through Gui, the package consumer, tool installation and packaged readiness in [498.588 seconds](regression/suffix.json). The script directory was rebound to the original tools directory. [Coverage and hashes](regression/coverage.json) record the interrupted run and successful continuation separately. The top-level command did not exit successfully in one invocation.
- [CLR validation](https://github.com/develmax/Erlang.Net/actions/runs/50099058784) succeeded, including [7,845 platform tests](https://github.com/develmax/Erlang.Net/actions/runs/50099058784/job/154465485377). [Native GC825](https://github.com/develmax/Erlang.Net/actions/runs/50099058466) succeeded. The automated review summary at the measured SHA reports no findings. The review and inline thread lists were empty.
- [Readiness](readiness-result.json) compares the previous immutable Part 2129 full report. [Registered MFAs](registered.json) remain unchanged for all 21 modules.

## Independent release selection

[Erlang.BeamCorpus](../../../tools/Validation/Erlang.BeamCorpus) compiled [78 specified files](release.txt) without a result cache, two jobs, in [307.753 seconds](cohort/receipt.json). The diagnostic process returned 1 for the differences. No previous image was supplied as compiler input.

| Evidence | Result |
| --- | --- |
| [Complete files](cohort/report.json) | 50 Equal, 27 Different, 0 Unsupported, 1 SourceRejected, 0 CompilerError |
| [Shared 65 paths](cohort/checks.json) | 41 Equal in both runs, +0 gained, 0 lost. Four differing candidates changed bytes. The original 12 controls all matched. |
| [Hashes and instruction section](cohort/images.json) | 50 Code sections equal. The rejected source produced no candidate. |
| [Normalized instructions](rank/normalized.json) | 2,643 of 4,450 function comparisons equal across the 77 outputs, including 266 of 266 on the original 12. |
| [Native admission](cohort/native-results.tsv) | 77 of 77 generated images loaded and ran module_info under Windows ERTS. |
| [Driver results](behavior/results.json) | 14 of 14 selected outcomes matched. The [initial report](behavior/initial.json) records unlike source paths for the compiler drivers. Running both sides with the same fixture path removed that input mismatch. |

The [first opcode events](rank/first-events.json.gz) and [group totals](rank/totals.json) were computed by rank-opcode-differences.eval with reused reference disassembly. The largest overlapping groups are frame width (23 files, 242 functions), early frame placement (20 files, 423 functions) and branch targets (20 files, 206 functions). Exclusive root-cause counts are unknown. [Raw comparison terms](rank/functions.terms.gz) preserve the function evidence. The pending general pass work must be measured independently.

The compact corpus adapter rejected merl_transform with ERL003. Its release recipe requires a temporary transform provider and a second compilation. [Prior hosted-transform evidence](../part-2590-merl-transform/) concerns the frontend. This selection covers neither a full release build nor an upgrade of the baseline.
