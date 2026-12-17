# Part 2360 — Bounded integer requests and projected replies

Base bff448066e46d6104e98405366b8894b569c3e49. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 37f4b406f1303eaccc0aecefa7a407222e983a90217fc777d8060480b1c85569. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2359](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 29.84 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.133 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 30.712 |

43 of 51 whole files agree. No file gains or losses within this scope. The control selector found raw_file_io_deflate. The two additional controls inet_dns_tsig and core_parse cover the previous binary projection path. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1510 to 1513 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, get_file/1, pread/3 and pwrite/3 match. No previously matching function was lost. The bounded_requests fixture checks a signed eight-bit interval, a nonnegative length, an empty list result, distinct fallback domains and a zero-length read. See the independent [assembly](native/fixture-reference/bounded_requests.S) and [direct output](native/package/bounded_requests.gen).

The synthetic `fetch/3` and `get/1` retain explicit arity checks where OTP proves a nil-or-pair union. The synthetic first tuple element lacks OTP's inferred interval. Execution agrees for both images.

The [parent failure](initial/parent-focused.json) reproduces premature frame allocation and excess spills. Only the length survives the call when a nested response guard needs it. The [selected tests](combined-tests.json) passed 27/27. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise integer boundaries, invalid inputs, zero-length reads and reply fallthrough. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
