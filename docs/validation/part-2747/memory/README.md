# Process information, copying and retained roots

The [runtime evidence](results.json) is bound to 29 mixed Release dependencies and a separately identified worker. Use the `memory` command in the [replay guide](../INTEGRATION.md) with a fresh output directory. [run.py](run.py) compiles the callers and checks the pinned data. [execution.py](execution.py) retains the direct stack and cost observations alongside the controlled key variants.

| Observation | Matching rows or groups | Boundary |
| --- | ---: | --- |
| Memory, dictionary, snapshot | 86, 304, 180 | Normalized by the individual drivers |
| Dictionary entry shapes and process identities | 8/8, 2/2 | Includes collisions, binary entries and remote identity |
| Resource lookup with the original atom keys | 8/9 | The combined `all` case differs |
| Reduction observations, slices, collections and entries | 78/78, 136/136, 111/111, 51/51 | Fresh calls with local and remote state |
| Exceptions and payloads | 518/518, 306/306 | Includes physical root survival under collection |
| Callbacks, receives, child state and stack contracts | 16/16, 94/94, 94/94, 7/7 | Selected frames and mailbox paths only |
| Natural stack and spawn callers | 192/195, 12/13 | Raw differences remain in three `garbage_collection_info` rows and `tags` |
| Matching OTP ordinals and matching CLR ordinals | 9/9, 195/195, 13/13 for each | Separate controlled experiments |

The [original atom caller](magic_buckets.escript) records the actual ordinals in each VM. Its initial eight buckets use different positions for keys `a` through `f`. Integer controls using the observed OTP and CLR ordinals reproduce the respective outcomes. The unmodified atom comparison remains in the report. A different internal traversal can change the first error, the number of temporary terms and the observed heap. The controlled comparisons cannot replace the natural ones.

The native collector owns process storage. The checks cover some reachable sets, growth, movement and retirement. The OTP reference uses a different VM layout. A matching `memory` or `heap_size` value alone does not prove physical equality. The open [process contracts](../../../remaining-work/divergences.json) still cover unmatched layouts, remote lifecycle races and frame shapes outside these fixtures.
