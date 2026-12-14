# Part 2161 — Guarded scans, constrained key searches and measured packet fields

Base a475bd607e5fae8cd13c4f4d5d487b04ea612d99. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 925E15D84C5A50C153846D2F9DAFC14E48AF58216568F1F48B8ABB813FD6D6F2, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [33-path sample](package/byte-check.json) | 3 | 30 | 0 | 0 | 17.786 |
| [Earlier matches](controls/byte-check.json) | 736 | 0 | 0 | 0 | 165.037 |

New whole-file matches are edoc_scanner, inet_dns_tsig, supervisor_bridge. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2160, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 739 equal and 30 different on 769 distinct paths. These measurements exclude 597 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 362 to 405 of 1074 on the 33 paths remaining after [Part 2160](../part-2160-projected-lists/README.md), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. The release probes exercise scanner escapes, concatenated strings, TSIG option rejection, packet signing and verification, missing signatures, report rendering and malformed child data. All six output pairs agree. The synthetic key and cursor modules match 4/4 normalized functions each. The measured prefix wrapper agrees. The separate bitstring mapper in the same fixture still uses an iterative loop instead of the OTP recursive helper and affects labels and function order. See [diagnostics](initial/package/). These checks cover only the exercised inputs.

## Local validation and failures

The [initial build](initial/a-build.log) caught a nullable tail. [Run b](initial/b/delta.json) still differed on eight functions. [Run d](initial/d/report.json) matched all 70 normalized functions but missed the packet binary unit in the Type table. The successful binary_part continuation proves a byte boundary. [Run e](initial/e/report.json) confirmed three identical files.

An initial fixture incorrectly assumed that a returned tuple with a floating key would fail a literal integer match after keyfind. [OTP](initial/fixture/key_pairs-fixture-reference.log) eliminated the key comparison. The [two probe outputs](initial/probes/) exposed the difference. The new test explicitly requires the pinned result. Singleton integer keys retain a typed union at the tuple test. Ordinary exact equality is unchanged. The initial fixture disassembler also assumed equal helper sets. The final comparison records missing helpers. The [parent compiler](initial/parent-focused.log) failed the key pair assertion. The [updated compiler](initial/f-focused.log) passed. The [explicit selection](selected-tests.txt) passed 1621/1621. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
