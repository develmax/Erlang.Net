# Part 2423 — Share tuple projections across singleton list alternatives

Base 7a2cd9c95503c7eeff22bc1467cfa11d5c2199a1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6a74c315a30c687c0ef4a0da5daf87809cf4f20773bb11ee0a073e6d2080804e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 46 | 2 | 0 | 0 | 17.919 |
| [Candidates](package/byte-check.json) | 46 | 2 | 0 | 0 | 18.435 |
| [Focused controls](controls/byte-check.json) | 9 | 0 | 0 | 0 | 216.423 |

55 of 57 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple extraction, integer and nil tests and cons. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1616 to 1618 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). vid/2 vsa/2 now matches in the normalized comparison.

Keep the original tuple live on the shared fallback. Propagate an aliased literal through the reconstruction. Check the tail and mode before relying on the projected integer type. Select the copy hint only for disjoint replacement types.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent did not share the tuple projection and fallback across the conversion arms.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Exercise both dictionary representations through build_CER/2 with the RFC 3588 and RFC 6733 dictionaries. The independent fixture also covers improper tails, long lists, nonintegers and tag rejection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
