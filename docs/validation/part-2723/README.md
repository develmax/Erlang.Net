# Part 2723 - Nested report heap pressure

Run from the checkout root with Release test binaries and OTP 29.2.1 on Windows.

    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The exception and initial call remain rooted through dispatch. Temporary logger arguments occupy process cells during filtering. Filters receive portable values so retained reports survive process teardown. Managed frames grow the aggregate heap in size classes within the Fibonacci range, preserving existing slab addresses. The previous argument allocation is a hint to sweep before allocating the next graph. Growth also triggers a safe-point collection after dispatch.

The [matrix](matrix.txt) records OTP first and managed second. Both heap snapshots and inner reductions match across ten comparisons. At minima 233 and 376 the outer heap reaches 610. The passive outer reduction deficit is 5 or 9 at small minima and zero at 610 and 987. The sending observer has a deficit of 3 to 12. Managed collection charges for live words scanned without moving slabs. Copying costs and an equivalent managed observer send remain open.

The separate [stress probe](Stress.cs) catches 256 exits in one actor. It checks stack restoration and a stable managed heap of 376 words after every report. This is a managed regression bound for this workload. With only post-growth collection the heap reached 28,690 words.

All 677 [focused cases](cases.txt) passed in six batches of up to 120 using one --case per line. Parts 2718 through 2722 also passed their existing assertions. The matrix now rejects outer heap mismatches. Full-suite validation remains pending.
