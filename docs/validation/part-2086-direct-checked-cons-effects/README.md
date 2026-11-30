# Part 2086 — Place checked cons effect frames and fresh monitor markers

Parent `1206a60ebe72e46cec866a0975d863ead00d6837`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `9E1A63E1DDE7887785629157F00DA6A32AC69FACA9B6E63032F36711BC15E177`.

The direct emitter plans the frame after the nonempty list check and before extraction for effect loops with an owned tail call. The send loop roots the message and tail across send. The monitor loop keeps the checked head and tail, reserves the receive marker before monitor, binds the returned reference, and clears the marker only after matching the notification, process category, reference and original target. The nil arm retains its runtime check unless the existing caller proof establishes a proper list. The proof now follows straight dominance and the supported nested case and receive continuations.

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 0 | 12 | 0 | 0 | 13.39 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.38 s |

No whole-file matches gained or lost. Eleven images reproduce parent bytes. EUnit remains 9,908 bytes with changed content. The reference is 9,832 bytes. Both eunit:cast/2 and eunit:wait_until_listeners_have_terminated/1 match the complete reference bodies after local label renumbering. The total is 157 matching normalized bodies of 266, including 29 of 35 in EUnit. [Whole-file results](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Matching functions](eunit-cons-effects.gen) · [Remaining rank](rank.terms).

The expanded permanent case reproduces the missing checked frame and marker against the parent. Final focused managed checks pass 29 of 29. Windows ERTS prepares all fifteen measured images and runs the new EUnit candidate. The original and direct fixtures both preserve an unrelated DOWN, send two messages in order, and report function_clause for malformed inputs. The send preceding malformed tail rejection remains visible. Both complete normalized fixture functions also agree with OTP. [Parent failure](parent-focused.log) · [Managed checks](focused.json) · [Windows ERTS](native-candidate.terms) · [Fixtures](fixture/fixture-instructions.log).

The first build exposed a type-name ambiguity for the wildcard pattern and source-line access through the abstract expression. The final build completes with zero warnings and errors, and the changed-file style check is clean. Thirteen source-admission checks and 5,773 Resource529 dependency rows pass. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. The full project matrix and the complete 1,366-file comparison remain open. [Initial build](build.log) · [Final build](build-final.log) · [Source checks](source-admission.json) · [Resource plan](source-admission-resource.json) · [Readiness](readiness-result.json).
