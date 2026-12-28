# ETS and reverse controls on the integrated Release

The default replay completed in a single unpinned run, ets4. All 62 cases
from 16 groups returned 15,366 observations per implementation. The values,
reduction deltas, row order and complete ETF agree between OTP 29.2.1 with
one and two schedulers and .NET with a managed ETS provider and a BEAM caller.
The two reverse groups and the wrapper also select managed lists. Each host
uses a fresh runtime. The seven library digests match the same prebuilt
Release input as seq1.

| Earlier controls | Matching charges | Matching values | Integrated |
|---|---:|---:|---:|
| short, stress, bounds, limits, spec | 692/2,378 | 2,378/2,378 | 2,378/2,378 |
| guest | 195/495 | 489/495 | 495/495 |
| changes | 652/1,976 | 1,976/1,976 | 1,976/1,976 |
| segments | 84/266 | 266/266 | 266/266 |
| capacity | 373/406 | 236/406 | 406/406 |
| slices | 661/690 | 690/690 | 690/690 |
| neighbors | Additional controls | Additional controls | 828/828 |
| chunks | 502/1,645 | 1,645/1,645 | 1,645/1,645 |
| insertbudget | 5,056/5,724 | 5,724/5,724 | 5,724/5,724 |
| rs0 | 76/230 returned | 230/230 returned | 231/231 |
| rsedge, after the first guard | 122/276 | 276/276 | 276/276 |
| wrapper | 111/209 returned | 209/209 returned | 451/451 |

The earlier controls come from multiple stages. The earlier 90-second
wrapper runs timed out for saturation and traps. The minimal single-call
probe also timed out with its original eight-second limit. The guard alone
returned the correct list with five reductions versus eight on OTP.
Both the result and eight reductions now agree. The workloads retain their
guest and external deadlines. ets4-baseline.json links the earlier source,
caller and ETF observations for 15 groups to the current input digests.
The six neighbors cases are recorded separately in ets1234.json.

## Repeats and elapsed intervals

| Run | Processor setting | Cases returned | Exact rows | Guest deadline failures |
|---|---|---:|---:|---|
| ets1 | One logical processor with fixed affinity | 61/62 | 15,228/15,366 | tree_2002 |
| ets2 | One logical processor with different fixed affinity | 3/6 | 414/828 | tree_1999, tree_2000, tree_2002 |
| ets3 | One .NET logical processor, OS scheduling | 6/6 | 828/828 | None |
| ets4 | One .NET logical processor, OS scheduling | 62/62 | 15,366/15,366 | None |

All four attempts are preserved. Each failure was the first 15-second
receive in ets_slices.erl, line 22, before the worker replied. The count is
the table size. A worker performs the same six operations under 23 different
starting reduction budgets over each table.

The Windows file observations in ets-time1234.json span creation of
net.stdout immediately before starting a host to writing its ETF on
success or last stderr output on failure. The elapsed values for the three
ordered_set sizes 1,999, 2,000 and 2,002 were 15,530, 16,072 and 19,316 ms
in ets1, 17,584, 18,002 and 17,870 ms in ets2, 16,476, 14,060 and 14,582 ms
in ets3 and 15,780, 16,403 and 14,555 ms in ets4. These intervals include
process creation, library loading and scheduling delay. They do not measure
the worker's internal clock or CPU time. The two successful unpinned runs
show that the observed timeout is sensitive to execution conditions.
The elapsed intervals leave the exact contribution of affinity and other
activity unresolved. They establish no speed guarantee.

The separate parallel diagnostic has independent native schedules and is
excluded from the default denominator. Arbitrary concurrent ETS access,
native lock granularity and decentralized counters remain outside the
covered observations.
