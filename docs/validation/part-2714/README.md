# Part 2714 — Repeated max_heap_size warnings

On Windows x64, OTP 29.2.1 emitted 94 [notices](otp.txt) over 32 scenarios. Run `escript warnings.escript` with that installation. Each monitored child retains a 100-element list, uses the 4,185-word heap class, disables killing and requests four major or minor collections. Compare four fullsweep_after settings with four limits. The receiver allows 100 ms after DOWN for deferred logger deliveries.

HeapNoticeChecks checks each scenario separately, including the child PID, configured limit, over-limit peak, kill and log flags and eleven-field layout. A minor attempt can trigger a notice before falling back to a major sweep. Repeated reduction checks still debounce notices. Exact minor peaks, the pre-sweep snapshot, automatic collection timing, shared binary races and physical arena layout remain open.

The test harness now resolves the referenced halt executable assembly directly. The [three halt tests](halt.json) passed with the hardcoded Debug DLL absent. The port probe is separate. The [13 port failures](../part-2713/ports.json) still need an unrestricted worker.

## Replay

Build Release Erlang.Tests and Erlang.OtpUpdateAudit using SDK 10.0.405 and run on .NET 10.0.11. Pass each ExactCases entry as a separate --case argument. The [native](native-stable.json), [regression](regression-stable.json) and halt runs passed 466 distinct cases of 10,746. [Build hashes](hashes.json) and [raw bindings](pins.json) accompany these runs. Readiness uses the Part 2649 full report.

Run the audit DLL with `--contracts . docs/validation/part-2713 OUTPUT.json`. The [paired results](report.json) match on 4,373 observations per route. [Coverage](../part-2713/coverage.csv) remains 698 sampled signatures out of 1,683. No classification changes.

## Observed outcomes

Run `python docs/validation/part-2714/outcomes.py` to regenerate [the outcome matrix](outcomes.csv). Each backend matched 3,418 returns and 955 raised errors. Of 1,683 signatures, 125 had both outcomes, 558 only returned, 15 only raised errors and 985 had no probes. A normal return can itself contain an error tuple. Some APIs deliberately return a value for every input. The split describes observations, not an acceptance rule.
