# Part 2124 — Propagate closed local return alternatives through branches

Parent e52a27e1fc7faad2066627a66966ddacc74fae85. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA256 2342FC6B3DF52D53A476A25B85AECCC1CDF20B585C657284D7AC0CFF20F2DF6A.

## Files

Fresh Erlang.BeamCorpus compilation on 13 December. The [fixed twelve](sample/modules.txt) took 7.145 s, 8 Equal and 4 Different (expected exit 1). The [separate controls](controls/modules.txt) took 2.782 s, 3 Equal. Both scopes have 0 Unsupported and 0 SourceRejected. [Only net_adm changed](final-physical-delta.json). One gain and zero losses. [All 9,840 bytes](sample/byte-check.json) match, SHA256 9016893e45cc2ac4151b6727fb836250530ca9f9e2c82d260982b8662b12ca50.

## Diagnostics and behavior

- [Original failure](parent-focused.log) reproduced on the parent. The single and merged directories preserve intermediate checks before projecting nested singleton aliases in the alias run. The permanent case includes an unexpected atom that must retain case_end.
- [Instruction comparison](instructions/entry-delta.json) advanced from 212 to 223 of 266 reference functions, including 23/23 in net_adm. The [remaining list](instructions/differences.tsv) has 43 differing entries and one extra. Cached reference disassembly serves only diagnosis.
- [Focused tests](focused.log) passed 57/57. The pinned Windows emulator loaded each image separately. [Local hosts, guards and failure paths](native/net_adm.eval) gave identical [candidate](native/candidate.log) and [reference](native/reference.log) results. No distributed network coverage claimed.
- Source admission and style passed. Readiness uses the historical Part 2071 full snapshot of 10,718 tests. No fresh project regression or 1,366-file acceptance in this iteration.
