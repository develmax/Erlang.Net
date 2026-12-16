# Part 2110 — Closure arguments across a heap check

Parent `ce6d51f16ea333e62547ddfcd9651dc1fa146508`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. .NET SDK 10.0.400. Final direct compiler SHA-256 `9368550284A4E4971F6AD38C94C00CD3A14E6D9027414FCEA5E161E8332A3C82`.

The direct C# emitter propagates call results and constants through the straight-line copies surrounding construction of a closure without captures. It proves the later uses of every saved Y value, reserves the incoming X0 as a GC root and constructs the closure in X1. The outgoing copy schedule consumes the old X0 before writing the closure argument. A two-register cycle becomes a swap. Captured environments, unknown inputs, exception handlers, and live closure slots keep the original sequence. A local redefinition can start a new stack lifetime before a call result exchange. The earlier value must be dead and all paths to the new use must pass through the exchange.

The implementation reuses BeamProjectionFlow, WriteHeapRoots, the argument-cycle writer and the disjoint frame layout code. The reference algorithms are find_yregs_is in beam_ssa_pre_codegen and order_moves in beam_ssa_codegen at the pinned Apache-2.0 OTP revision. No dependency was added.

| Uncached compilation, one worker per invocation | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve release images](sample/report.json) | 1 | 11 | 0 | 0 | 4.987218 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 0.9173065 s |

EUnit remains the sole matching image in the twelve. Zero gained, zero lost. Three generated files changed. The two stages used fresh outputs, a separate source tree and generated public-key inputs. The only reuse in ranking was cached disassembly. [Whole-file SHA-256](final-physical-delta.json) · [Sample receipt](sample/receipt.json) · [Controls](controls/receipt.json) · [First stage](initial/report.json) · [Final rank](final-rank.terms).

The full normalized function listings agree for [snmp_app get_env/0](instructions/snmp_app.get_env-0.actual) and [cprof analyse/1](instructions/cprof.analyse-1.actual) against their respective [SNMP](instructions/snmp_app.get_env-0.ref) and [cprof](instructions/cprof.analyse-1.ref) references. Their frame widths fell from two to zero and from two to one respectively. The scheduler fold setup also uses X registers. Six initial allocate widths and one allocate_heap width still exceed OTP in the ranked group with equal live counts.

Windows ERTS loaded all three changed modules in individual VMs with one scheduler. Reference and candidate output logs agree for SNMP skeleton start and shutdown, cprof reports without active counters, and scheduler utilization with ordinary, mixed, zero and erroneous inputs. [SNMP](native/final-snmp_app.log) · [cprof](native/final-cprof.log) · [Scheduler](native/final-scheduler.log). Each reference log and its eval are in the same directory.

Seven selected managed cases passed. The parent lacks the new private scheduling method and fails the new exchange assertion. The diagnostics include the parent instruction listings. [Focused cases](final-focused.log) · [Lookup failure](parent-focused.log) · [Parent exchange failure](parent-exchange.log).

Initial SDK layout staging lacked the tools directory. Adding all standard roots fixed enumeration. The two initial isolated builds suppressed project references in empty outputs and GenerateDepsFile could not locate Erlang.Runtime.dll. Building the runner with its dependencies and seeding the harness with its dependency files fixed preparation. The harness used the final rebuilt compiler. [Runner error](initial/runner-build.log) · [Harness error](initial/test-build.log) · [Compiler](final-build.log) · [Harness](final-test-build.log) · [Layout](layout-final-check.log).

Source admission passed 13 checks and 5,779 Resource529 dependencies. The readiness CLI uses the immutable Part 2071 managed baseline, 733 registered MFAs and zero registration changes. The complete project gate and 1,366-image acceptance were outside this iteration. [Admission](final-source-admission.json) · [Resource529](final-source-resource.json) · [Readiness](readiness-result.json).
