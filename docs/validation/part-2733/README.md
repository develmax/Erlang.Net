# Part 2733 - Generation capacity and live dictionary entries

Run from the checkout root with Release Erlang.Tests binaries, a .NET 10 host and the installed Windows x64 OTP 29.2.1 escript executable. The native regular expression tests require the project's official OTP admission file.

    py -3 docs/validation/part-2733/run.py RELEASE_DIRECTORY DOTNET ESCRIPT
    py -3 docs/validation/part-2733/regression.py RELEASE_DIRECTORY DOTNET

## Observations

The worker holds a list in its process dictionary. An external observer requests a major collection followed by four minor requests. With fullsweep_after set to two, the third minor request forces a major collection. The worker erases the entry and validates its contents. The next minor collection preserves the old cells. A final major collection releases them.

Each [row](matrix.txt) contains list length, requested type, completed minor count and five word counts from garbage_collection_info. The fields are old_heap_block_size, old_heap_size, heap_block_size, recent_size and heap_size in that order. Both programs separately assert that process_info heap_size equals the active block and total_heap_size includes both blocks and message fragments.

For 100 elements the original managed result after promotion was [200,200,3985,0,0]. OTP reported [376,203,4185,0,0]. The dictionary now roots an actual two-field tuple. Its header and fields cost three allocation words. The old-generation reserve extends the physical arena. The managed collector still marks live cells in place. A mixed slab with live cells remains allocated. A single reserve is limited by the existing maximum slab class. This comparison covers neither copying collection nor all allocation and binary pressure cases.

The previous dictionary test required no new payload at all after an insert and erase. It now checks that exactly two fields were allocated, that the value remained shared and that reclamation returns to the original payload count. A second old assertion counted both blocks in heap_size. The external OTP check showed that only total_heap_size includes both.

## Nested report regression

Including promotion space in free words deferred collections until the fourth report exceeded the fixed workload bound. The preflight and growth checks now use young space. The physical occupancy delta still uses both generations. The fixed and varying workloads reached peaks of 376 and 787 active words across 256 reports each.

The extra dictionary roots also exposed a one-reduction error at the 376-word minimum. Growth during logger argument construction can trigger the only collection even when constructing the report itself fits. The existing guest copy model now covers that path. In the pinned nested workload the OTP single-sweep trace reports 196 live words with a passive filter and 199 with a sending filter. Subtracting 46 exit-root words and 125 report words (see Part 2727) leaves a calibrated 25-word residual plus three for a send. This is a measured approximation for nested unlinked reports and known literal sites. Other report shapes and callback allocations remain unverified. The copy estimate only affects reductions.

    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT --heap --envelopes
    py -3 docs/validation/part-2720/verify.py ESCRIPT RELEASE_DIRECTORY DOTNET

## Validation

All 141 selected cases passed in groups of 90, 49 and two native regex cases. An exploratory 45-second baseline regex timeout was insufficient. The final isolated group completed under the 600-second limit. The Part 2733 matrix and 76 earlier rows from Parts 2729 through 2732 matched. Part 2720 matched 62 exits and 58 reports. The envelope sweep matched all ten widths at five minima. All 2,281 source bindings and 191 evidence hashes checked out. This was a focused Release run with rebuilt runtime and stdlib binaries on Windows x64. The complete suite remains pending.
