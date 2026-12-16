# Part 2151 — Guard retries, shared terminal branches and filtered inputs

Base 6a6d5f765a504eef331bf34b5e97858e36d487a8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 38B40DDF484DE960FF7436E19740FBD9B54FEF4C4F9D932DB4D535C602E84615, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [76-path sample](package/byte-check.json) | 8 | 68 | 0 | 0 | 21.705 |
| [Earlier matches](controls/byte-check.json) | 155 | 0 | 0 | 0 | 21.853 |

New whole-file matches are ct_repeat, cth_log_redirect, typer, mod_alias, mod_disk_log, mod_security, kernel, target_system. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the 12 Part 2149 gains and the eight from Part 2150. prim_eval uses the assembly input. Total 163 equal and 68 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 888 to 981 of 2169 on the 76 paths remaining after [Part 2150](../part-2150-checked-receivers/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 15 pairs. Checks include the safe kernel init and rejection, Typer version, alias and security errors, invalid install arguments and encoder entry points. Four independent fixtures test guard retries, argument order after catch, early filtering, invalid inputs, nested pair ranking, stack reuse after list construction and preservation of a second use. They establish only the behavior and instruction properties exercised. Synthetic disassembly still differs in other details. No live server or system installation was attempted.

## Local validation and failures

The [parent test](initial/parent-focused.log) failed on the distinct retry and projected tail assertions. [Iteration evidence](initial/) retains the original build and dispatch failures and the intermediate disassemblies. An initial PowerShell invocation split a scalar argument into characters. The corrected runs pass a string array. The last target_system difference required ending a source interval immediately after its cons, before spilling X0. ct_repeat matched instructions before its lifted bodies matched in file order.

[Explicit checks](selected-tests.txt) passed 1522/1522. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
