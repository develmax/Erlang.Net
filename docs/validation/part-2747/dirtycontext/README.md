# Normal and dirty context switches

Use `py -3 docs/validation/part-2747/dirtycontext/run.py <dotnet.exe> <escript.exe>` from the repository root. Keep the sibling `managed/NoOriginal.targets`. `--debug` selects separate Debug binaries.

## Endpoint semantics

OTP 29.2.1 increments the run queue's process context switches [upon selection](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L10172-L10184). [The aggregate](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L12093-L12100) includes [both dirty queues](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L534-L552). [The built-in dirty scheduler probes](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/beam_debug.c#L1167-L1252) dispatch an initial normal call inline and schedule CPU or IO requests on their respective workers. Only the `scheduler,type` operation is needed for the reference comparison.

The implementation reuses the project scheduler, mailbox control wait, dirty worker execution and .NET task scheduling facilities. The OTP and local sources are Apache-2.0. No native extension or additional dependency is required. Record a real dirty process dispatch after validating the physical worker and before executing its body. A normal request already on its owner's execution turn runs there. An explicit reschedule or an off-turn call still goes through the owner scheduler. Start the dirty completion wait on the existing owner turn when it has the correct task scheduler and no foreign synchronization context. An immediately completed operation yields once so the result still arrives on a fresh normal turn. The off-turn path preserves explicit normal admission. Signals and interrupts remain active while the dirty body is running.

## Evidence

For each fresh process the probe records raw context-switch count and zero reserved field before and after a normal request, a dirty CPU request, a dirty IO request, and the two respective calls through `dirty/3`. Every row requires deltas `{0,2,2,2,2}` on OTP and .NET. VM totals at process start are intentionally independent.

Before the correction all 64 strict and 64 mixed rows added two switches during the immediate normal call. Dirty deltas varied from two to three due to an extra queued normal wait while the actual dirty dispatch was uncounted. See `artifacts/dirtycontext/{strict,beam}-before.etf` and `before-raw.log`. After correction the isolated Release runner passed all four profiles with one and two normal schedulers, 64 fresh processes per profile, explicit C# debug primitives and a single worker of each dirty kind. The report is `artifacts/dirtycontext-lds34uxz/matrix.json`.

The 147-case Release selection includes process exit during physical work, worker disposal, queue cancellation, CPU and IO rescheduling, scheduling statistics, signal waits, exact reduction barriers and IO helpers. Ten fresh one-CPU runs repeated all seven selected context and scheduling probes. One permanent test observes the count from inside the dirty callback before return and another checks actual Erlang requests including errors. The strict builds contain neither the BEAM interpreter assembly nor retained original OTP assets. This proof covers scheduler probes, not native extension execution costs or OS thread switches.
