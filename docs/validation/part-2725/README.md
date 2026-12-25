# Part 2725 - Nested crash report lifetime

Reproduce from the repository root with a Release test directory, a matching .NET host and the Windows OTP 29.2.1 escript executable.

    py -3 docs/validation/part-2722/run.py RELEASE_DIRECTORY DOTNET ESCRIPT --heap
    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The exception and initial call stay rooted across asynchronous report construction. Once the message owns them, release the original roots. Retire location and metadata when macro_log returns. Retain the payload across the pressure sweep and scheduler yield. Filters still receive portable terms. The comparison now reads error_info and checks the wake_up source frame after the child and observer complete.

The optional heap diagnostics read internal allocation counters at both filter entries. They add no Erlang calls. In the [matrix](matrix.txt), each slash-separated group gives capacity, survivor words and old words at filter entry. OTP and managed tuples show the earlier process_info snapshots. In particular the second filter can already see a preflight collection that occurred after the outer snapshot.

| Minimum | OTP growth charge, passive / sending | Managed | Outer difference, managed minus OTP |
| --- | --- | --- | --- |
| 233, cold and warm | 15 / 16 | 19 | +4 / +3 |
| 376 | 19 / 19 | 19 | 0 / 0 |
| 610 and 987 | 0 / 0 | 0 | 0 / 0 |

At 376 words the managed sweep retains 194 words. OTP retains 196 or 199. Both charge 19 reductions. The comparison now requires exact outer snapshots at 376 as well as 610 and 987. At 233 the managed heap already reaches 610 before the first callback. OTP performs two collections with 117 then 46 or 52 live words. Charging by initial minimum would mask this timing difference. Extra OTP call tracing changed the active 233-word heap result in a separate experiment, so the active comparison keeps its original GC-only trace.

All 677 [focused cases](../part-2723/cases.txt), the paired send probes, stress test and Parts 2718 through 2722 passed their assertions. Full-suite validation remains pending.
