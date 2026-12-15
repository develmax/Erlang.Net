# Part 2380 — Keep bound append tails and project fold records before protected calls

Base a8756ad5929b98d3eebec161fad2781612731e46. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6caad8f33ee150e9fcfb38d52063398b71e2ef769095799c9abe2702b6c42809. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 21.607 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 22.862 |
| [Focused controls](controls/byte-check.json) | 46 | 0 | 0 | 0 | 179.236 |

87 of 94 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects modules containing both try_case and a lifted list comprehension. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1548 to 1553 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:load_from_files/1, its callback and its lifted comprehension now agree. The callbacks in decode_result/1 and load_win32/0 also agree.

ProtectedProjections passes an already bound append tail into a lifted generator inside the protected body. Tuple and literal filters precede allocation. The cursor and tail die at the recursive call, leaving the two projected fields across it. For a protected record fold the emitter checks tuple fields before allocating, ends protection before total constructors and lowers literal-target apply/3 on the rejected row to a direct call.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 33/33 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent did not lift the protected generator and used a larger callback frame. A compiler build exposed a [method name collision](initial/failed-compile.log). Renaming the projected field reader fixed it. The [first trial](initial/initial-order/package/differences.tsv) placed the source line at bad_generator instead of the recursive call. The [directory probe](initial/initial-order/public/results.json) incorrectly expected enoent. Both images returned no_cacerts_found. The [second regression](initial/parent-record-focused.json) showed an extra saved slot and delayed try_end.

[Paired ERTS](native/package-native.json) and [record fold](native/record-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises empty lists, failed matches, an invalid list, skipped tags, failing conversions and nonempty tails. The second fixture checks conversion failure, function_clause, an observable fallback and an element error outside the catch. Public load/1 covers empty input, a missing file, a non-certificate file and a directory without usable certificates. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
