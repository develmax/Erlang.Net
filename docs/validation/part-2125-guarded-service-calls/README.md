# Part 2125 — Guarded call frames and reductions

Parent f248a8233f38baee2a69c9a90e298cdae63f07d7. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA256 B41E8CD2AA241C62A2D350D2424C071C1B0B125F38428BB3513219D50DD1A2DB.

## Files

Erlang.BeamCorpus compiled the [twelve](sample/modules.txt) without result reuse in 4.534 s at 09:49 MSK. [Whole-file comparison](sample/byte-check.json) returned 9 Equal and 3 Different (exit 1). [Three separate controls](controls/byte-check.json) remained Equal in 1.151 s. Both scopes had zero Unsupported and zero SourceRejected. [Only os_mon changed](final-physical-delta.json), gaining all 8,052 bytes, SHA256 558786ff1e07c30af61e5d8c8aefab0cc4b288b17d83631512147b9de38458a1. No losses.

## Evidence

- [Parent failure](parent-focused.log) and [compiler diagnostics](first-build.log) preserved. Qualified pattern types to avoid the nested Pattern method. The [first candidate](single/report.json) reached 12/14 functions. Both remaining branches used dynamic remote syntax. The [second candidate](expanded/report.json) covers both parser forms. The test now checks each form and an unknown flag.
- [Instructions](instructions/entry-delta.json) advanced from 223 to 230 of 266, with os_mon at 14/14. [Outstanding](instructions/differences.tsv) are 36 differing functions and one extra. The opcode rank counts the entire input set in its image header. Only byte-check.json determines file equality.
- [Focused tests](focused.log) passed 61/61. Pinned ERTS loaded both images. [Isolated VM probes](native/os_mon.eval) for Windows service flags, valid, invalid and missing configuration, unavailable server, exception propagation and invalid port options matched [reference](native/reference.log) and [candidate](native/candidate.log). No system services started.
- Admission and SDK style checks passed. Readiness reuses Part 2071 as historical full baseline. No fresh full regression or release-wide acceptance.
