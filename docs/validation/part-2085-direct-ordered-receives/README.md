# Part 2085 — Linearize consecutive selective receive continuations

Parent `0f785a3e6d4b997ba992b1ebf29958020eeabbd7`. Windows OTP 29.1.1 oracle `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `27CC8A432AD5FEFB3A020A3980260AD05E573F2FBBC118BC15EE15E79FCCAA0F`.

The direct emitter keeps the success continuation of each owned single-arm receive on the hot path. It emits one distinct retry and wait pair for each receive, in reverse nesting order, using the pinned SSA block order. The change applies through the ordinary function entry, including straight effects and nested terminal receives. Finite timeouts, multi-arm alternatives and escaping discarded bindings retain their existing emission paths.

The final bound tuple field can reuse the consumed message register. The final result field uses the ordinary terminal receive handling. The last call before a receive clears only argument slots with no surviving source binding, after moving its arguments into their X registers. A sibling binding sharing the same slot keeps it live. [Exact normalized body](eunit-test-run.gen) · [OTP comparison](eunit-test-run.ref).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows releases | 0 | 12 | 0 | 0 | 14.88 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.32 s |

Zero whole-image matches gained or lost. Eleven images reproduce the parent bytes. EUnit changes from 9,916 to 9,908 bytes, with 9,832 bytes in the reference. The full normalized eunit:test_run/2 body now matches, including slot clearing, every receive jump and line. The first focused build already reproduced the control flow and output registers and lacked one slot clear. The final normalized total is 155 of 266. [Whole files](candidate/report.json) · [Control files](controls/report.json) · [Digests](physical-delta.json) · [Final function census](final-instructions.log) · [Remaining ranked differences](rank.terms).

The expanded permanent test fails against the parent on the control-flow order and passes with the final compiler. The 29 selected managed tests pass. Windows ERTS prepares all fifteen release and control images. It loads and executes EUnit, then agrees on the ordered notifications, early result and unmatched float-key message in the standalone receive fixture. [Parent failure](parent-focused.log) · [Managed tests](focused.json) · [Windows ERTS](native-candidate.terms) · [Standalone fixture](fixture/beam_shared_receive_tail.erl).

The final build has no warnings or errors. The changed-file style check reports the same inherited formatting finding in GeneralEmitter.cs as the parent. Thirteen source-admission groups and 5,773 Resource529 dependency rows pass with refreshed input pins. Readiness retains the Part 2071 full managed snapshot and 733 registered MFAs, with zero delta. The complete project matrix and 1,366-file byte gate remain open. [Build](build-final.log) · [Style comparison](style-delivery.log) · [Source admission](source-admission.json) · [Resource plan](source-admission-resource.json) · [Readiness](readiness-result.json).
