# Part 2709 — Major collection limits and magic references

Windows x64, SDK 10.0.405, .NET runtime 10.0.11 and OTP 29.2.1. Run the pinned escript on [magic.escript](magic.escript) with its two scheduler setting. [Reference results](otp.txt) include the type, shared flag, maximum words and outcome. Surviving processes report provider bytes when available, total binary words before and after a full collection and the binary list.

| Native backing | Words per retained header |
| --- | ---: |
| Atomics or default counters with 131,072 cells | 131,077 |
| Write-concurrent counters with two lanes | 393,220 |
| Single three-byte search pattern | 267 |
| Two three-byte search patterns | 1,811 |
| Compiled regex magic header | 4 |

The requested 4,096-word minimum rounds to 4,185. A full sweep has a source and a destination. The empty reference dies at 8,369 and survives at 8,370 and 8,371. With a shared limit of 10,000 the two-pattern case exceeds the budget at 10,181 words. The C# tests exercise the native backing objects and real registered root frames. Atomics and atomics-backed counters share a provider. These checks are narrower than end-to-end testing of all Erlang wrappers.

The [initial regression](initial-regression.json) also exposed a race between explicit collection and deferred retirement of an already consumed message. Final release now removes the recipient frame from the next root scan only after the queue owner and all selector leases are gone. Disposal remains asynchronous. The focused process-info test stores a received 1 MiB value in the dictionary and collects immediately with a 200,000-word shared limit. A separate [stress check](stress.json) repeats this single-reference case. One exploratory run before the fix killed 19 of 64 processes, while a later baseline run passed. The updated runtime passed five runs of 64. Scheduling varies, so the baseline is not expected to fail on every run.

The [initial run](initial-native.json) caught an extra three words in the Aho–Corasick charge. The lengths probes vary the second pattern from one to twelve bytes. OTP charges five fixed words plus 258 per potential trie node, including the root. The local arena also stores the SIMD count and 16 cached bytes. Those 24 bytes stay in physical storage accounting and are excluded from OTP heap policy. The managed fixtures assert 1,037 and 1,811 words for three and six combined bytes.

Only publication charges allocation pressure. Repeated aliases to one registered header contribute once. Two separate headers contribute twice. Magic references stay out of process_info(binary). The prepared loader charges its local native prefix and pointer. Its exact size was not compared with OTP.

The nonmoving collector estimates the major copying budget from local committed capacity, occupied words, reserved stack slots, queued fragments and the pinned size classes. Physical process_info counters remain separate. This does not reproduce exact ERTS heap geometry, reserved words, growth heuristics, minor collection peaks or pre-sweep dead binary timing.

[Native tests](native-stable.json) and [regression](regression-stable.json) cover 441 distinct cases of 10,746. Replay the ExactCases lists using repeated --case options with the isolated host described in [Part 2708](../part-2708/README.md). [Paired results](stable-report.json) reuse [Part 2706 inputs](../part-2706/README.md) for 3,532 calls per route. [Source bindings](stable-pins.json) passed. Readiness still uses the historical Part 2649 full input.
