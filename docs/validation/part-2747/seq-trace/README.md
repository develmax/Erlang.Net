# Managed seq_trace differential

Run from the repository root, keeping the sibling `managed/NoOriginal.targets` and `reset-seq/reset_protocol.erl`.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe <otp-git-directory>
```

The runner requires the pinned OTP 29.2.1 installation and a Git repository containing the same tag. It checks the original suite source and shipped image hashes and writes a fresh local directory with logs, ETF references and isolated builds.

* The oracle reads the original BEAM import and export chunks, checking 15 imports from erlang and nine public exports excluding the two generated metadata functions. The 218 sequential calls cover all nine exports and all six flag bits, wide and negative masks, serial bounds, arbitrary labels, ignored senders, print filters, tracer changes, invalid inputs and partial token mutations. Each call checks its outcome, full post-call token and current tracer. Errors include complete guest frames through the module boundary. Only the verified local self PID is rebound when moving these cases between VMs.
* Strict .NET selects Managed erlang and seq_trace. Its build excludes the engine and pinned helpers. Execution has no BEAM files, OTP variables or PATH entries. The runner checks explicit module provenance, all exports and the runtime violation record. It also repeats eleven reset-state and two priority-alias queue checks through the underlying VM primitives.
* The two mixed runs differ in their selected seq_trace backend. They add the unchanged BEAM suite, a reset protocol and original Common Test and I/O dependencies. A host group leader registered as user accepts and verifies suite diagnostics. The actual ct, ct_logs and ct_util modules perform the Common Test logging calls. As on OTP, no Common Test server is started.
* OTP and mixed runs execute the unchanged seq_trace_SUITE functions token_set_get, print, send, recv, trace_exit, old_heap_token and mature_heap_token with an empty configuration. These are seven individual cases. The suite's recv relies on a one-millisecond delay. It is recorded separately from the 12 controlled receive orderings that force reset before, between and after the two deliveries. See the reset-seq receipt for the observed timing failure during development.

Direct permanent tests also verify local event payloads, valid and invalid frames and self/foreign process_info token copies across mutation, reset and collection. A foreign actor must be able to service its ordered controls, so the observation test keeps it in receive. The implementation delegates tracer validation to the VM. Local pid and false are exercised. Native module or port tracers, distributed peers, the remaining Common Test suite and full OTP equivalence are outside this evidence.

## Linked exit and the previous tracer

Run [linked-exchange.escript](linked-exchange.escript) in a fresh OTP 29.2.1 VM. A plain linked exit without a token leaves the old PID available to the first exchange. A getter first removes it. A label alone suffices for [tagged exit delivery](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_proc_sig_queue.c#L1700-L1703) to [read the tracer](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_trace.c#L919-L941) after the child has left the process table. This clears the dead PID whether or not the send bit is set. The [exchange itself](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_trace.c#L449-L494) only validates its new argument.

The prepared exit path performs this read without changing the target of the preallocated event. The six pairs in [Part232ExitRepairCases](../../../../tools/Validation/Erlang.Differential/Part232ExitRepairCases.cs) retain both possible exchange results and the existing live self-tracer suppression and serial checks.
