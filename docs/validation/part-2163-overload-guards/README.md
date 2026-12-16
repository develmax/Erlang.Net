# Part 2163 — Guard projection and command overloads

Base 586aea5514f9f9d5a8722a107fc5e6128b33fcbc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 D23D1B8C60F391741EBCE23E7D76752C4392A57660AA926158A4659981A2A5E6, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [34-path sample](package/byte-check.json) | 4 | 30 | 0 | 0 | 19.925 |
| [Earlier matches](controls/byte-check.json) | 743 | 0 | 0 | 0 | 165.560 |

New whole-file matches are wxImage, wxListCtrl, wxSizer, wxWindow. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2162, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 747 equal and 30 different on 777 distinct paths. These measurements exclude 589 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 985 to 1011 of 1680 on a mixed baseline of 30 residuals from [Part 2162](../part-2162-singleton-columns/README.md) and four wx modules from the Part 2159 diagnostic groups 2, 3 and 4, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. The four wx probes exercise error paths before GUI dispatch, including invalid arguments, class checks, bad options, callbacks and a missing environment. No live GUI behavior was tested. Two independent fixtures exercise dimension guards and the environment lookup. All six output pairs agree. Normalized instructions agree for 5/5 window_fields functions and 2/6 command_index functions. The repeated binding, guard and module_info labels remain different in that fixture. See [diagnostics](initial/package/). No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [first build](initial/a-build.log) exposed an ambiguous pattern reference. [Iteration b](initial/b/report.json) matched two files. [Iteration c](initial/c/report.json) corrected the four remaining overloads. [Iteration d](initial/d/report.json) checked environment freshness and closed empty-list inputs. The [parent compiler](initial/parent-focused.log) failed the new regression. The [updated compiler](initial/d-focused.log) passed. The [explicit selection](selected-tests.txt) passed 1621/1621. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
