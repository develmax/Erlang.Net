# Part 2726 - Two collection points for nested reports

Run from the checkout root using a matching .NET host and Windows OTP 29.2.1.

    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT --heap

Before importing the payload, test whether the previous argument graph or the current message exceeds available space. Shared traversal stops at the first excess. Under pressure, include the old generation if it contains allocations. A trial with only minor requests let alternating report sizes reach 6,772 words. With old generation collection the same actor peaks at 2,586, matching the previous release checkpoint. The constant-size workload remains at 376. Both runs check 256 exceptions and restore the stack after every call.

The initial call has a shorter lifetime than the exit reason and trace. When the payload itself grows the heap, keep the original exit roots through the second sweep and retire the temporary payload after logger return. When growth happens later, the payload retains the trace. For an immediate reason and empty trace, the first managed stack frame needs real slab capacity before process_info. The 233 and 610 minimum comparisons both caught a zero-capacity regression during development and passed after the fix.

## Measured limits

In the [matrix](matrix.txt), the two filter samples show capacity, survivor and old words. At minimum 233 the first sample has 98 survivor words and the second has 88 old words. This gives 9 + 8 managed reductions. OTP retains 117 then 46 words without a send, or 117 then 52 with a send. The managed initial allocation already reaches 610 by filter entry. OTP grows through 376. The timing and live sets still differ.

| Initial words | Managed excess without send | Managed excess with send |
| --- | --- | --- |
| 233 cold and warm | 2 | 1 |
| 376, 610, 987 | 0 | 0 |

The comparison rejects larger differences, undercounts, heap mismatches and inner counter mismatches. The four residual outer differences remain open. The [additional cases](extra.txt) exercise shared size traversal and the compiled OTP comparison. Parts 2718 through 2723 passed their assertions. Full-suite validation remains pending.
