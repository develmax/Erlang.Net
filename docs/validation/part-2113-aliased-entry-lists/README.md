# Part 2113 — Project list cells when one field reuses the input

Parent `f8809af7bf8d8c793210619909502f1ca9b125d1`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct compiler SHA-256 `62F020A3963BEBDB2E4B849313734D7BBE5D222B044294B9E96EC82E48CF5C08`. SDK 10.0.400.

The existing entry list pass required two scratch registers outside the incoming arguments. A checked list can instead reuse its register for one component. At allocation the original list still roots both values. With one outgoing register, its old value must have a frame home and its new value must be assigned once before the call. The second temporary must die outside the call prefix. Duplicate saves and intervening reads prevent this rewrite.

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 4.9652423 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 0.9196982 s |

Zero gained or lost. Only EUnit matches in the sample. Only net_adm changed, from 9,904 to 9,892 bytes versus 9,840 reference bytes. [Image hashes](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json).

In both ping_first/2 and collect_nodes/2 the entry allocation now precedes get_list and counts two live X registers instead of three. The frame remains three slots wide. Slot numbering and branch code still differ. [Parent](instructions/entry-lists.parent) · [Candidate](instructions/entry-lists.actual) · [OTP](instructions/entry-lists.ref). The [allocate versus get_list group](final-rank.terms) fell from four functions to two. Only the unchanged reference disassembly was reused.

The [Windows ERTS probe](native/net_adm.eval) loaded each image in a separate single-scheduler VM. It exercised ping_list with the local node and an invalid node, world_list with an empty list and malformed inputs. [Candidate](native/candidate.log) and [reference](native/reference.log) agree. This covers no live distributed network.

The [new fixture fails on the parent](parent-focused.log). [All 18 selected cases](focused.log) passed on the new compiler. [Build](build.log) · [Harness](test-build.log) · [SDK layout](style-check.log) · [13 source checks](source-admission.json) · [5,779 Resource529 rows](source-resource.json). [Readiness](readiness-result.json) uses the historical Part 2071 snapshot. The full project gate and 1,366-image acceptance remain open.
