# gen and proc_lib

From the repository root on Windows, supply the .NET SDK executable, OTP 29.2.1 escript and a Git checkout with the pinned tag.

```powershell
py -3 docs/validation/part-2745/gen/run.py $sdk "$oracle/bin/escript.exe" $reference
```

The [driver](run.py) verifies the installed and vendored gen and proc_lib BEAM files, the OTP release, the commit behind the tag and the original gen_server_SUITE source hash. It compiles that suite solely for the connected observations. Each mode runs in a separate process with PATH empty and Erlang environment settings removed. The strict Release build excludes original helper resources and has no interpreter dependency.

| Selection | Direct comparisons | Connected observations | Total |
| --- | ---: | ---: | ---: |
| Managed gen and proc_lib, stripped build | 70 | outside this build | 70/70 |
| Managed gen and proc_lib, mixed VM | 70 | 361 | 431/431 |
| Original gen and proc_lib, mixed VM | 70 | 361 | 431/431 |

The [direct oracle](oracle.escript) checks request IDs, names, replies, registrations, failures, timeouts, response sets, options and callback status formatting. For exceptions it preserves the class, reason and all gen frames. A caller in escript has a different stack from a host call. The [connected oracle](effects.escript) uses the same four BEAM observers on both engines and compares their complete results, including stacks for 72 cases at each of five depths. The final call executes the unmodified gen_server_SUITE:reply_by_alias_with_payload/1 on all three VMs with an interpreter, including the oracle.

In early runs an error in a collection timeout lost a source frame in managed dispatch. An invalid fractional receive timeout also used the following instruction's location on BEAM. The runtime now attributes the timeout to the wait instruction when no prior trace exists. The final counts include those rows. [Recorded digests and selection output](../results.txt).

The registered interfaces contain all 30 gen and 39 proc_lib API exports. Additional [permanent tests](../../../../tests/Erlang.Tests/Compiler/Integration/GenContractChecks.cs) use live servers, monitors, late replies and GC. Original gen imports erlang, error_logger, global, lists, maps, proc_lib and sys. Running the direct cases without BEAM does not exercise every imported service, distributed endpoint or user callback. Existing proc_lib divergence decisions stay open.
