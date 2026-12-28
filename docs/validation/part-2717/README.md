# Part 2717 — proc_lib exits and crash report fields

OTP 29.2.1, Windows x64, SDK 10.0.405, .NET 10.0.11. The [capture](../../../tests/Erlang.Tests/Resources/ProcLibLifecycle/crash.escript) covers init_p/3 and /5, wake_up/3 and hibernate/3. It includes normal returns, badarity, undef, exceptions, throws, exits, native argument errors, explicit user frames and explicit empty traces.

The managed host matched [13 of 28 exits before](before.txt) and [28 of 28 after](after.txt). The regression checks both the exact monitor message with local PID and reference and the child's completion reason. The pinned source locations are shared with the Part 2716 option checks. Incorrect callback arity retains the failing invocation and its saved continuation under the runtime depth bound.

## Report differences

[All fields](fields.json) of the crashing process were compared using primary logger filters on each runtime. Both produced 24 reports and four normal completions without reports. Field order, error_info, queue contents, ancestors, links and dictionary matched. Each PID was checked against its own child. Neighbour reports, formatter text and distributed logging were outside this comparison.

| Field | Different reports | OTP | Managed |
| --- | ---: | --- | --- |
| stack_size | 24 | 27 or 29 | 0 |
| heap_size | 14 | 233 | 0 for direct wake and hibernate, 233 for init_p |
| reductions | 24 | Runtime-dependent | Runtime-dependent |

The counters remain in the comparison. Managed host calls do not reserve the same stack frames as ERTS and local arenas can remain unallocated. No counter values were substituted. These four signatures retain Known differences.

## Replay

From the repository root run the capture with escript and a fresh output filename. Run [reports.escript](reports.escript) with that ETF path and a second output filename. The archived [OTP reports](otp-reports.etf) contain VM-local identifiers. Run `python docs/validation/part-2717/replay.py RELEASE_DIRECTORY` with the Release Erlang.Tests output directory and optionally the path to the runtime dotnet executable. The [probe](ReportProbe.cs) writes artifacts/proc-lib-report-replay/fields.json. The script builds from the workspace parent to use the installed SDK.

[Build hashes](hashes.json) and [source bindings](pins.json) accompany 480 passing focused tests. Replay the four group files by passing each ExactCases entry as a separate --case argument. The host case is host_proc_lib_monitored_startup_retains_reference_and_requeues_real_down_at_tail. Full readiness still uses Part 2649.

The [paired regression](paired.json) matched all 9,274 calls against the Part 2715 capture. Its selectable library set excludes proc_lib. The report probe reproduced the same fields.json bytes on the final Release test output.
