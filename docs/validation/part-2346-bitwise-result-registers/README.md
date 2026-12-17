# Part 2346 — Register lifetimes for nested bitwise results

Base 370537844aaa3d15ca11bf2671b0dda6bb38c972. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c432a66126a74c537b07a4b9bffd8fd32b32b2bb2fbe7c1e34c27eb11ecff4dc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2345](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 38.526 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 35.369 |
| [Focused controls](controls/byte-check.json) | 42 | 0 | 0 | 0 | 168.194 |

82 of 90 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1486 to 1487 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). ram_file i32/4 now reuses X0 and X1 through six GC BIFs with four live inputs. See the independent [assembly](native/fixture-reference/bit_tree.S) and [direct output](native/package/bit_tree.gen).

The [parent failure](initial/parent-focused.json) reproduces redundant copies. The repeated operand case keeps its original register occupied until the second use. The guarded clause retains its test. The [selected tests](combined-tests.json) passed 18/18. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover signed, zero and large integers, repeated operands, a non-integer exception and a guard failure. [Public execution](native/public/results.json) covers a zero-byte copy, a partial copy, the remaining bytes, invalid lengths and descriptors, start and stop of a temporary application with a local callback, get_child/1, stop/1 and a dead peer. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
