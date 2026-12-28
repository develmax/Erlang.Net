# Sequential-trace reset

Run from the repository root after applying the managed-only, trace-word and reset-seq patches. Keep the sibling `managed/NoOriginal.targets`.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe <otp-git-directory>
```

The runner verifies the installed OTP version and original source and image hashes. It prints the new output directory containing logs and ETF results. Each .NET build is isolated. Replay processes have an empty PATH, no OTP environment, and .NET tiered compilation disabled to reduce changes in execution speed during the timed upstream case.

* OTP and strict .NET run eleven complete state checks of `system_flag(reset_seq_trace, Value)`, including non-boolean inputs, serial counters, active flags, tracer preservation and recreated tokens. Two queue checks exercise both message placements, priority-alias delivery before ordinary messages, garbage collection, a reset and a fresh post-reset trace. Verification compares exact ETF terms. The probe verifies self and tracer identities in their own VM before comparing terms without local PIDs.
* Strict .NET selects Managed erlang, has no BEAM engine, images or embedded pinned helpers, and checks the sticky runtime guard. It does not load the test module.
* Mixed .NET also runs the original `seq_trace` module with the compiled protocol and four original `seq_trace_SUITE` cases. The mixed selection uses BEAM io and net_kernel with a diagnostic group leader plus the Managed lists, rpc and erpc libraries. The same original cases run on OTP. These are isolated case calls with default configuration, outside a complete Common Test run.
* `seq_trace_SUITE:recv/1` waits only one millisecond before reset. A development run observed a timeout and subsequent inspection showed one of two expected trace events. The suite body is unchanged. Both runtimes additionally run 12 deterministic cases, combining four timestamp modes with reset before, between, or after the two deliveries. They require zero, one or two actual trace events respectively. A timing-sensitive suite result should always be reported separately from those checks.

The implementation follows OTP-29.2.1 `erts/emulator/beam/bif.c` and `erl_proc_sig_queue.c`. The permanent tests separately exercise concurrent selection, physical roots across collection, stale pending claims and raw distribution-token reception. Raw ingress checks do not establish full multi-node interoperability. VM-probe tags are outside this build.
