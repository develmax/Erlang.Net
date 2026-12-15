# Part 2349 — Tuple lifetimes across successive calls

Base 06c92e6167056dbf31dc009bc505219e84377e4b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 637c425571b2c9c0dc1bde63a9167cfc48a186ed8e4d809839b2fa7f92750e7e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2348](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.465 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 28.93 |
| [Focused controls](controls/byte-check.json) | 136 | 0 | 0 | 0 | 192.595 |

176 of 184 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1492 to 1493 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). ct_conn_log_h pretty_title/1 uses the retained tuple to read the client after actionstr and serverstr. See the independent [assembly](native/fixture-reference/alias_fields.S) and [direct output](native/package/alias_fields.gen).

The [parent failure](initial/parent-focused.json) reproduces an early projection and register exchange. Without another use of the tuple the independent negative case keeps both extracted fields. The single-use unpack/1 variant still reads its field earlier than OTP. The other three fixture bodies differ only in source paths. The [selected tests](combined-tests.json) passed 78/78. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover list and tuple results, a separate argument, repeated inputs and a malformed record. The initial [probe failure](initial/parent-public/original.log) occurred on both images because the test I/O server passed a nested format directly to io_lib. Flatten the format in the test server as in Part 2342 and retain all content checks. The [public probe](native/public/results.json) checks an HTML log header and client title via ct_conn_log_h. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
