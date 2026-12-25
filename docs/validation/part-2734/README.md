# Part 2734 - Copying live process terms

## Scope

At the existing actor safe point, the collector marks the root graph, then stages fresh native slabs and packed destination offsets for live movable allocations. The allocation table has one entry per identity. A shared object therefore moves once. Distinct equal objects keep their own identities. The process heap gate excludes ordinary readers during publication.

ProcessTermSequence is the stable handle used by term objects, graph edges and roots. Changing its slab and offset redirects all aliases together. NativeTermCellBuffer transfers header words, numeric bits, cell tags and the ownership of each payload GCHandle. Clearing the source entries prevents releasing a moved handle twice. All destination reservations precede publication. Abandoning an uncommitted plan disposes only empty destination buffers.

The first minor collection with a new old-space budget routes eligible high-water survivors directly to that space. Later minor collections retain old slabs. Full collection can pack old survivors into the largest available young destination. The existing budget transition retires an empty old reserve. A live mixed slab that does not fit remains allocated.

## Boundaries

Relocation is conservative at slab granularity. A published native address pins its allocation for its lifetime. A borrowed root pins its slab until its frame is disposed. Slabs with untracked reservations, including a sleeping continuation, remain stationary. Literal heaps do not enter this collector. Closing heaps retain their existing teardown. There is no global compaction across all slabs or guarantee that all promoted cells are contiguous. The managed objects and external native resources are not themselves relocated by this algorithm.

Staging uses additional memory until commit. The guest max_heap_size policy models the copying budget separately. Physical peak usage and throughput on large live heaps remain to be measured. The 24 known API differences stay open.

## Reproduction

Run from the checkout root on Windows x64 using Release test output and the .NET 10 host. The comparison scripts use the installed OTP 29.2.1 escript with erlc beside it.

    py -3 docs/validation/part-2734/run.py RELEASE_DIRECTORY DOTNET ESCRIPT
    py -3 docs/validation/part-2734/run.py RELEASE_DIRECTORY DOTNET --scale
    py -3 docs/validation/part-2734/regression.py RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2733/regression.py RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2731/regression.py RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2720/verify.py ESCRIPT RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT --heap --envelopes

Run run.py in Parts 2729 through 2733 and compound.py in Part 2732 with RELEASE_DIRECTORY DOTNET ESCRIPT for the 104 OTP comparisons.

[Physical checks](Copy.cs) read the numeric address of a header under the heap gate without retaining a live native capability. They compare addresses without dereferencing retired memory. A deliberately abandoned plan leaves the source readable. Across 32 alternating collections the probe checks released source buffers, packing over a dead allocation, shared and distinct equal children, a large integer, a float and a list. It then checks physical promotion, old-space stability, full collection, temporary borrow lifetime, permanent address publication and rejection of a dead view.

The first implementation failed allocator519/collection-and-rollback-reuse because it moved a borrowed tuple. Tracking the borrowed root on its frame fixed the failure without changing the allocator test. The original 53 cases passed before expanding the selection with 143 additional storage cases.

## Sharing and cost

The [OTP probe](sharing.escript) decodes two equal children independently and uses one twice. Both engines measured 28 shared and 40 flat words after each of three collections. The managed probe also moved a 1,024-field tuple on a different slab while all of its children referred to a pinned tuple.

[Raw local timings](scale.txt) are from three separate invocations per build, interleaved on Windows x64 with other tests running. Each sample warms up four times and takes the median of 21 full collections on a completely live list. The table uses the median across the three samples. Managed bytes are per collection on the calling thread and exclude the native buffers. Capacity in words stayed constant and the list contents matched after all sweeps.

| List length | Prior median (us) | Copying median (us) | Prior managed bytes | Copying managed bytes |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 68.4 | 100.7 | 30,384 | 38,200 |
| 1,000 | 521.0 | 922.6 | 284,576 | 344,224 |
| 10,000 | 5,286.4 | 12,804.9 | 2,736,837 | 3,618,180 |

The all-live workload adds copying without reclaiming garbage. At 10,000 cells prior run medians ranged from 5.19 to 11.88 ms and copying medians from 11.60 to 13.65 ms. These measurements identify an overhead to address, with insufficient isolation to predict throughput for other workloads. Next evaluate reuse of staging buffers and an adaptive evacuation threshold under fragmentation.

## Validation

[Results](results.json) cover 1,108 distinct passing names across the three selections after removing overlaps. Both 256-report stress workloads passed, as did 62 local exits, 58 reports, all ten envelope widths, the 104 earlier differential rows and the three new sharing snapshots. Source and evidence checks covered 2,282 source bindings and 191 evidence hashes. The complete suite and other operating systems remain pending.
