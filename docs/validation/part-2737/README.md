# Part 2737 - Cross-slab compaction

The major collector now plans destinations before transferring handles. It removes empty eligible slabs and sorts the others by live allocation words. It tries to fit whole smaller survivor sets into larger sets with spare capacity. Every retained group fits a single original destination size, including headers. No allocation spans buffers. The allocation table still moves each identity once. After all moves have been published, the commit disposes retired sources, compacts the slab list in one pass, invalidates allocation hints and subtracts released capacity.

The floor reserves the initial heap minimum and accounts for live storage, managed stack and non-term reservations. Published addresses, active borrows and sleeping continuations still constrain movement. The old reserve has its own merge path. Minor GC is unchanged. The conservative capacity check still requires a full second arena before major evacuation. This greedy plan can miss packings that require splitting a source across several destinations.

## Measurements

[Raw results](measurements.txt) use the same 6,000 tuples and alternating cleared roots as [Part 2736](../part-2736/README.md). Use the new probe for this runtime because the historical probe explicitly requires one destination per movable source.

| Pinned slabs | Initial slabs | Final slabs | Previous staged bytes | New staged bytes | Final native cell bytes |
|---:|---:|---:|---:|---:|---:|
| 0 | 858 | 429 | 1,599,312 | 799,656 | 799,656 |
| 214 | 858 | 536 | 1,200,416 | 600,208 | 999,104 |
| 858 | 858 | 858 | 0 | 0 | 1,599,312 |

These are native cell capacities on Windows x64. Process working sets include CLR, probe and startup costs. The 50% reduction in the unpinned case applies to cell capacity only.

## Reproduction

From the checkout root use a Release Erlang.Tests directory, a .NET 10 host and OTP 29.2.1 escript with erlc alongside it.

```powershell
py -3 docs/validation/part-2737/run.py $release $dotnet
py -3 docs/validation/part-2734/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/run.py $release $dotnet $escript
py -3 docs/validation/part-2735/roots.py $release $dotnet $escript
foreach ($part in 2734,2731,2733) {
    py -3 "docs/validation/part-$part/regression.py" $release $dotnet
}
```

The probe checks in-place fallback one word below the staging threshold, discarded plans, pinned addresses, every survivor field, alias preservation, further allocation, promotion, empty-heap reuse at 233 words and 512 mixed-width tuples. Existing differential probes cover sharing, 20 limit cases and four BEAM root cases. The complete suite and other operating systems were not rerun for this change.

Release build succeeded with SDK 10.0.405. The three regression selections passed 196, 869 and 141 cases respectively, covering 1,108 distinct names. All sharing, limit and BEAM probes passed. Verified 2,283 source bindings and 191 evidence hashes.
