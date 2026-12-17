# Part 2366 — Tuple fields in reversed lists

Base 28cdd5c13647e2937a07a81ab9cb9557b9c3c964. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9b2907cb4eef4fd9c2fa73682e9392dae34b76a82231cdb91e4a9f6433ecfc7f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2365](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 29.074 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 23.537 |
| [Focused controls](controls/byte-check.json) | 5 | 0 | 0 | 0 | 11.293 |

45 of 53 whole files agree. No file gains or losses within this scope. Controls include the one strict hit and the first four other list reversal candidates in the broader scan. One candidate worker and up to two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1522 to 1524 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, pread_1/3 and pread_2/3 match. No earlier matches were lost. The reverse_commands fixture covers signed boundaries, empty and improper lists, return alternatives and an exported entry that retains tuple and arity checks. Its exported negative control still has a different instruction schedule. See the independent [assembly](native/fixture-reference/reverse_commands.S) and [direct output](native/package/reverse_commands.gen).

The [parent failure](initial/parent-focused.json) checks the live frame at list deconstruction, binary construction and retained tuple checks. The [selected tests](combined-tests.json) passed 17/17. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise list order, signed bounds, reply projection, an improper spine and the public negative control. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file and exercise vector reads with partial reads, EOF, zero lengths, empty lists, invalid inputs and range failures. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
