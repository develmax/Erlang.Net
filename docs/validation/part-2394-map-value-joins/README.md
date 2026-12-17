# Part 2394 — Propagate the map value union across recursive updates and projections

Base 1d8215d377b2a0b6f6f68f1e50b46ba3c0c6a0bc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d9ba4f1df8beefdf9b8c28ffb29123a6d7c6e48666633b28f55845348d3ea269. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 17.585 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 17.91 |
| [Focused controls](controls/byte-check.json) | 25 | 0 | 0 | 0 | 10.429 |

68 of 73 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a map association with list construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1577 to 1579 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). drop_msg/1 and update_buffer/2 now agree.

Follow map values from literal seeds through local calls, recursive updates and field projections. Preserve the integer and list union across keys. Keep the second clause reachable if a field is missing and defer pure list and tuple construction until the nested map call returns.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 32/32 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent lost the projected type and constructed the list before the nested map call.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks empty, partial and saturated input, repeated overflow, order and a malformed tail. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
