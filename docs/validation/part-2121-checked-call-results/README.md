# Part 2121 — Keep checked call results live through effects and record joins

Parent `6c6ea765b8647b11ed4096263e7d9b503d2dd0f5`. SDK 10.0.400. Compiler SHA-256 `6194945CBFC1C81B758D89A6BA9B912114D2F9C697C3846AE8C1FC26CB53D6F0`. Windows OTP 29.1.1 pinned at `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| Fresh single-worker Erlang.BeamCorpus run | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Same twelve](sample/modules.txt) | 5 | 7 | 0 | 0 | 4.5414786 |
| [Separate controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 0.9284245 |

[Full byte comparison](sample/byte-check.json) gained log_mf_h, lost none. [Only this file changed](final-physical-delta.json), from 8,720 to 8,592 bytes, SHA-256 `3e03be0b7869f188f8dcfb24f6eb3e254ba0b70dd71c396568fa1b2e2119a349`. [Controls](controls/byte-check.json) stayed equal. The cohort returned exit 1 for seven differences. The [opcode ranking](final-rank.terms) includes all twelve inputs in its different_images field. The complete byte arrays determine acceptance.

[Initial failure](parent-focused.log) reproduced outgoing saves in the wrong slots. [Initial build](build-1.log) caught pattern name shadowing and nullable flow. The [first pass](single/check.log) missed an alias introduced by terminal case reuse. The [next check](joined/check.log) incorrectly compared operand kind instead of TypeIndex. The [larger fixture](joined-focused.log) exercises an alternate field order, different tags, arithmetic guard and local producer. Local result analysis initially lost the pair proof for an aliased return after an effect. [All opcodes then matched](carrier/log.ops) but [Type differed](carrier/byte-check.json). The [wire regression](type-red.log) pins binary alignment through term_to_binary. Unknown callers, foreign size functions and exported inputs cannot justify a private size bound.

[Focused tests](focused.log) passed 45/45 with explicit --case selection. Normalized [instructions](instructions/log.actual) rose from 12 to 17 of 17 for log_mf_h. New matches cover file_open/2, write_index_file/2, put_int16/1, init/1 and handle_event/2. Overall 199 to 204 of 266, two extra entries, none missing. The [cumulative comparison](instructions/entry-delta.json) uses Part 2109, retaining the [remaining functions](instructions/differences.tsv). Only unchanged disassemblies were reused.

[Windows ERTS probe](native/log.eval) loaded both images separately and verified rejected limits, invalid state, false and throwing predicates, event size, readback, reopen, rotation, index wrap and a missing directory. [Reference](native/reference.log) and [candidate](native/candidate.log) agreed. Fresh directories isolate effects. Source admission passed 13/13 and Resource529 passed 5,779 rows. The [readiness baseline](readiness-result.json) remains Part 2071. Full project regression and 1,366-image release acceptance remain open.
