# Part 2154 — Closure arguments, binary contexts and generator shapes

Base bb41d100fae7341257b249c64484c155f5aeb2d1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 EAE680EA726328C4E21F5830FC9F996FD49844C416368992723EAFB30EE2C62D, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [55-path sample](package/byte-check.json) | 4 | 51 | 0 | 0 | 21.972 |
| [Earlier matches](controls/byte-check.json) | 176 | 0 | 0 | 0 | 28.943 |

New whole-file matches are ct_ftp, dialyzer_behaviours, http_request, crashdump. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2153. prim_eval uses the assembly input. Total 180 equal and 51 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 629 to 680 of 1656 on the 55 paths remaining after [Part 2153](../part-2153-record-matrices/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 7 pairs. The probes cover missing files and malformed headers, OTP Dialyzer code server and PLT callback diagnostics, header normalization and a local gen_server peer for FTP requests. Independent sources check tuple provenance, projection dependencies, recursive callback captures, malformed segments and missing else arms. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent test](initial/parent-focused.log) failed on a projected argument and recursive closure. [Initial evidence](initial/) records a missing helper, a local name collision and a missing namespace import. The first complete instruction match on crashdump retained one extra byte in Type. A binary match context shares the bitstring type flag but omits the size unit. The permanent check reads the serialized metadata flags.

[Explicit checks](selected-tests.txt) passed 1557/1557. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. A trailing empty line in SharedTaggedArityPredicate.cs failed git diff --check after measurement. Removing the final extra LF and refreshing affected hashes passed [layout](after-eol/style-check.log), [source checks](after-eol/source-admission.json), [resource](after-eol/source-resource.json), [MFA](after-eol/mfa.json) and a compiler rebuild. The first isolated rebuild lacked Erlang.Runtime.dll at GenerateDepsFile. Populating the output directory with the unchanged project dependencies allowed [the rebuild](after-eol/with-dependencies.log) to complete. The [method body comparison](after-eol/il.json) covers all managed method bodies including headers and exception regions. Counts above refer to the measured compiler before the whitespace correction. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
