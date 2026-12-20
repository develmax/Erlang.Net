# P2 file and invocation profile

From the repository root use the same installed tool, feed and OTP paths as [P1](../README.md). Keep the SDK override under artifacts only. Start with an empty output directory for each run. The first command creates it and prints its path. Use that directory as $run. The reader needs Microsoft.Diagnostics.Tracing.TraceEvent 3.1.21 (MIT, [PerfView](https://github.com/microsoft/perfview)) in the NuGet cache or a configured feed.

~~~powershell
$p = "tools/Validation/differential/profile"
py -3 "$p/run.py" $erl $cli $feed
Push-Location artifacts
dotnet build "../$p/reader/Reader.csproj" -m:1
Pop-Location
py -3 "$p/stacks.py" $run "$p/reader/bin/Debug/net10.0/Reader.dll"
py -3 "$p/summary.py" $run
py -3 "$p/summary.py" docs/validation/part-2606
~~~

The last command checks the archived run. See [results](../../../../docs/validation/part-2606/profile.md). Use normal Python with assertions enabled. The reader writes an intermediate etlx file beside the trace. Stack collection runs separately and its timings must be discarded.

## Boundaries

* Same normalized P1 files and value/0, one caller. Each of three rotations starts new processes. CLI compile emits C# only. OTP compile:file writes deterministic BEAM. Both wall times include process startup and exit. A separate Release rebuild includes restore for all four generated files and the consumer. Tool binaries are the P1 packages, built in Debug. Tiered compilation disabled for the .NET measurement processes, including CLI and build. ERTS uses +S 2.
* Load starts in an initialized host. CLR measures reflection and Register including OTP registry setup. ERTS measures code:load_abs. Cold is the first external call after load inside the actor or VM, excluding actor creation. OTP uses os:perf_counter because the local monotonic timer rounded quick calls to zero. Sub-microsecond first calls include timer overhead.
* Warm loops check every value after 500 warmups. Compare ETF bytes across hosts. Counts differ to resolve short ERTS calls. Times in raw.json are ns, hot and samples are batch totals. CLR bytes are process-wide managed allocations during each loop, including possible background work. OTP traces a separate loop with call_memory, including the final base case. Multiply words by wordSize. These counters have different scopes and do not measure retention, native memory or build costs.
* The CLR stages are independent paths. Registry is the public host call. Invoke uses Execution.InvokeAsync. Body uses EvaluateAsync for a closed expression with no module. Literal uses that same API on the previous result. The latter two change ownership and binding context. Their difference includes actual computation, term creation and runtime checks. Subtracting it from registry would overstate potential code generation savings.
* The reader retains sample-profiler stacks containing an Erlang.ModuleRegistry method with Call in its name and counts the innermost resolved Erlang frame. Includes warmup and first invocation. Omits unresolved stacks without that marker. Runtime and framework work below a managed frame is charged to that frame. Inlining and asynchronous continuations can obscure attribution. Counts are sampled stack observations, not exact CPU percentages.
