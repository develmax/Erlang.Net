# Part 2170 — Nested inlining, guarded reductions and writable accumulators

Base cef14560bdf653bc835c8207e75d9e95dbe4ce47. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 D241AF0EB4559A6FD0A15E302462891FA19F99BB3AC7FB555BFAB3DC2337E9E7, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [10-path sample](package/byte-check.json) | 5 | 5 | 0 | 0 | 346.633 |
| [Earlier matches](controls/byte-check.json) | 773 | 0 | 0 | 0 | 228.462 |

New whole-file matches are core_parse, edoc_parser, megaco_text_mini_parser, xref_parser, xmerl_xsd_re_parse. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2169, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 778 equal and 5 different on 783 distinct paths. These measurements exclude 583 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 4856 to 5508 of 5933 on 10 generated parsers from [Part 2169](../part-2169-parser-stacks/README.md), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 14 pairs. The release probes exercised ordinary parsing and scanning, errors and exception handlers. Coverage includes successful and invalid IP addresses, port numbers and Unicode block names, scalar ranges, formatting, EDoc references, and empty, byte and partial-byte Core literals. Four independent programs tested nested inline depth, protected append, reduction arguments and trimmed list inputs. All results agreed. Strict fixture comparisons including labels matched 8/8 explicit_depth, 5/5 checked_append, 0/10 stack_calls and 6/7 mapped_tail functions. No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [parent](initial/parent-focused.log) failed the new inline depth assertion. The first source integration exposed a naming collision with the Jump opcode in [build c](initial/c-build.log). Use JumpTo. [Build d](initial/d/report.json) emitted is_nil without its register, consuming the final return opcode. Added the register and fixed range and unit annotations. The short argument list in [stack_calls](initial/stack-initial.input) raises function_clause in both VMs because the match is in the function head. Corrected the probe. The initial test output lacked a [runtime dependency](initial/missing-runtime.log). Populated it from the parent test dependencies and rebuilt against the selected compiler.

[Initial comparison](initial/package/report.json) found 3 matches and 7 differences. An unadjusted slot after trim 1 caused 22 function losses in the mini parser. The [loader](initial/package-megaco_text_mini_parser-generated.log) and a separate [fixture](initial/probe-g-mapped_tail-generated.log) rejected the generated files. Track the moved input in Y0 and check both alias and non-alias cases. [Build h](initial/h/report.json) matched both remaining small files. Added the grammar's explicit eof token to exercise successful XML expressions alongside the original syntax errors.

The [selection](selected-tests.txt) passed 1734/1735 initially. The [protected try test](initial/focused-465.log) timed out during concurrent runs. The [dependent selection](rechecked.txt) passed 346/346 with the same time limit on the revised compiler. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Two current raw source hashes changed in the MFA ledger. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
