# Part 2455 — Recycle captures after the mapped call in list generators

Base aa5be0d1deb879cbd0c6b4c2e9982a4699917bdb. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 072dd62e38b827f60d6f2b86b45e53f72b64ebb2eb90945f014dca4fa0afef89. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.496 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 16.891 |
| [Focused controls](controls/byte-check.json) | 165 | 0 | 0 | 0 | 325.138 |

166 of 189 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with get_list, put_list, trim and a local call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 406 to 408 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-arg_anns/3-lc$^0/1-0-'/3 '-map/4-lc$^0/1-0-'/4 now match in the normalized comparison.

Evaluate tuple projection before frame entry. Keep the tail live through the mapper, save forwarded arguments in reverse order and reclaim the first capture slot after its last use. Rotate callback operands and require evidence of matching arity on every incoming path for safe apply.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 44/44 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated one extra slot and emitted a generic call even for a callback of known arity. The first isolated build hit CS0119 on the unqualified pattern type. Qualifying the nested Erlang type recovered the build. The first comparison also displaced the direct unary closure mapper in demo and mod_dir. The added static_map regression and a separate multi-capture path preserve the existing direct calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks multiple capture counts, reversed operands, badarg, an improper generator, side effects and dynamic badfun and badarity. Windows ERTS exercises name and description lookup, malformed arguments and tuple XML generation. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
