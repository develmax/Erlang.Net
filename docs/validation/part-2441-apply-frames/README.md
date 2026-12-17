# Part 2441 — Sink empty frames to owned dynamic apply edges

Base c47ded1d7fd4deae0da8b6cae4a891fd87c61f28. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d63939269cb6d7fae48e9e24bbd8d94d11ad9dc1958d864da92ed651eb17a863. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 17.177 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 16.714 |
| [Focused controls](controls/byte-check.json) | 10 | 0 | 0 | 0 | 6.903 |

10 of 34 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects dynamic apply and an external tail in one function. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 381 to 383 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). get_socket_opts/3 set_socket_opts/3 now match in the normalized comparison.

Move an empty allocation past a side effect free equality test when only the dynamic edge needs it. Preserve the original live count and exclude shared labels, live slots and trapping external tails. Reuse the existing tail call and allocation writer.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated on both alternatives and used a framed static tail.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check ordinary, empty and dynamic paths, a missing callback and a guarded case with live slots. Compare get and set on both callback paths using a loopback socket with no packet transmission. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
