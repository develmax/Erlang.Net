# Part 2730 - Sleep heap and wake-up minimum

Run the paired probe from the checkout root with Release Erlang.Tests binaries, a .NET 10 host and the Windows OTP 29.2.1 escript executable.

    py -3 docs/validation/part-2730/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The [OTP child](sleep.escript) and [managed child](Sleep.cs) enter hibernate/3 with an empty wake argument list. After consuming go, each child waits for stop. The observer samples both waits. [Results](matrix.txt) include sleeping heap, total heap, stack and the awake heap, in words. The Part 2729 build returned zero for all these heap measurements. The new managed probe also checks 32 transfers in one actor for stable sleeping capacity and preservation of a tuple in its dictionary.

## Storage

At the actor safe point a major collection precedes removal of completely unused slabs. The sleeping process reserves one continuation word and four spare words. For atom and nil arguments the wake list is rooted in the process heap and read back when execution resumes. This includes the three-element wrapper list constructed by proc_lib for the empty argument case. The allocator restores the gap to its bounded initial minimum on wake. Cancellation releases the continuation without growing the heap.

The collector preserves the addresses of live sequences. Partial slabs can therefore retain excess capacity. Detached graphs and opaque callbacks retain their existing ownership. Exact heap sizes for compound or literal arguments, large minima above the first-slab limit, and hibernate/0 are outside this comparison.

## Source bindings

The [binding history](bindings.txt) lists each refreshed file, a Git revision matching its previous digest and subsequent committed edits before this part. Eleven previous bindings had gone stale. This part also changes ProcessRuntime and ProcessTermHeap. The latter was already among the eleven. ComprehensionQualifier matched when compared case-insensitively as the validator does. The ledger entries and their classifications are unchanged.

## Regression

The [706 cases](cases.txt) ran in eight sequential batches of up to 100 with one --case per name. The passing names matched the complete selection without duplicates. Parts 2720, 2723 and 2729 passed on the same Release assemblies. All 2,281 source bindings matched the checkout. A full post-change suite remains pending.
