# Part 2363 — Closed mask folds over state pairs

Base 7831814beb3d05a025cb0426614fce4d6e17b59f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 3747e798508ced8700d5659c127c0e92e02b05f3dcd25dd09258b4849227533d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2362](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 23.274 |
| [First pass](initial/first/package/report.json) | 40 | 8 | 0 | 0 | 22.36 |
| [Earlier dispatch](initial/second/package/report.json) | 40 | 8 | 0 | 0 | 28.019 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.391 |
| [Focused controls](controls/byte-check.json) | 14 | 0 | 0 | 0 | 113.565 |

54 of 62 whole files agree. No file gains or losses within this scope. The selector uses band/bor instructions, tuple projections and dispatch or local calls. One candidate worker and one control worker. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1517 to 1519 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, open_mode/1 and open_mode/2 match. No earlier matches were lost. The flag_pair fixture covers a noncontiguous mask, an unchanged pair, prefix insertion and an exported variant. See the independent [assembly](native/fixture-reference/flag_pair.S) and [direct output](native/package/flag_pair.gen).

The uncontrolled exported fold unsafe/2 keeps its arity tests. Its instruction stream still differs from OTP. Its tested values and error classes agree.

The [parent failure](initial/parent-focused.json) checks closed pair dispatch, list guard elimination and the exported counterexample. The [first revision](initial/first/focused-0.log) also failed this check and changed no candidate instructions. Direct analysis of the parsed fixture produced a 0..15 interval. Moving analysis before general clause selection [still failed](initial/second/focused-0.log). ReuseEntryTupleCarriers had replaced an unchanged pair with its input alias. The proof now checks that alias against the corresponding parameter. Compare the probes after tuple reuse on the [first](initial/first/probe-alias.json), [second](initial/second/probe-alias.json) and [corrected](native/bin/probe-alias.json) compilers. The diagnostic harness selected managed dependencies explicitly after trying to reflect over a native zlib DLL. The two unchanged C# files retained their second-pass layout proof by content hash. Arithmetic line metadata follows the operation source. The [selected tests](combined-tests.json) passed 27/27. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise arithmetic errors, malformed pairs, improper lists, alternate flag values and repeated options. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. The probes check six valid mode combinations, improper lists, invalid modes and non-list arguments. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
