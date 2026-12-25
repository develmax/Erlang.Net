# Part 2716 — Managed proc_lib option failure stacks

Windows x64, OTP 29.2.1, SDK 10.0.405 and .NET 10.0.11. The [fixture](../../../tests/Erlang.Tests/Resources/ProcLibOptions/options.escript) registers the caller to make the parent term deterministic. It retains every frame before the capture module. No runtime frames are discarded by the C# comparison. A second OTP capture reproduced the same ETF bytes. See [hashes](hashes.json).

All 40 stacks differed on [33561ef56](before.txt). Restoring call sites and tail calls left [seven errors](intermediate.txt) when max_heap_size was less than the effective minimum. The spawn lock now protects this validation before monitor reservation. The original BIF arguments are available to report badopt.

The final regression compares error class, reason and the complete frame list including arguments, source lines and error_info. The 16 spawn_opt cases cover four arities with external fun and MFA targets, local and explicit local node. The other 24 cover start/5, start_link/5 and start_monitor/5 with invalid options, improper option types and forbidden monitors. Native metadata comes from the pinned erlang.beam. The managed call sites correspond to the pinned proc_lib.erl and require review on OTP updates.

## Reproduction

Run the fixture with escript and a fresh output filename. Compare its bytes to options.etf beside the fixture. From the repository root run Release Erlang.Tests.dll with `--case host_proc_lib_monitored_startup_retains_reference_and_requeues_real_down_at_tail`. Replay ExactCases from group0 through group3 as repeated --case arguments. All 480 distinct tests passed, including the host test with all 40 rows.

[Paired audit](paired.json) reused [Part 2715](../part-2715/README.md) inputs. The 9,274 calls matched. This audit excludes proc_lib, which is covered separately above. [Source bindings](final-pins.json) passed. Readiness still uses the Part 2649 full report. No ledger promotions. Unregistered parents, actual remote nodes, additional exception paths, physical heap accounting and crash reporting require separate evidence.
