# Part 2472 — Read disjoint binary prefixes once and delay suffix materialization

Base 8a13c845a838d3927dd661b872f8f68cd6885680. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 239aca4757e93556717245249e6d353bf374d8c328871326c560b7e55982c778. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 16.726 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.007 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 6.634 |

8 of 30 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects binary match context with a value selection and segment extraction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 433 to 434 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). do_decode_msg/1 now matches in the normalized comparison.

Prove a binary input from all local callers before sharing an unsigned prefix. Sort distinct in-range keys, preserve exact payload lengths, narrow duplicate tails and schedule record fields across calls. Keep throw stack visibility and each failure location.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 15/15 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent placed a four-slot frame before testing the binary prefix and rebuilt the input on later alternatives. The [first comparison](initial/initial-package/delta.json) recognized explicit tuples in the fixture but left the release output unchanged. Apply the same product analysis to expanded record fields using ReadFoldTuple.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct prefix and payload widths, empty and extra bytes, short lists, effects in source order and an open input. Windows ERTS checks all six message variants and malformed inputs. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
