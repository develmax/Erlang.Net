# Part 2424 — Schedule dynamic arguments and reuse projected column slots

Base d5dfae3451f9cc0dcb1fd8e8a374d65d6448c965. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a0e345bcf71ab8732fbf543b464448da7db0e45c4374ff523c8e9e100294d0d6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 46 | 2 | 0 | 0 | 18.435 |
| [Candidates](package/byte-check.json) | 46 | 2 | 0 | 0 | 17.618 |
| [Focused controls](controls/byte-check.json) | 34 | 0 | 0 | 0 | 24.577 |

80 of 82 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects three dynamic calls with swap or trim, or a dynamic call with a list extraction, swap and badmatch. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1618 to 1623 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-bCER/2-lc$^0/1-0-'/2 bCER/2 capx_to_caps/2 cea_from_cer/2 map/3 now matches in the normalized comparison.

Schedule dynamic module and method operands after argument dependency analysis. Use the projected slot for the prior call result, retain X0 on list failure edges and compact the live stack before calls. Prove nonempty tuple conversion and proper pair elements only from a checked tag and closed zip input respectively.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent overallocated projected fields and missed a trim. The first implementation matched four additional functions but did not expand record construction into tuple columns.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Compare both RFC dictionary variants via build_CER/2. Exercise independent tuples, arbitrary list tails, wrong lengths, missing tags and unused receivers on both VMs. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
