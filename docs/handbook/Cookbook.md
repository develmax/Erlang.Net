# Six executable sketches and a typed list

Run `pwsh -File examples/Interop/run-sketches.ps1` from the repository root. To repeat a single scenario after building, change to examples/Interop and run `dotnet run --project Host -c Release --no-build -- 154` or replace Host with App or Pure. The integer fixes the measurement seed. The archive's proposed ErlangNET.Sketch types are unnecessary. These examples use actual runtime handles, Erlang modules and typed C# methods.

## 1. Keep state in a process

Open [Host/Program.cs](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/Host/Program.cs) and [worker.erl](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/Host/worker.erl). The host starts worker:loop/1 at zero. The worker keeps the current integer as its next function argument.

```erlang
{add, Delta} -> loop(N + Delta);
{From, Ref, read} -> From ! {Ref, N}, loop(N)
```

Sending an addition of 3 precedes a read. The request sends a fresh reference and accepts only a response carrying that reference. The first read returns 3. An unknown request times out after 150 ms. Subtracting one and reading again produces 2, demonstrating that the worker survived the caller's timeout. The unknown message remains in the mailbox. A real protocol needs a policy for discarded or unexpected requests.

## 2. Match one reply without losing another

The quote example first puts a quote for a different request in its own mailbox. A matching price gives `{42,7}`. Cancellation gives `{cancelled,7}`. An ignored event triggers the 500 ms receive timeout and gives `{timeout,7}`. In each case the second receive recovers the earlier value 7. Removing the identifier from the first receive pattern would let the wrong quote satisfy the request.

The timeout bounds waiting. It cannot retract an already sent message. The host also bounds its own waits so a broken example fails instead of hanging forever.

## 3. Replace a failed worker

The single-child supervisor in Host starts a process and writes its handle to a channel. The client pings it twice and sees 1 then 2. A crash ends the child abnormally. The owner observes Completion and starts another child. The client checks the PID changed and confirms the first ping now returns 1.

The owner allows three restarts in a rolling 30-second interval. Explicit shutdown cancels the owner before sending stop to the child. Publishing the handle means the process was spawned. The first successful ping confirms responsiveness. No request is replayed, and in-memory state is lost. This compact C# example covers one child and does not implement an OTP supervisor tree.

## 4. Model a timed gate

[App/main.erl](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/App/main.erl) starts locked. Unlock starts a 25 ms timer carrying a unique reference. Each pass increments the function argument. The ordinary run finishes at `{locked,2}` when the matching timer arrives. The second run puts an explicit lock before the second pass and finishes at `{locked,1}`. Neither the trailing pass nor a stale timer should increment that result. The example ends the process after the assertions. A continuously cycling gate would also need to handle leftover events.

## 5. Separate a function value from an exit reason

Host registers demo:answer/0 as a fixed delegate returning `Term.I(42)`. The calling process supplies its context to Modules.Call. The host records the returned term in a TaskCompletionSource and separately verifies a normal exit. Checking only Completion would miss a wrong answer.

For a second example, [Adapter.cs](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/Host/Adapter.cs) doubles a checked integer. The tests cover 21, an atom, overflow and an out-of-range integer. A pending call uses zero as a sentinel. Another process can read the counter before host cancellation releases that call. Only registered delegates are exposed.

## 6. Run one routing policy through two engines

[The policy](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/Host/routing_policy.erl) accepts a binary queue name and a size. The first host registers a generated module. The runner then compiles a BEAM file and launches a fresh host that checks the published image owns route/2. Reproduce the second run from examples/Interop after the script completes.

```powershell
dotnet run --project Host -c Release --no-build -- 154 Host/obj/routing_policy.beam
```

| Input | Expected term |
| --- | --- |
| chat with 0, 4096 or 65536 | `{ok,{<<"interactive">>,65536}}` |
| chat with 65537 | `{error,too_large}` |
| chat with -1 or mail with 1 | `{error,unsupported_input}` |

An unexpected tuple, failed publication or missing export fails the run. A binary containing UTF-8 text and an atom with the same spelling are different terms.

## 7. Process a C# list without starting a runtime

[Pure](https://github.com/develmax/Erlang.Net/tree/main/examples/Interop/Pure) binds a supported Erlang comprehension to a typed C# method at build time. Call `Query.Run(input)` on a List of integers. The example keeps positive values, doubles them and preserves order and duplicates. Host compares results with a loop, LINQ and a runtime call before reporting timings. Use `./verify.ps1` to check the pure output has no Erlang runtime DLL and that an unsupported expression reports PURE001. Timing from one run cannot predict service latency.
