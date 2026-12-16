# Part 2084 — Share terminal tuple tag selection after calls

Parent `4895f32bcf98b3730b72fb32d869f93a1c134988`. Windows OTP 29.1.1 pinned to `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400 and compiler SHA-256 `EC2E7012F0F04B40E3BDF70F921D26FC15D70742F916D91B266A094FC9A89056`.

The pinned OTP Core-to-SSA decision builder groups disjoint tuple constructors by arity and then selects the literal tag. The direct emitter now applies that partition when two terminal arms examine the same call result and tuple width. It requires an exclusive retry edge and proves the tag scratch dead on both success paths and on the original case failure. The dispatch reuses the compact writer and physical label order. Calls, guard outcome, and the failure term retain their existing order and contents.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release files | 0 | 12 | 0 | 0 | 9.87 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 3.90 s |

Zero complete files gained or lost equality. Eleven files reproduce the parent bytes. EUnit changes from 9,900 to 9,916 bytes, with 9,832 in OTP. The additional physical instructions implement the shared tuple check and selection exactly as in OTP. The complete normalized eunit:test/3 body matches the oracle, including the case failure and source locations. The normalized function total advances from 153 to 154 of 266. Other EUnit differences include three nested receives, monitor markers, and call-frame layout. [Twelve files](candidate/report.json) · [Exact controls](controls/report.json) · [Physical delta](physical-delta.json) · [Instructions](candidate-instructions.log).

The expanded permanent test reproduces the missing dispatch against the parent and passes in the delivery build. Twenty-four selected managed tests pass. Windows ERTS prepares all fifteen release and control images and runs EUnit with the candidate module loaded. The separate source fixture reproduces the entire normalized dispatch/3 body and agrees with OTP on acceptance, error tuple identity, rejected selector and all three observable calls. [Parent failure](parent-focused.log) · [Managed checks](focused.json) · [Fixture](fixture/fixture-final.log) · [Behavior](candidate-native.terms).

Build and changed-file layout checks passed. Thirteen source-admission groups and 5,773 Resource529 dependency rows passed after the hash refresh. Readiness regenerates from the immutable Part 2071 complete managed snapshot and reports 733 registered MFAs with zero delta. The complete project matrix and 1,366-file acceptance remain open. [Source admission](source-admission.json) · [Resource plan](source-admission-resource.json) · [Readiness](readiness-result.json).
