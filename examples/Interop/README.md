# C# and Erlang in one solution

From this folder with .NET 10 SDK 10.0.4xx (local patch roll-forward):

```powershell
dotnet build Interop.slnx -c Release -m:1 -p:BuildInParallel=false
dotnet run --project Pure -c Release --no-build
dotnet run --project App -c Release --no-build
dotnet run --project Host -c Release --no-build -- 154
```

Run `./verify.ps1` for the same suite plus an exact equality probe, an intentional PURE001 build failure and recovery. A successful Pure prints `6, 4, 6`, App prints `{locked,2}`, Host prints PASS then checks all four result lists and reports timing. An uncaught failure or nonzero exit fails the run. See [local results](../../docs/validation/part-2607/results.md).

## Choose a boundary

* **Pure** uses [query.erl](Pure/query.erl) as an AdditionalFile. The incremental [generator](Generator/ListGenerator.cs) runs in the compiler only. Call `List<int> output = Query.Run(input);` on an existing list. The generated foreach filters and maps in input order into a fresh list, preserving duplicates. Null throws ArgumentNullException. Concurrent mutation is unsupported. Only signed Int32 values, checked multiplication (OverflowException), greater-than and exact integer equality (=:=) are supported. Erlang integers can grow beyond that range.
* The whole input must follow the example's single module, export, function, variable names and punctuation, with decimal Int32 literals in place of 2 and 0 and either > or =:=. Spaces around operators are optional. The template recognizer accepts no comments, other patterns, calls, folds, floats, additional clauses or other module names. Give it exactly one query. Unsupported syntax fails the build at file start with PURE001. There is no runtime fallback. The negative fixture includes self().
* **Runtime** compiles the same file again as an ErlangSource in Host. It also runs [worker](Host/worker.erl), [routing policy](Host/routing_policy.erl) and App's [main](App/main.erl) through registered generated definitions. No external Erlang node or BEAM file is involved. C# owns ProcessRuntime via await using, spawns a fresh client per request and checks Completion separately from its value. Ref matches one response. Receive expires after 150 ms, leaving unmatched messages in the server mailbox until shutdown. The outer ten-second watchdog bounds waiting only. It does not undo a send, cancel work or retry a request.
* **Bridge** registers only fixed delegates at startup. [Adapter](Host/Adapter.cs) takes one Integer, rejects other terms and out-of-range integers with badarg, returns a checked double as Integer or overflow. Zero is a test sentinel for long I/O. A thread-safe latch signals entry, another actor reads the counter before host cancellation yields cancelled. No thread sleeps, reflection, eval or caller-selected CLR method. Unexpected exceptions fail the process. No shared mutable service state. The token is host-scoped, cancellation is cooperative, and the singleton latch is for one probe. Production calls need independent deadlines, bounded concurrency and explicit failure mapping. CPU-bound or blocking services require separate bounded workers.

## Build and editor

Open Interop.slnx in VS 18, select Release, set App (Erlang main) or Host (Interop host) as Startup Project. Pure also runs directly. The solution includes the full project dependency graph so Release builds the Release tool. [Interop.targets](Interop.targets) tracks .erl changes for VS and reports missing items (INTEROP001) and missing or wrongly named inputs (INTEROP002). The projects opt out of implicit hybrid preprocessing. [Erlang.Net.targets](../../build/Erlang.Net.targets) resolves Erlang.Tool first, compiles explicit ErlangSource items into obj before CoreCompile, tracks input/tool changes and includes generated C#. Inspect the failing .erl and tool output on an Exec failure. SDK Roslyn references resolve from the selected .NET SDK even under desktop MSBuild.

AdditionalFiles keeps one source shared with runtime checks and provides build diagnostics. A raw C# string would need an explicit API and constant extraction or a partial method generator to avoid parsing at runtime. A pre-compile MSBuild tool can rewrite hybrid files but complicates editor positions and dependencies. Standard Roslyn accepts no arbitrary Erlang expression inside C#. No extension required for builds or managed debugging. Syntax coloring alone offers no semantic navigation. A future language server could supply diagnostics and go-to-definition. Erlang breakpoints and stepping need source mapping and debugger integration. No VS extension installed or F5 claim.

## Sketch inventory

Reviewed 14 entries in place after checking paths and size. Input SHA-256 C5934B028F4A89EB145BD50DD6D73CA098E4E170BAAC2985C2C63441B1C61E74 (212057 bytes). No archive programs executed. README.md and API_CONTRACT.md describe an aspirational facade. ErlangNET.Sketch is not a dependency.

| documents/ | code/ | Working equivalent and boundary |
|---|---|---|
| 01_processes.docx | 01_counter_SKETCH.cs | Host uses Spawn, Send, worker:loop and ask. Add 3 then read 3. No generic ReplyPort, named typed slot, mailbox bound or TrySend acknowledgement. |
| 01_processes.docx | 01_selective_receive_SKETCH.cs | worker:select_quote returns {42,7} or {cancelled,7}. Earlier unrelated message remains available. Local integer ID and price replace Guid and decimal. |
| 02_supervision.docx | 02_supervision_SKETCH.cs | Host observes abnormal Completion and explicitly starts another PID. Both first pings return 1. No replay, automatic child slot, monitor API, restart intensity or OTP supervision guarantee. |
| 03_state_machine.docx | 03_state_machine_SKETCH.cs | App implements locked/open with recursive state, pass count and one ref-tagged send_after (25 ms). Ends on lock. No generic transition API, repeated cycles or gen_statem parity. |
| 04_interop.docx | 04_low_level_reference_SKETCH.cs | Host registers demo:answer/0, calls from a spawned context, checks 42 and normal exit. |
| 04_interop.docx | 04_module_interop_SKETCH.cs and routing_policy.erl | Host calls route/2 with BitString and Integer and checks whole tuples for chat/4096, too_large and unsupported_input. Source build replaces hypothetical LoadBeamAsync. No general codec or binary loader claim. |

The 20 ideas in documents/00_overview.docx map to the following building blocks. These are design applications, not 20 tested products.

| Ideas | Example | Missing production work |
|---|---|---|
| 1–5 cart, room, presence, device, cache | Counter and gate own local state | Persistence, eviction, reconnect, ordering across senders |
| 6–8 background workers, connections, tenant isolation | Replacement PID and timed state | OTP restart policy, backoff, quotas |
| 9–11 quotes, coalescing, rate limiting | Selective receive and timer | Fan-out, waiter bounds, token accounting |
| 12–15 breaker, approvals, import, telemetry | State transitions and list transformation | Durable workflow, backpressure, windows |
| 16–19 module reuse, migration, fault tests, AI coordination | Route, adapter and crash check | API versioning, orchestration, isolation |
| 20 large OTP applications | Separate qualification required | No RabbitMQ or full OTP readiness implied |
