# Part 2169 — Stack reductions, shared terminals and reachable definitions

Base 0eb217803cc0fdbc26f223b6734c27ed26322637. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 5ED0FD738773B6709B689C2F4B78907A3123A71A15B07E2E0A33B4C64C45292D, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [14-path sample](package/byte-check.json) | 4 | 10 | 0 | 0 | 371.252 |
| [Earlier matches](controls/byte-check.json) | 769 | 0 | 0 | 0 | 215.052 |

New whole-file matches are diameter_dict_parser, yeccparser, xmerl_b64Bin, xmerl_xpath_parse. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2168, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 773 equal and 10 different on 783 distinct paths. These measurements exclude 583 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 3496 to 5271 of 6348 on 14 generated parsers from the Part 2159 census, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 17 pairs. The release probes exercised parse, parse_and_scan, format_error and malformed inputs, including a valid token sequence for yeccparser and empty input for xmerl_b64Bin. Independent cases exercised stack projection, missing values, wrong tags, sharing, missing integer keys, function references and protected exceptions. Outputs agreed for all pairs. Strict fixture comparisons including label numbers matched 1/11 transfer_probe, 1/10 beam_reachable_stack and 2/10 stack_columns functions. No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [parent](initial/parent-focused.log) failed the shared destination assertion. The [first image](initial/a/report.json) failed [disassembly](initial/loader.log) due to a stale local label. The next builds fixed list facts, identity projections and cursor aliases. Build c matched 104/104 normalized reference functions but retained an unreachable private definition. Build d matched both files. The next two compiler builds failed with CS8126 and CS0119. Fixed the tuple element name and qualified the pattern type. [Build g](initial/g/report.json) matched all four files. The first [MFA check](initial/initial-mfa.json) and [readiness](initial/initial-readiness.log) rejected the old CodeGeneration source hash. Refreshed that one binding.

The explicit [selection](selected-tests.txt) passed 1632/1633. [One failure](initial/focused-930.log) expected a record test inside a private function with no callers. [Pinned OTP](relay-otp.log) emitted only identity/1 and module_info/0,1. Keep the original one-check contract under no_module_opt and independently require the optimized function list. The [affected rerun](relay.json) passed 2/2 without changing the compiler. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
