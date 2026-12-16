# Part 2173 — Typed literal cases and generator bounds

Base c434da617a6480002b885465d97ed90ccc5e1352. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 D9C5D43ACFB2868188B52EBD645F9BB3678F4D8EC8548A35D61D8C6D5781444F, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 11.294 |
| [Resolvers](package/byte-check.json) | 3 | 0 | 0 | 0 | 8.462 |
| [Earlier matches](controls/byte-check.json) | 793 | 0 | 0 | 0 | 256.131 |

New whole-file matches are megaco_binary_name_resolver_v1, megaco_binary_name_resolver_v2, megaco_binary_name_resolver_v3. No losses among the controls, including the initial 12, the next 48, 72 additional files and three controls. prim_eval uses the assembly input. Total 796 equal and 0 different on 796 distinct paths. These measurements exclude 570 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes. One worker compiled the final sample and two workers compiled controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

## Instructions and behavior

[Normalized functions](delta.json) increased from 86 to 201 of 201, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. The comparison uses fresh Part 2172 generated inputs. [Residuals](differences.tsv) and [groups](groups.json) also check extra definitions.

[Native checks](native/results.json) loaded and exercised both images in separate single-scheduler Windows VMs for 5 pairs. Checks cover profile and dial plan conversion, domain normalization, invalid records, event parameters, nested property selection, and failures on an invalid suffix or numeric key. Two independent programs cover typed and untyped tuples, short and improper lists, shared prefixes and preservation of the failing selector. Behavior compares output bytes and exit status. Strict fixture instruction comparisons including raw labels matched 5/6 typed_prefixes and 4/4 key_columns functions. The open input loose/2 uses a general checked path. These fixtures remain outside the release cohort.

## Local validation

[Build a](initial/a-build.log) captured a failure label before definite assignment. Resolve the label after accepting the dispatch plan. [Run b](initial/b/report.json) matched all normalized functions but differed in Code, Type and Attr. The upper guard had referred to the unbounded any() entry instead of the term-order lower bound on the successful edge of the first comparison. The missing type record shifted the subsequent arithmetic operand index. The fix restores the lower bound and reuses the general prefix and numeric switching logic. [Run c](initial/c/report.json) matched all three whole files.

The [parent](initial/parent-focused.log) failed both new assertions. The [selection](selected-tests.txt) passed 573/573. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
