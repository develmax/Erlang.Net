# Next steps

Reproduce the [cold and unreserved list deltas](validation/part-2750/DIAGNOSTICS.md) without preloading the caller. Trace allocation and collection before the first differing charge. Verify read_concurrency through both ETS metadata queries and recheck the [controller routes](validation/part-2750/services/README.md).

Check [PR 176](https://github.com/develmax/Erlang.Net/pull/176) at its current commit. Replay the [Part 2749 promotion and cleanup probes](validation/part-2749/README.md) after changes to the collector, stack, driver or source selection. Compare the archive, scan, file and default logger configurations using actual registrations and managed-only startup. Extend the compiler, archive and list providers with the original BEAM retained as an explicit alternative.

Use the [current tuple validation](validation/part-2748/tuple-heap/README.md) for guest tuple identity, physical heap limits and the latest Windows results. Verify the actual PR head and main before continuing. Reproduce the segmented 80-word allocation with a guest caller. Preserve the observed total, peak and shared charges when comparing it with the contiguous control.

Keep the three [large binary reply cases](validation/part-2748/ci-windows/large.json) and the wake-size discrepancies open. Replay the [1,635 host dictionary calls](validation/part-2748/process/dictionary/run.py) and retain all 314 process inspection controls. Investigate the first wake allocation, literal ownership and the delayed unannotated callback. Compare physical atom order on an ordinary wire encoding and a deterministic encoding, with no reordering by the test. Extend direct generation and the archive and I/O providers, then repeat [the integration checks](validation/part-2748/INTEGRATION.md). The [work queue](remaining-work/AUTONOMOUS_PROGRESS.md) preserves the open process, native, memory and platform requirements.

## Earlier plans

Continue from [Part 2746](validation/part-2746/README.md). Check the process memory and reduction changes against identical entry paths in OTP and Erlang.Net. Include exception and dictionary fragments, minor promotion, heap minima, signal delivery, process info and scheduler observations. Keep [all inherited cases](remaining-work/divergences.json) and raw failed comparisons. Then integrate sets of sets, compiler syntax trees and filesystem dependencies as described in the [backlog](remaining-work/AUTONOMOUS_PROGRESS.md).

Continue from [Part 2745](validation/part-2745/README.md). Integrate sets, dict, gb_trees, gb_sets, array, calendar and the two digraph modules. Validate their ETS traversal dependencies before accepting graph order. Use the [work queue](remaining-work/AUTONOMOUS_PROGRESS.md) for the process dictionary, heap promotion, trace and loader work. Keep exercising the stripped builds after each registration change. Preserve the queue and node discovery controls when changing heap storage. Investigate the recorded cold-start timeout of the maps and proplists workload across builds.

Continue the [managed OTP work queue](remaining-work/AUTONOMOUS_PROGRESS.md) from [Part 2744](validation/part-2744/README.md). Enforce managed-only execution at startup and during dynamic loading. Validate the gen and proc_lib dependency chain, kernel_refc and NIF loading diagnostics against OTP 29.2.1. Reconcile process memory and remaining selectors with ERTS.

[Part 2743](validation/part-2743/README.md) covered normal sender exit. Next interrupt the sender externally while the receiver retains a queued prefix.

[Part 2742](validation/part-2742/README.md) covered local termination during send. Next test concurrent sender teardown and recipient exit.

[Part 2741](validation/part-2741/README.md) covers queues filled before termination. Next race concurrent senders with kill and monitor removal.

[Part 2740](validation/part-2740/README.md) covers normal and explicit exits. Next test external termination while messages and shared binaries remain queued.

[Part 2739](validation/part-2739/README.md) shows warmup-sensitive timings. Measure cold starts and retained scratch storage across many workers.

[Part 2738](validation/part-2738/README.md) shows mixed timing results. Profile the planning and commit phases and repeat the outstanding port checks on a suitable Windows host.

[Part 2737](validation/part-2737/README.md) keeps a conservative staging threshold. Evaluate budgeting against actual planned destinations and outstanding port scenarios.

[Part 2736](validation/part-2736/README.md) lists outstanding port scenarios. Recheck them on a Windows host that permits redirected process streams.

[Part 2735](validation/part-2735/README.md) covers transient process arena budgets. Next measure native peak usage across pinned and fragmented heaps and run the complete suite.

Measure [copying GC](validation/part-2734/README.md) peak memory under max_heap_size and binary pressure. Exercise mixed pinned and movable slabs and repeated promotion into a partially occupied old generation.

Extend the [generation tests](validation/part-2733/README.md) to mixed slabs and repeated promotion under binary pressure. Preserve root identity and resource lifetime before enabling relocation.

Extend [Part 2732](validation/part-2732/README.md) to shared subtrees and retained slabs. Compare handler elimination in source expressions, then test remote logger overload and neighbour reports.

Expand the [Part 2731 matrix](validation/part-2731/README.md) to compound spawn arguments, larger line tables and retained binary views. Compare promoted survivors and fragment accounting on repeated minor attempts. Exercise remote neighbour crashes and logger overload, then run native filename and callback tests on Linux.

Extend the [sleep heap comparison](validation/part-2730/README.md) to dynamic versus literal argument tails, compound terms, partially occupied slabs and large minima. Check hibernate/0 separately.

Validate managed lookup costs against live code loading and concurrent replies. Extend nested allocation coverage to multiple sends, different exception graphs and larger envelopes. Check physical intermediate growth separately. Verify live roots at 376 even though the reduction counts match. Validate local send accounting during recipient exit. Extend remote coverage to disconnects and legacy dictionary queries. Verify max_heap_size at ERTS collection boundaries, including automatic collection across BEAM instructions, pre-sweep warning metadata, concurrent writable growth and pre-sweep root timing. Validate application_controller startup without ac_tab, confirm the full post-fix gate in one environment with named pipes available, and close the 24 remaining known default-ledger differences. Add paired cases for the other 777 selectable signatures and extend the module inventory beyond the 37 alternatives. See [Part 2717](validation/part-2717/README.md).

When changing the inline emitter or direct preprocessor, run the [embedding checks](../examples/Embedding#verification) and repeat the external project walkthrough.

For embedded Erlang, repeat the [host tests](validation/part-2701/README.md) in isolated IDE profiles with desktop access. Exercise mixed-file parsing, call breakpoints, stepping, completion, rename and stale maps across edits. Expand the typed subset only with explicit CLR and OTP semantic tests.

When changing hybrid preprocessing or process execution, run `dotnet build examples/HybridBasics -m:1 -t:VerifyFailures` alongside the larger HelloHybrid regression.

Before publishing a dual-target release, check both Interop jobs, Orders on CLR and BEAM for each runtime, and the eight extracted compiler archives.

Before tagging, verify the publisher accounts, environment and policies in [release setup](handbook/Releases.md).

Verify [tagged distribution](handbook/Releases.md) on a protected tag after the Windows build passes. Confirm package ownership and enable Pages and Wiki before deployment.

## Part 2676 - Domain names and BEAM reader compatibility

Verify the Linux runtime metadata comparisons against the same Linux installation that produced the reference images. Check the PR workflows on the final revision.

## Part 2675 - PR 165 source verification and review

Check the remote workflow results for the current PR #165 revision. Local passive checks only establish source consistency.

## Part 2674 - Debugger color controls and NuGet symbols

Verify symbol loading against a staging symbol server and evaluate source retrieval for generated modules. Exercise the picker with additional Visual Studio accessibility themes.

## Part 2673 - Erlang Observer and hybrid package identity

Measure observer overhead on sustained runnable and ETS workloads. Investigate retained-object attribution and scheduler interval measurements without changing guest flags. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

Measure process view latency on workloads dominated by runnable processes, refine diagnostics for repeated selective receive and test high contrast and large fonts with additional user themes. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

Measure scheduler throughput and editor responsiveness on production-shaped workloads with many runnable actors. Expand coverage for supervisor restarts, mixed managed stacks, theme switching and native DataTip interaction. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

Measure editor latency on large live multi-process applications. Improve branch-specific binding identity and add automated native popup expansion and palette checks under multiple themes. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

Extend correlated branch environments beyond simple guard complements. Cover dynamic map keys, floating-point bounds, recursive record declarations and binary comprehensions with additional OTP differential fixtures. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

Extend dynamic apply, overload correlation, fold widening, higher-order library models and range reasoning. Compare more cases with reference OTP. Preserve v1 package coverage and v2 source-versus-consumer parity checks. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

Extend packaged aliases to parameterized types. Track dependency constraints inside previously compiled interfaces when downstream applications override a provider version. Add project-specific IDE selection for non-default assets paths, targets and custom restore layouts. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

Extend success typing to higher-order calls, range and binary constraints, correlated overloaded type variables and project dependency metadata. Compare larger OTP applications and measure missed findings and false positives. Preserve conservative handling of dynamic calls. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed editor analysis

Map project-specific definitions and include search paths into editor EPP. Extend guarded overloads, record and map field inference, remote type constraints and safe rename support for generated forms. [Evidence](validation/part-2665/README.md).

## Part 2664 - Shared Erlang IntelliSense

Extend editor mappings to full compiler EPP output, add clause flow for case and receive and measure latency on very large OTP workspaces. Continue the property and package mutation checks from part 2663. [Evidence](validation/part-2664/README.md).

## Part 2663 - Visual Studio projects and shared Erlang language service

Exercise UI package mutations and property round trips in disposable profiles. Add incremental indexing and preprocessing-aware symbol resolution. Extend debug scopes to named recursive funs and comprehensions. [Evidence](validation/part-2663/README.md).

## Part 2662 - Compiler debug maps and Visual Studio 2026

Extend lexical coverage to named fun recursion and comprehensions, test independent process failure stops and add project-system support in Visual Studio. Exercise non-Windows DAP clients. [Guide](ERLANG_SDK.md#visual-studio-2026) · [Evidence](validation/part-2662/README.md)

## Part 2661 - Erlang source debugging in VS Code

Move debug probes into the compiler after preprocessing, preserve tail calls, extend scopes to closures and add exception stops. Exercise Unix editors and additional IDE clients. [Guide](ERLANG_SDK.md#debug-erlang-applications-in-vs-code) · [Evidence](validation/part-2661/README.md)

## Part 2660 - EUnit and dotnet test for .erlproj

Validate .erlproj discovery in IDE project systems and on Unix. Extend EUnit coverage for process isolation, parallel groups and individual generated case reporting. Verify the distinct Microsoft.Testing.Platform runner before claiming support. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

Integrate Erlang test discovery and execution with dotnet test. Extend release validation to Unix, native library closure and service shutdown. Treat relup and upgrades separately. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

Complete the original OTP release workflow with boot scripts, versioned application paths and reproducible release manifests. Extend lifecycle comparisons to included application phase coordination, supervisor trees and controller shutdown under load. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

Exercise application start, stop, restart and included application ownership against the OTP controller. Keep boot scripts, ERTS release packaging and test and IDE integration as separate work. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

Integrate OTP application resource declarations, configuration and priv assets with pure Erlang projects. Treat lifecycle and full ERTS releases as separate follow-up work. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

Check optimization diagnostics for additional runtime identifiers and custom publish transforms. Keep dynamic registration decisions with the application owner. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

Check report attribution for bundled and trimmed deployments. Keep restore and startup explanations distinct from runtime tracing. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

Exercise split catalogs under locked restore, central package management and static graph builds. Compare local and packaged outputs when a local project compiles both formats. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Extend testing to central versions, locked restore and solution-level static graph restore. Validate framework-specific project selection before supporting additional target frameworks. Explicit on_load ordering and native providers remain separate work. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

Exercise additional restore modes including solution-wide static graphs, central versions and locked restore. Extend declarative requirements to unpacked ProjectReference libraries. Explicit on_load ordering and native dependencies remain independent work. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

Extend cross-application execution tests to include native providers, explicit callback ordering and downstream package consumers. Run the full regression and required platform gates before release. Keep the earlier part 2649 full run associated with its own revision. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

Check Linux and the remaining CI lanes for the new dependency graph. Keep engine delivery independent of the shared loader and exercise additional consumer environments before any public package release. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

Complete a clean full regression run with native probes and the reference provider prepared. Refresh readiness from a passing report. Continue separating image decoding and execution helpers from shared module lifecycle. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

Check the fresh pull request workflow against the promotion commit. Keep the historical backend variant isolated. Extend behavior coverage of the new comparator and maintain the separate [compiler reproduction profiles](validation/part-2643/README.md) when updating the corpus.

## Part 2642 - OTP candidate checks (before promotion)

The [candidate review](validation/part-2642/README.md) covered the frozen backend variant. Keep the shipped and recompiled BEAM results separate.

## Part 2641 - Runtime selection and target compiler differences

Use the [per-file controls](validation/part-2641/README.md) when reviewing the Windows build profile. Retain the target optimizer fixes. Exercise deferred registry imports in larger code, I/O and DETS workloads and review frozen inputs before promotion.

## Part 2640 - Full OTP upgrade rehearsal

Review the [29.2.1 rehearsal](validation/part-2640/README.md) before promotion. Resolve target compiler differences, cmp_term/4 and code, io and dets startup. Revalidate frozen inputs and variant provenance with their owners. Run the pinned SDK and required platform workflows.

## Part 2639 - Isolated OTP update candidate

Review the [staged-update checks](validation/part-2639/README.md), especially cmp_term/4 and put_record/6. Rebuild the execution manifest and boot atoms before considering a pin change.

## Part 2638 - Isolated package consumers

Check all isolated package consumers and the complete PR matrix before merging [PR 163](https://github.com/develmax/Erlang.Net/pull/163).

## Part 2637 - Windows checkout

Confirm the corrected monitor snapshot passes on hosted Windows and check [PR 163](https://github.com/develmax/Erlang.Net/pull/163) before merge.

## Part 2636 - Source cleanup and validation

Check the [full local results](validation/part-2636-literals/README.md) against the PR matrix and review findings before merge.

## Part 2634 - Library roots and archives

Use the [Unix comparison](validation/part-2634/README.md) to check future library resolver changes alongside Windows.

## Part 2616 - Standard-stack C# initialization

Extend execution coverage beyond the four direct calls. Check successful Windows port communication and broader OTP application lifecycle behavior. The [P1 report](validation/part-2608/table.md) retains the separate BEAM gaps.

## Part 2615 - Windows OTP to C#

Split large generated static constructors to reduce Windows stack demand. Investigate source registration collisions, port errors and application loading. Keep [compilation and runtime results](validation/part-2607/README.md) separate.

## Part 2614 - Project license

The [Apache-2.0 decision](license-audit.md) closes the license selection task. Check [third-party notices](../licenses/README.md) when dependencies or shipped assets change.

## Part 2612 - [Adaptive Pure joins](../examples/Interop/Pure/README.md#choosing-a-plan)

Test highly skewed keys, selective outer filters and wider tuples before generalizing the [local thresholds](validation/part-2612/results.md).

## Part 2611 - [Automatic Pure joins](../examples/Interop/Pure/README.md#automatic-equality-joins)

Measure the effect of outer selectivity, skewed keys and very large inputs before choosing any size threshold.

## Part 2610 - [Pure invoices](../examples/Interop/Pure/README.md)

Investigate indexing repeated equality matches while preserving duplicate order. Check cost and memory for large key sets.

## Part 2609 - [Typed lists](../examples/Interop/Pure/README.md)

Test more property types and guard combinations against a separately defined oracle. Measure sparse selections and pooled memory retention before tuning filtered output.

## Part 2608 - [C# interop](../examples/Interop/README.md)

Debug the App and Host profiles interactively in Visual Studio. Qualify automatic OTP supervision separately from the sample host restart.

## Part 2607 - Project guide

Use the quick start for a local smoke test. Continue the Part 2606 profiling work separately. See the [guide](project-guide.md) and [validation notes](changelog/0217.md).

## Part 2606 - CLR profile

Measure runtime accounting and source locations with nonconstant arguments before revisiting direct emission. Keep the [P1 gaps](validation/part-2605/audit.md) open.

## Part 2605 - Differential file execution

Profile matching workloads before considering direct CLR lowering. Track basename enforcement, on_load projection, application bootstrap and port errors separately using the [audit](validation/part-2605/audit.md).

## Part 2604 - Managed CLI file input

Extend the [CLI fixtures](../tools/Validation/cli-files) into a differential matrix tracking compilation, execution, diagnostics and BEAM metadata independently.

## Part 2603 - Windows source admission

Verify all independent groups on the new GitHub head. Keep passive source admission separate from execution results.

## Part 2602 - Compiler atom initialization

Check alternative boot scripts and concurrent module loading. Review the four manual native observation plans before reuse. Run the full project gate before publication.

## Part 2601 - After release validation

Keep the four independent partitions and their exact coverage checks. Extend third-party project validation to more compiler options and hosted transforms. Require separate loading and behavioral evidence.

## After Part 2600

Run the connected project gate and uncached release comparison on final inputs. Keep [external project results](validation/part-2600-rebar/README.md) separate. Broader compiler options and third-party plugin coverage remain open.

## After Part 2599

Confirm the Windows source admission on PR 153 and resume Cowboy and Rebar3 dependency builds. The full connected gate remains pending.

## After Part 2598

Complete independent Cowboy and Rebar3 builds with dependencies. Run the connected full regression and uncached 1,366-file comparison on final inputs, then regenerate readiness. Keep the [recipe sample](validation/part-2598-build-rules/README.md) separate from full acceptance.

## After Part 2596

1. Compare shared process dictionary state, cyclic on-load dependency handling and concurrent requests with the pinned OTP code server. Preserve the [single-session retry and lazy selection cases](validation/part-2596-transform-loading/README.md).
2. Extend the [ASN.1 cases](validation/part-2595-otp-inputs/asn1/variants.json) with cross-directory import chains, set descriptors, repeated database reads and independent PER, UPER and JER checks.
3. Derive application-wide flags from more build rules and compare new inputs before widening the pinned Makefile reader.
4. Add independent libraries with their normal build configuration, include_lib dependencies and generated modules. Keep ordinary deterministic compilation distinct from application tests and full Windows release verification.

## Part 2594 — Check the PR 152 validation run

Check each Windows job on the updated PR head. Use [the previous failure list](validation/part-2594-pr152-admission/ci.json) to distinguish admission failures from subsequent test failures.

## After Part 2593

1. Keep [ordinary source controls](validation/part-2593-compiler-passes/novel/README.md) and [Windows release inputs](validation/part-2593-compiler-passes/corpus/inputs.json) separate. For future compiler changes select examples by the affected pass and its negative controls. Check the full release from scratch when the shared lowering or input closure changes.
2. Reproduce the remaining [managed loader limits](validation/part-2593-compiler-passes/managed/summary.json) as runtime tasks. Audit `erl_ddll` primitive availability and the six on-load environments with their real OTP dependencies before changing registration or reporting more library behavior.
3. Extend schema and transform coverage from new independently compiled inputs. Keep the reproducible [pass translator](../tools/Compiler/Erlang.CompilerPasses/README.md) aligned with the pinned sources. Separate host features and release settings from optimizer decisions.

## Previous plans

The release comparison and removal of the alternate emitter requested below were completed in [Part 2593](validation/part-2593-compiler-passes/README.md).

After Part 2592, verify the translated pass path with and without a release profile, including a source-built transform provider and negative controls. Preserve raw instruction tests separately from source compilation. Compare the same 78 paths before final uncached Windows acceptance.

Complete the remaining Part 2591 controls and the project gate. Compare the integrated release selection with the prior 65-path report. Keep the independent release pass translation and its full corpus evidence separate. [Validation](validation/part-2591-frame-repair/README.md).

Run the remaining current-head package gates for Part 2590, then apply common OTP register and control-flow analysis to the matching merl_transform forms. Check source-justified guards and operands before the final unnormalized Windows release SHA. Do not introduce per-module instruction rules. [Scoped validation](validation/part-2590-merl-transform/README.md).

Use the [ranked observations](validation/part-2589-yregs/triage.md). Trace earlier frame placement and the control blocks reached by boolean short circuits. Retain the exact controls and failure probes. [Validation](validation/part-2589-yregs/README.md).

Inspect outstanding length-prefixed integer and octet paths. [Validation](validation/part-2529-positioned-fields/README.md).

Inspect the remaining mixed choice arms and extension paths. [Validation](validation/part-2528-tagged-prefix-calls/README.md).

Inspect unproven return paths and binary match contexts. [Validation](validation/part-2527-cursor-inputs/README.md).

Propagate bitstring entry proofs across the private wrappers. [Validation](validation/part-2526-binary-prefix-fold/README.md).

Inspect checked projections and binary conversion tails in the remaining encoders. [Validation](validation/part-2525-field-sequence/README.md).

Inspect remaining nil edges from tuple and record field patterns. [Validation](validation/part-2524-producer-spines/README.md).

Propagate successful producer list proofs to complex callers. [Validation](validation/part-2523-terminal-mapper-lines/README.md).

Check the location attached to remaining error blocks before dropping their labels. [Validation](validation/part-2522-generator-exits/README.md).

Check the propagated proper-list result of the outer producer independently of the inner elements. [Validation](validation/part-2521-nested-mapper/README.md).

Inspect repeated list tests and delayed tuple reads across guard exits. [Validation](validation/part-2520-projected-list-cursors/README.md).

Inspect remaining binding proofs, including dynamically supplied lists of functions. [Validation](validation/part-2519-mapper-calls/README.md).

Inspect closed callback proofs and recursive input type propagation. [Validation](validation/part-2518-mapped-spine/README.md).

Inspect fixed size and range-checked conversion branches. [Validation](validation/part-2517-byte-arms/README.md).

Inspect unmatched binary length and fragment branches. [Validation](validation/part-2516-length-arms/README.md).

Track continuation slots and length ranges through guarded arms. [Validation](validation/part-2515-length-paths/README.md).

Inspect selector lifetimes at joins with additional constructors. [Validation](validation/part-2514-cons-arms/README.md).

Inspect remaining constructor lifetimes and branch sharing. [Validation](validation/part-2513-projected-arms/README.md).

Check stack lifetime across straight-line calls and remaining branch-dependent entry guards. [Validation](validation/part-2512-projection-captures/README.md).

Inspect remaining branch sharing and inferred entry types. [Validation](validation/part-2511-dynamic-tail-cycles/README.md).

Check integer guard facts and frame aliasing at subsequent uses. [Validation](validation/part-2510-pair-lifetimes/README.md).

Use the fresh census to prioritize frame lifetime proofs. [Validation](validation/part-2509-guard-chains/README.md).

Inspect redundant frame slots on adjacent calls. [Validation](validation/part-2508-projected-list/README.md).

Review shared projections and live record arguments. [Validation](validation/part-2507-discarded-protection/README.md).

Explore remaining stack slot order dependencies. [Validation](validation/part-2506-call-result-join/README.md).

Inspect caller facts on nested projections. [Validation](validation/part-2505-shared-fields/README.md).

Check shared record projections before nested remote calls. [Validation](validation/part-2504-keyed-field/README.md).

Check surviving caller proof and record layouts. [Validation](validation/part-2503-alternative-kills/README.md).

Inspect shared tuple reads and guard fallbacks. [Validation](validation/part-2502-branch-reader/README.md).

Examine record field projection and result inference. [Validation](validation/part-2501-lifted-bindings/README.md).

Examine common saved inputs across guarded calls. [Validation](validation/part-2500-prefix-result/README.md).

Examine register ordering at the next captured accumulator call. [Validation](validation/part-2499-nested-predicate/README.md).

Review spills created by nested tuple checks in private closures. [Validation](validation/part-2498-nested-reference/README.md).

Inspect repeated tuple proofs at recursive branch joins. [Validation](validation/part-2497-projected-prefix/README.md).

Review propagation of list results into record updates. [Validation](validation/part-2496-caught-payload/README.md).

Review record and tuple field lifetimes at remaining call boundaries. [Validation](validation/part-2495-mapped-suffix/README.md).

Inspect the remaining closure argument order and record proofs. [Validation](validation/part-2494-checked-generator/README.md).

Review long-lived input ordering across direct calls and closures. [Validation](validation/part-2493-retained-apply/README.md).

Continue with shared preparation of call and apply results. [Validation](validation/part-2492-retained-builder/README.md).

Inspect retained results used by the final effect call. [Validation](validation/part-2491-branch-effects/README.md).

Inspect remaining frame owners and checked argument preservation. [Validation](validation/part-2490-guarded-conversion/README.md).

Review result spills that survive only during argument setup. [Validation](validation/part-2489-retired-messages/README.md).

Reuse the outgoing message register when tuple construction retires the last stack input. [Validation](validation/part-2488-length-choice/README.md).

Keep the measured call result live through a guarded length comparison. [Validation](validation/part-2487-projected-calls/README.md).

Sink checked tuple projections into the outgoing register after frame allocation. [Validation](validation/part-2486-dead-spills/README.md).

Remove unused argument spills after heap scheduling. [Validation](validation/part-2485-branch-lists/README.md).

Track proper list proofs through try branches and completed length checks. [Validation](validation/part-2484-projected-reads/README.md).

Move projected generator fields directly into their frame destinations. [Validation](validation/part-2483-saved-list-tests/README.md).

Prefer an immediately available typed result on the empty-list test. [Validation](validation/part-2482-filtered-rows/README.md).

Reuse the consumed generator register on tuple filters. [Validation](validation/part-2481-joined-choices/README.md).

Preserve joined constant results directly in an owned frame. [Validation](validation/part-2480-carried-mapping/README.md).

Share repeated guard proofs before frame placement. [Validation](validation/part-2479-projected-trim/README.md).

Advance the last trim across a checked projection with a stack-free failure. [Validation](validation/part-2478-branch-results/README.md).

Coalesce non-overlapping stack values on adjacent calls and preserve argument evaluation order. [Validation](validation/part-2477-bif-products/README.md).

Track immediate BIF results through tuple and list construction without a redundant frame. [Validation](validation/part-2476-retained-list-arguments/README.md).

Share proved tag and key tests across rows with the same result. [Validation](validation/part-2475-keyed-modules/README.md).

Defer single-use tuple fields past the branch that selects a dynamic module call. [Validation](validation/part-2474-inherited-errors/README.md).

Re-rank the remaining candidate functions by their earliest common difference. [Validation](validation/part-2473-record-options/README.md).

Factor guarded option folds with shared failure and record update tails. [Validation](validation/part-2472-binary-columns/README.md).

Group fixed width binary prefixes before decoding branch suffixes. [Validation](validation/part-2471-tagged-bits/README.md).

Carry proven integer ranges into binary construction in tagged branches. [Validation](validation/part-2470-mode-scans/README.md).

Propagate binary tail and list element facts across private recursion. [Validation](validation/part-2469-projected-series/README.md).

Schedule ordered projection series and release tuple storage at the last read. [Validation](validation/part-2468-shared-key-guards/README.md).

Compare compound dictionary decisions and shared failure continuations. [Validation](validation/part-2467-terminal-fields/README.md).

Propagate bounded integer facts to the next dispatch and reuse the expression planner. [Validation](validation/part-2466-divided-ranges/README.md).

Propagate integer intervals through masking, division and remainder. [Validation](validation/part-2465-guarded-codes/README.md).

Extend caller facts to fixed-width binary extractions and masked arithmetic. [Validation](validation/part-2464-offset-argument/README.md).

Extend caller facts to bounded arithmetic and delayed field tests. [Validation](validation/part-2463-outgoing-values/README.md).

Group the remaining functions by the first divergent decision and caller facts. [Validation](validation/part-2462-branch-products/README.md).

Plan four-element record alternatives and their checked joins. [Validation](validation/part-2461-mapped-sequences/README.md).

Schedule the larger record alternatives with shared projected arguments. [Validation](validation/part-2460-projected-products/README.md).

Schedule nested constructor calls under each tag of the wide record matrix. [Validation](validation/part-2459-column-tails/README.md).

Analyze forwarded fields at shared record dispatch joins. [Validation](validation/part-2458-saved-products/README.md).

Inspect product construction and shared record tail decisions. [Validation](validation/part-2457-record-replacements/README.md).

Inspect guarded record fallback and nested record updates. [Validation](validation/part-2456-predicate-scans/README.md).

Propagate callback return facts to the recursive list consumers. [Validation](validation/part-2455-mapped-captures/README.md).

Analyze the remaining multi-call and receive branches. [Validation](validation/part-2454-projected-calls/README.md).

Inspect remaining copies and stack slots on checked effect paths. [Validation](validation/part-2453-excluded-keys/README.md).

Group repeated tagged options and prove accumulator survival through the callback. [Validation](validation/part-2452-tuple-list-omission/README.md).

Compare the next closest module and preserve any remaining chunk differences. [Validation](validation/part-2451-list-products/README.md).

Use caller proofs of nonempty proper lists to schedule tagged record construction. [Validation](validation/part-2450-arity-products/README.md).

Plan the remaining tuple arity groups after the first ordinary call. [Validation](validation/part-2449-tail-success/README.md).

Extend continuation analysis to lists of calls with a common successful result. [Validation](validation/part-2448-tagged-products/README.md).

Reduce frame demand across interleaved effect calls and tuple choices. [Validation](validation/part-2447-constructor-runs/README.md).

Inspect remaining list and tagged dispatch joins. [Validation](validation/part-2446-tuple-inputs/README.md).

Follow projected values and recursive call inputs on the remaining candidate paths. [Validation](validation/part-2445-proven-tail-guards/README.md).

Review remaining frame placement and value lifetimes across branches. [Validation](validation/part-2444-arm-constants/README.md).

Check the remaining record and list comprehension calls. [Validation](validation/part-2443-predicate-references/README.md).

Reduce constructor dispatch differences in the next cohort. [Validation](validation/part-2442-shared-columns/README.md).

Compare selector ordering and repeated projections across multi-clause functions. [Validation](validation/part-2441-apply-frames/README.md).

Measure additional eligible return shapes and branch continuations in the release queue. [Validation](validation/part-2440-rebuilt-pairs/README.md).

Prioritize return-shape proofs and redundant tuple reconstruction across list folds. [Validation](validation/part-2439-local-selector/README.md).

Rank the remaining release modules on the current compiler and keep the corpus gate open. [Validation](validation/part-2438-setup-delivery/README.md).

Check setup, publication and the live state across the final dispatch. [Validation](validation/part-2437-watched-exit/README.md).

Retain correlation fields through nested receives and discard caught callback values. [Validation](validation/part-2436-callback-replies/README.md).

Project the saved callback result after its success notification. [Validation](validation/part-2435-wrapped-options/README.md).

Share nested record projections before tail dispatch. [Validation](validation/part-2434-typed-mail/README.md).

Follow the integer record field across recursive mailbox handlers. [Validation](validation/part-2433-pending-answers/README.md).

Check shared tuple dispatch and the original failing value across a reply. [Validation](validation/part-2432-visit-counters/README.md).

Check the list traversal counter and the receive loop joins. [Validation](validation/part-2431-retained-routes/README.md).

Check protected dynamic error reports and record field receivers. [Validation](validation/part-2430-caught-groups/README.md).

Check caught callbacks and the lifetime of retained state. [Validation](validation/part-2429-dual-marker/README.md).

Check the marker lifetime for two different correlation references. [Validation](validation/part-2428-mail-columns/README.md).

Check receive markers and forwarded requests. [Validation](validation/part-2427-fold-columns/README.md).

Check accumulator shape and field lifetime across folds. [Validation](validation/part-2426-joined-columns/README.md).

Check call sequences with a shared tuple input. [Validation](validation/part-2425-guarded-callbacks/README.md).

Check guard partitioning, exception handlers and tail fun arguments. [Validation](validation/part-2424-remote-columns/README.md).

Check dynamic remote argument ordering. [Validation](validation/part-2423-singleton-alternatives/README.md).

Check shared singleton conversions in diameter_capx. [Validation](validation/part-2422-projected-order/README.md).

Order lifted functions across nested generator boundaries. [Validation](validation/part-2421-nested-envelopes/README.md).

Check overlapping event rows, guard failure and evaluation order. [Validation](validation/part-2420-guarded-record-forward/README.md).

Share the retained column choice with guarded record forwarding. [Validation](validation/part-2419-retained-columns/README.md).

Check retained tuple fields and conditional format selection. [Validation](validation/part-2418-excluded-columns/README.md).

Use the return type of a local selector to eliminate unreachable tuple arms. [Validation](validation/part-2417-finite-projection/README.md).

Check finite input domains before dropping a repeated literal test. [Validation](validation/part-2416-grouped-record-fold/README.md).

Check delayed record updates with nested pair inputs. [Validation](validation/part-2415-pair-accumulator/README.md).

Check guarded tuple selection and ordered formatting calls. [Validation](validation/part-2414-nested-lookups/README.md).

Check nested lookup continuations and shared case results. [Validation](validation/part-2413-mapped-pairs/README.md).

Rank allocations around nested report and error calls. [Validation](validation/part-2412-projected-fields/README.md).

Use the same record shape proofs when selecting the report and error paths. [Validation](validation/part-2411-record-aliases/README.md).

Rank remaining mismatches by shared allocation and lifetime requirements. [Validation](validation/part-2410-captured-difference/README.md).

Check capture order and the lifetime of call operands across list subtraction. [Validation](validation/part-2409-guarded-rows/README.md).

Sink frames into fallback branches after guarded list and tagged tuple rows. [Validation](validation/part-2408-pair-flow/README.md).

Split transient and live tuple projections before a tagged dispatch. [Validation](validation/part-2407-saved-closure/README.md).

Check closure lifetimes across a nested call with a literal seed. [Validation](validation/part-2406-nested-cells/README.md).

Check dispatch over nested cons and binary heads. [Validation](validation/part-2405-membership-projection/README.md).

Check capture placement and protected projections in the enclosing fold. [Validation](validation/part-2404-difference-dispatch/README.md).

Check list subtraction and capture order across dynamic calls. [Validation](validation/part-2403-key-append/README.md).

Check the enclosing tuple and list dispatch after generator lifting. [Validation](validation/part-2402-singleton-traversals/README.md).

Check lowering and capture order for nested list generators and singleton sources. [Validation](validation/part-2401-timed-monitor/README.md).

Check delayed monitor references and shared success exits across nested receive paths. [Validation](validation/part-2400-protected-pairs/README.md).

Check tuple dispatch across protected conversion and list report paths. [Validation](validation/part-2399-collection-dispatch/README.md).

Check tuple dispatch across protected conversion and list report paths. [Validation](validation/part-2398-tuple-append/README.md).

Trace live tuple projections through the append chain. [Validation](validation/part-2397-recursive-map-fields/README.md).

Trace the recursive closure through the map update and tuple tag dispatch. [Validation](validation/part-2396-nested-map-defaults/README.md).

Trace presence tests into default map lookups and fallback sends. [Validation](validation/part-2395-receive-map-guards/README.md).

Trace map pattern propagation through recursive closure and receive branches. [Validation](validation/part-2394-map-value-joins/README.md).

Trace the map value union through recursive updates and list construction. [Validation](validation/part-2393-nested-map-paths/README.md).

Trace argument and map field facts across the remaining logging callbacks. [Validation](validation/part-2392-recursive-mailbox/README.md).

Follow cursor, request and queue values through the recursive receive loop. [Validation](validation/part-2391-tagged-effects/README.md).

Project common fields before dispatch and move allocation below the request guards. [Validation](validation/part-2390-monitor-joins/README.md).

Trace monitor messages and failure edges through progress notifications. [Validation](validation/part-2389-guarded-cursor/README.md).

Follow selectors through completion callbacks and carry the pending request list across the branches. [Validation](validation/part-2388-counted-queue/README.md).

Use ownership and field facts before scheduling updates to counted queues. [Validation](validation/part-2387-field-proofs/README.md).

Trace monitor references through lists in private record fields. [Validation](validation/part-2386-notified-products/README.md).

Extend the proven pair continuation to callbacks between projection and the final consumer. [Validation](validation/part-2385-fallback-lifetimes/README.md).

Audit values retained across retry paths, binary concatenation and error construction. [Validation](validation/part-2384-projected-map/README.md).

Audit guarded projection from stack frames and the map default continuation. [Validation](validation/part-2383-finite-retry/README.md).

Track private return sets through recursive list dispatch. [Validation](validation/part-2382-length-continuations/README.md).

Derive finite return sets across local calls before recursive list dispatch. [Validation](validation/part-2381-disjoint-payloads/README.md).

Share nested record dispatch and preserve failure labels across tuple choices. [Validation](validation/part-2380-protected-append/README.md).

Check captured accumulator tails in protected comprehensions. [Validation](validation/part-2379-protected-sources/README.md).

Check record field lifetimes across protected continuations. [Validation](validation/part-2378-protected-calls/README.md).

Check protected calls and exception-only argument lifetimes. [Validation](validation/part-2377-projected-return/README.md).

Move the frame below early returns after BIF projections. [Validation](validation/part-2376-nested-rows/README.md).

Check generator helpers and recursive list guards. [Validation](validation/part-2375-map-watch/README.md).

Check record field guards and live fields across branch joins. [Validation](validation/part-2374-send-continuations/README.md).

Check self sends with live tail inputs and timed receives. [Validation](validation/part-2373-product-sends/README.md).

Follow tuple results through message construction and a send before the final projection. [Validation](validation/part-2372-receive-product-returns/README.md).

Check frame sharing across tuple-returning calls and the remaining selective receives. [Validation](validation/part-2371-projected-replies/README.md).

Check remaining branch allocations and live tuple projections. [Validation](validation/part-2370-measured-arguments/README.md).

Check remaining branch allocations and live tuple projections. [Validation](validation/part-2369-dominating-literals/README.md).

Check the remaining shared frame and tuple dispatch groups. [Validation](validation/part-2368-protected-resources/README.md).

Check the common catch continuations, caller input unions and resource cleanup. [Validation](validation/part-2367-indexed-conversion/README.md).

Check guarded command conversion, exception labels and shared tail calls. [Validation](validation/part-2366-reversed-pairs/README.md).

Check guarded command conversion, exception labels and shared tail calls. [Validation](validation/part-2365-prefix-columns/README.md).

Check return tags through protected calls and command decoding. [Validation](validation/part-2364-mailbox-paths/README.md).

Propagate guarded tuple results to callers and inspect port response decoding. [Validation](validation/part-2363-paired-masks/README.md).

Check list inputs and accumulator facts across tail calls. [Validation](validation/part-2362-normalized-fields/README.md).

Check recursive normalization, tuple arity proofs and integer bounds at the caller. [Validation](validation/part-2361-reply-retries/README.md).

Extend reply handling to shared retry continuations and list prefixes. [Validation](validation/part-2360-bounded-requests/README.md).

Check shared guarded record prefixes and integer bounds. [Validation](validation/part-2359-projected-binaries/README.md).

Check port cleanup, private call continuations and exception paths. [Validation](validation/part-2358-receive-accumulator/README.md).

Check writable binary seeds and receiving loops. [Validation](validation/part-2357-protected-values/README.md).

Check intermediate values surviving calls and heap reservations. [Validation](validation/part-2356-guarded-inputs/README.md).

Check guard exclusions and dynamic tail calls. [Validation](validation/part-2355-column-branches/README.md).

Check multi-generator recursion and closure ordering. [Validation](validation/part-2354-record-selector/README.md).

Check multi-generator recursion and closure ordering. [Validation](validation/part-2353-tag-returns/README.md).

Check multi-generator recursion and closure ordering. [Validation](validation/part-2352-live-projections/README.md).

Check captured tuple fields and discarded comprehension lifetimes. [Validation](validation/part-2351-cons-branches/README.md).

Check private list argument facts and nested generator scopes. [Validation](validation/part-2350-field-destinations/README.md).

Check the single-call tuple result case and nested generator scopes. [Validation](validation/part-2349-retained-tuple-arguments/README.md).

Check private list spines and projection lifetimes. [Validation](validation/part-2348-delayed-call-fields/README.md).

Check private list spines and projection lifetimes. [Validation](validation/part-2347-projected-closure-inputs/README.md).

Check Core free variable ordering and closed boolean arguments. [Validation](validation/part-2346-bitwise-result-registers/README.md).

Check call return types and remaining stack copies. [Validation](validation/part-2345-guard-entry-order/README.md).

Check source line elimination, call return types and remaining stack copies. [Validation](validation/part-2344-copied-tuple-arguments/README.md).

Check projected tuple continuations after the generated call and complex comprehension sources. [Validation](validation/part-2343-list-send-effects/README.md).

Check record tests before argument spills and repeated comparisons in the eight remaining candidates. [Validation](validation/part-2342-tuple-projection-lifetimes/README.md).

Check tuple field lifetimes across calls and frames in the eight remaining candidates. [Validation](validation/part-2341-recursive-map-inputs/README.md).

Continue with branch lifetimes and surviving call inputs across the eight remaining candidates. [Validation](validation/part-2340-frameless-guard-inputs/README.md).

Continue with frame width and delayed projections across calls in eight candidates. [Validation](validation/part-2339-independent-tail-fields/README.md).

Continue with tuple field extraction order and delayed projections across calls in eight candidates. [Validation](validation/part-2338-record-callers/README.md).

Continue with shared private record and tuple arguments in the eight remaining candidates. [Validation](validation/part-2337-selected-closures/README.md).

Continue with guarded closures and protected dispatch in the nine remaining candidates. [Validation](validation/part-2336-signed-slice-options/README.md).

Continue with guarded signed slice lengths and option dispatch in the nine remaining candidates. [Validation](validation/part-2335-slice-producers/README.md).

Continue with list cursors and slice construction in the nine remaining candidates. [Validation](validation/part-2334-writable-binary-folds/README.md).

Continue with private binary folds and list cursors in the nine remaining candidates. [Validation](validation/part-2333-protected-arguments/README.md).

Continue with argument retention on protected errors and guarded dispatch in the nine remaining candidates. [Validation](validation/part-2332-fixed-binary-generators/README.md).

Continue with binary generator lifting and bitstring append planning in the nine remaining candidates. [Validation](validation/part-2331-inline-generators/README.md).

Continue with shared branch scheduling among 9 candidates. [Validation](validation/part-2330-protected-zip-loops/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2329-protected-cursor-joins/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2328-retained-tuple-appends/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2327-partitioned-cons-rows/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2326-masked-list-cursors/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2325-tagged-list-continuations/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2324-caught-reason-selection/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2323-counted-head-selection/README.md).

Continue with megaco_binary_term_id_gen catch exits among 10 candidates. [Validation](validation/part-2322-measured-call-arguments/README.md).

Continue with megaco_binary_term_id_gen guarded list exits among 10 candidates. [Validation](validation/part-2321-forwarded-length-bounds/README.md).

Continue with megaco_binary_term_id_gen measured list exits among 10 candidates. [Validation](validation/part-2320-measured-list-offsets/README.md).

Continue with shared branch and call scheduling among 10 candidates. [Validation](validation/part-2319-eager-predicate-loops/README.md).

Continue with pubkey_ocsp list traversal among 11 candidates. [Validation](validation/part-2318-tuple-list-dispatch/README.md).

Continue with pubkey_ocsp list traversal and tuple selection among 11 candidates. [Validation](validation/part-2317-nested-maybe-results/README.md).

Continue with pubkey_ocsp nested records among 11 candidates. [Validation](validation/part-2316-maybe-list-continuations/README.md).

Continue with pubkey_ocsp tuple dispatch among 11 candidates. [Validation](validation/part-2315-sibling-closure-lists/README.md).

Continue with pubkey_ocsp tuple dispatch among 11 candidates. [Validation](validation/part-2314-delayed-record-reads/README.md).

Continue with pubkey_ocsp tuple dispatch among 11 candidates. [Validation](validation/part-2313-closed-guard-directions/README.md).

Continue with pubkey_ocsp tuple dispatch among 11 candidates. [Validation](validation/part-2312-literal-record-fields/README.md).

Continue with shared branch and call scheduling among 11 candidates. [Validation](validation/part-2311-record-stack-joins/README.md).

Continue with ttb_et record stack updates among 12 candidates. [Validation](validation/part-2310-record-callback-dispatch/README.md).

Continue with ttb_et record dispatch among 12 candidates. [Validation](validation/part-2309-captured-receive-tails/README.md).

Continue with ttb_et call scheduling among 12 candidates. [Validation](validation/part-2308-projected-record-pairs/README.md).

Continue with ttb_et call scheduling among 12 candidates. [Validation](validation/part-2307-nested-tagged-alternatives/README.md).

Continue with ttb_et call scheduling among 12 candidates. [Validation](validation/part-2306-tuple-result-flow/README.md).

Continue with ttb_et call scheduling among 12 candidates. [Validation](validation/part-2305-trimmed-arguments/README.md).

Continue with ttb_et call scheduling among 12 candidates. [Validation](validation/part-2304-tuple-field-lists/README.md).

Continue with shared branch and call scheduling among 12 candidates. [Validation](validation/part-2303-guarded-state-traversal/README.md).

Continue with sys_core_alias state dispatch among 13 candidates. [Validation](validation/part-2302-reported-callbacks/README.md).

Continue with sys_core_alias protected rethrows and state dispatch among 13 candidates. [Validation](validation/part-2301-depth-walk/README.md).

Continue with sys_core_alias pre/2, def/1 and ntk_1/4 among 13 candidates. [Validation](validation/part-2300-nested-state-fallback/README.md).

Continue with sys_core_alias nested alias states and protected continuations among 13 candidates. [Validation](validation/part-2299-recursive-record-visitors/README.md).

Continue with sys_core_alias recursive pattern key walks and protected continuations among 13 candidates. [Validation](validation/part-2298-record-map-lifetimes/README.md).

Continue with sys_core_alias shared map lookup paths and record field lifetimes among 13 candidates. [Validation](validation/part-2297-fold-remainder/README.md).

Continue with sys_core_alias mapfold and projected accumulators among 13 candidates. [Validation](validation/part-2296-map-fold-edges/README.md).

Continue with sys_core_alias state propagation and callbacks among 13 candidates. [Validation](validation/part-2295-record-products/README.md).

Continue with sys_core_alias record result projections among 13 candidates. [Validation](validation/part-2294-take-edges/README.md).

Continue with closed result choices and record projections in sys_core_alias among 13 candidates. [Validation](validation/part-2293-release-inlining/README.md).

Continue with automatic inlining in sys_core_alias among 13 candidates. [Validation](validation/part-2292-joined-projections/README.md).

Continue with edoc_macros record state and result joins among 14 candidates. [Validation](validation/part-2291-callback-tables/README.md).

Continue with edoc_macros closure construction and error selection among 14 candidates. [Validation](validation/part-2290-tagged-streams/README.md).

Continue with edoc_macros guarded list and record transformations among 14 candidates. [Validation](validation/part-2289-retained-call-arguments/README.md).

Continue with edoc_macros caught macros and list construction among 14 candidates. [Validation](validation/part-2288-nested-character-scans/README.md).

Continue with edoc_macros cursor content and macro expansion among 14 candidates. [Validation](validation/part-2287-guarded-character-scans/README.md).

Continue with edoc_macros and sys_core_alias among 14 candidates. [Validation](validation/part-2286-state-dispatch/README.md).

Continue with ct_gen_conn handle_info/2 and handle_call/3 among 15 candidates. [Validation](validation/part-2285-protected-record-updates/README.md).

Continue with ct_gen_conn protected initialization, handle_info/2 and handle_call/3 among 15 candidates. [Validation](validation/part-2284-guarded-replies/README.md).

Continue with ct_gen_conn guarded result dispatch and callback updates among 15 candidates. [Validation](validation/part-2283-record-exits/README.md).

Continue with ct_gen_conn delayed record callback fields among 15 candidates. [Validation](validation/part-2282-protected-choices/README.md).

Continue with ct_gen_conn protected call paths among 15 candidates. [Validation](validation/part-2281-signal-choices/README.md).

Continue with ct_gen_conn forwarded monitor references and typed comparisons among 15 candidates. [Validation](validation/part-2280-monitored-return/README.md).

Continue with ct_gen_conn monitor and reply flows among 15 candidates. [Validation](validation/part-2279-option-rows/README.md).

Continue with ct_gen_conn record updates and guard folding among 15 candidates. [Validation](validation/part-2278-tagged-effects/README.md).

Continue with diameter_dist tagged callback branches among 16 candidates. [Validation](validation/part-2277-counted-tails/README.md).

Continue with diameter_dist counted tails and binary scanning among 16 candidates. [Validation](validation/part-2276-checked-carriers/README.md).

Continue with diameter_dist routing and binary splitting among 16 candidates. [Validation](validation/part-2275-delayed-input-products/README.md).

Continue with diameter_dist routing and binary splitting among 16 candidates. [Validation](validation/part-2274-list-apply-alternatives/README.md).

Continue with diameter_dist dispatch and routing among 16 candidates. [Validation](validation/part-2273-captured-reductions/README.md).

Continue with the next release candidates including diameter_dist and ct_gen_conn. [Validation](validation/part-2272-variant-continuations/README.md).

Continue with independent command arms and protected record calls among 17 candidates. [Validation](validation/part-2271-receive-route-columns/README.md).

Continue with receive selection and independent command arms among 17 candidates. [Validation](validation/part-2270-protected-tail-entry/README.md).

Continue with conditional registration, exception edges and receive continuations among 17 candidates. [Validation](validation/part-2269-spawn-wait-lifetimes/README.md).

Continue with closure captures, sends and receive continuations among 17 candidates. [Validation](validation/part-2268-record-use-order/README.md).

Continue with branch frames, process messages and guarded calls among 17 candidates. [Validation](validation/part-2267-nested-variant-rows/README.md).

Continue with nested tuple selection and checked record updates among 17 candidates. [Validation](validation/part-2266-guarded-effect-joins/README.md).

Continue with discarded effects and shared continuations among 17 candidates. [Validation](validation/part-2265-receive-columns/README.md).

Continue with selective receive and timeout paths among 17 candidates. [Validation](validation/part-2264-projected-pair-exits/README.md).

Continue with projected pair results and case failures on branching paths among 17 candidates. [Validation](validation/part-2263-list-column-lifetimes/README.md).

Continue with list matching and tagged call results on branching paths among 17 candidates. [Validation](validation/part-2262-shared-record-continuations/README.md).

Continue with record access and queue updates on branching paths among 17 candidates. [Validation](validation/part-2261-tagged-field-updates/README.md).

Continue with shared record validation and tuple selection in 17 candidates. [Validation](validation/part-2260-retained-tuple-roots/README.md).

Continue on 17 candidates with post-call values and linear constructor frame roots. [Validation](validation/part-2259-saved-constructor-inputs/README.md).

Continue on 17 candidates with call argument order, safe BIF lines and the live slots used for constructors. [Validation](validation/part-2258-terminal-lookups/README.md).

Continue the 17 different candidates with shared list, guard and frame passes. Retain all 833 matches as controls for the broader gate. [Validation](validation/part-2257-offset-scans/README.md).

Continue with the remaining 18 candidates with binary splitting and continuation effects. [Validation](validation/part-2256-callback-options/README.md).

Continue with the remaining 18 candidates with binary splitting and callback options. [Validation](validation/part-2255-continuation-rows/README.md).

Continue with the remaining 18 candidates with record access and continuation state. [Validation](validation/part-2254-guarded-streams/README.md).

Continue the 18 different candidates with common guarded list scans and callback frames. Retain all 832 matches as controls for the broader gate. [Validation](validation/part-2253-correlated-dispatch/README.md).

Continue with the remaining 19 candidates with callback and record state transitions. [Validation](validation/part-2252-counted-transfers/README.md).

Continue with the remaining 19 candidates with timer and callback control flow. [Validation](validation/part-2251-deferred-transfers/README.md).

Continue with the remaining 19 candidates with closure ordering and remaining queue control flow. [Validation](validation/part-2250-closed-result-edges/README.md).

Continue with the remaining 19 candidates with propagation of local tagged return types. [Validation](validation/part-2249-binary-state-choices/README.md).

Continue with the remaining 20 candidates with record selection and nested binary alternatives. [Validation](validation/part-2248-shared-state-writes/README.md).

Continue with the remaining 20 candidates with nested map selection and record state transitions. [Validation](validation/part-2247-protected-effects/README.md).

Continue with the remaining 20 candidates and protected logging effects and remaining record state transitions. [Validation](validation/part-2246-variant-map-transfers/README.md).

Continue with the remaining 20 candidates and guarded record results feeding nested map updates. [Validation](validation/part-2245-nested-map-transfers/README.md).

Continue with the remaining 20 candidates and protected call argument lifetimes and nested map continuations. [Validation](validation/part-2244-private-bindings/README.md).

Continue with the remaining 20 candidates and remaining multibranch call and map continuations. [Validation](validation/part-2243-shared-prefix/README.md).

Continue with the remaining 20 candidates and common prefixes of alternative binary patterns. [Validation](validation/part-2242-dynamic-suffix/README.md).

Continue with the remaining 20 candidates and shared binary match contexts. [Validation](validation/part-2241-measured-list-folds/README.md).

Continue with the remaining 20 candidates and live tuple fields in loop continuations. [Validation](validation/part-2240-map-continuations/README.md).

Continue with the remaining 20 candidates and binary construction from record fields. [Validation](validation/part-2239-clamped-sizes/README.md).

Continue with the remaining 20 candidates and size arithmetic after proven binary guards. [Validation](validation/part-2238-guarded-sizes/README.md).

Continue from the remaining 20 candidates and the separately ranked corpus residuals. Refresh broader controls before the final connected gate. [Validation](validation/part-2237-measured-products/README.md).

Continue with the measured aggregate returned by a checked list fold. [Validation](validation/part-2236-caught-list-folds/README.md).

Continue with recursive accumulator types across protected dynamic calls. [Validation](validation/part-2235-guarded-record-alternatives/README.md).

Continue with recursive accumulator types across protected dynamic calls. [Validation](validation/part-2234-forwarded-record-updates/README.md).

Continue with record proofs through recursive forwarding and checked field replacement. [Validation](validation/part-2233-numbered-list-branches/README.md).

Extend the catch result lifetime analysis to recursive list consumption with checked record inputs and nonreturning alternatives. [Validation](validation/part-2232-caught-pairs/README.md).

Continue on 21 candidates with common guarded case continuations across protected calls. [Validation](validation/part-2231-tagged-transfers/README.md).

Continue on 21 candidates with live fields across protected dispatch and shared tuple-result tests. [Validation](validation/part-2230-record-carriers/README.md).

Continue on 21 candidates with projected fields before protected calls and record reconstruction. [Validation](validation/part-2229-outgoing-tuples/README.md).

Check nested tuple construction in outgoing argument registers on the 21 remaining candidates. [Validation](validation/part-2228-live-entry-copies/README.md).

Continue on 21 candidates with entry register copies and call continuations. [Validation](validation/part-2227-partitioned-replies/README.md).

Continue on 22 candidates with guarded dispatch and shared reply continuations. [Validation](validation/part-2226-protected-record-folds/README.md).

Continue on 22 candidates with try-after cleanup and shared guarded dispatch. [Validation](validation/part-2225-projected-callbacks/README.md).

Continue on 22 candidates with nested tuple construction, guarded callbacks and exception paths. [Validation](validation/part-2224-cons-send-inputs/README.md).

Continue on 22 candidates, starting with cons extraction, captured atom types and guarded tuple dispatch. [Validation](validation/part-2223-comparison-effects/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2222-record-transfers/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2221-short-lived-call-results/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2220-captured-pair-facts/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2219-stack-call-scheduling/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2218-record-map-folds/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2217-record-fold-branches/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2216-tail-copy-cycles/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2215-captured-filter-frames/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2214-nested-map-generators/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2213-entry-closure-arguments/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2212-last-stack-argument/README.md).

Continue on 22 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2211-pair-case-continuations/README.md).

Continue on 23 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2210-private-state-scans/README.md).

Continue on 23 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2209-projected-tail-calls/README.md).

Continue on 23 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2208-ordered-scan-guards/README.md).

Continue on the remaining 23 candidates with shared branches and recursive cursors, then revisit the wider census. [Validation](validation/part-2207-masked-input-ranges/README.md).

Continue with private input intervals and shared failure edges on 23 candidates. Retain the 802 controls for the connected check. [Validation](validation/part-2206-dynamic-segments/README.md).

Continue on 24 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2205-closed-scalar-domains/README.md).

Continue on 24 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2204-fixed-codec-positions/README.md).

Continue on 24 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2203-checked-product-dispatch/README.md).

Continue on 25 candidates with guarded dispatch, failure continuations and captured arguments. Retain previous controls for the connected regression and full release comparison. [Validation](validation/part-2202-guarded-type-proofs/README.md).

Continue with the remaining 25 candidates, especially guard selection and frame placement. Keep the 802 prior matches as controls. Run the connected regression and a fresh 1,366-file comparison before acceptance. [Validation](validation/part-2201-checked-list-producers/README.md).

Continue on 26 candidates starting with list producers and dependent record projections. Preserve 802 controls. The connected regression and fresh 1,366-path acceptance remain pending. [Validation](validation/part-2200-record-guard-forwarding/README.md).

Continue on the 27 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2199-protected-callback-selection/README.md).

Continue on the 28 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2198-selected-call-lifetimes/README.md).

Continue on the 29 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2197-guarded-effect-ranges/README.md).

Continue on the 30 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2196-list-entry-lifetimes/README.md).

Continue on the 31 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2195-filtered-call-frames/README.md).

Continue on the 32 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2194-checked-list-producers/README.md).

Continue on the 33 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2193-protected-receive-edges/README.md).

Continue on the 34 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2192-keyed-list-guards/README.md).

Continue on the 35 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2191-cons-arity-dispatch/README.md).

Continue with the 36 candidates and 12 related residuals. Keep the matching controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2190-residual-closure-names/README.md).

Continue with the 36 candidates and 12 related residuals. Keep the matching controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2189-protected-entry-values/README.md).

Continue on the 36 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2188-guarded-application-calls/README.md).

Continue on the 37 residual candidates, starting with shared guards and frame placement. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2187-checked-pair-projections/README.md).

Continue on the 38 residual candidates, starting with register assignment, tuple proofs and shared branch continuations. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2186-independent-call-inputs/README.md).

Continue on the 38 residual candidates, starting with the remaining two atom-result branches, register assignment and type proofs. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2185-redundant-branches/README.md).

Continue on the 38 residual candidates, starting with shared predicate and register differences. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2184-tagged-call-columns/README.md).

Continue on the 39 residual candidates, starting with repeated guard and frame differences. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2183-guarded-service-calls/README.md).

Continue on the 40 residual candidates, starting with checked service option paths. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2182-stateful-callbacks/README.md).

Continue on the 41 residual candidates, starting with callback-driven stream iteration. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2181-checked-continuations/README.md).

Continue on the 42 residual candidates, starting with nested handlers and record projections. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2180-cleanup-intervals/README.md).

Continue on the 43 residual candidates, starting with the two independent operand differences, exception cleanup and chunk iteration. Keep earlier whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2179-guarded-arguments/README.md).

Continue on the 44 residual candidates, starting with checked call and tuple arguments. Keep the 806 whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2178-record-closures/README.md).

Continue on the 45 residual candidates, starting with anonymous functions inside record lists. Keep the 805 whole-file matches as controls. The connected gate and fresh 1,366-file comparison remain pending. [Validation](validation/part-2177-length-fields/README.md).

Continue from the 46 remaining members of the 48-path selection. Use the ranked instruction groups and check the 516 paths outside this package. Complete the connected gate and uncached 1,366-file comparison before acceptance. [Validation](validation/part-2176-map-mailbox/README.md).

Continue on the remaining 564 open paths from the earlier census, starting with the re-ranked 48 older gaps. Keep all 802 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2175-record-transformations/README.md).

Continue on the remaining 567 unmeasured paths from the earlier census, starting with the Megaco binary transformers. Keep all 799 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2174-ber-record-columns/README.md).

Continue on the remaining 570 unmeasured paths from the earlier census, starting with the Megaco BER codecs. Keep all 796 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2173-typed-literal-cases/README.md).

Continue with typed dispatch and nested selections in the three binary name resolvers, then work through the remaining families in the earlier census. Keep the 793 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2172-forwarded-columns/README.md).

Continue on the remaining 585 unmeasured paths from the earlier census, including erl_parse, snmpc_mib_gram and the release transform for merl_transform. Keep all 781 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2171-column-guards/README.md).

Continue with shared argument binding, record updates and checked calls in the 5 parser residuals. Retain the 778 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2170-inline-reductions/README.md).

Continue with nested inline targets and constructor projections in the 10 parser residuals. Retain the 773 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2169-parser-stacks/README.md).

Continue with shared generator and reduction logic in parser modules and the 28 local residuals. Retain the 769 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2168-partition-folds/README.md).

Continue with shared list and option folds in make and ct_make and the 30 local residuals. Retain the 767 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2167-state-columns/README.md).

Continue with shared state callbacks in TLS and DTLS and the 30 local residuals. Retain the 763 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2166-ber-cursors/README.md).

Continue with shared binary cursor loops in generated ASN.1 code and the 30 local residuals. Retain the 760 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2165-guard-prefixes/README.md).

Continue with shared guard prefixes and protected calls and the 30 local residuals. Retain the 753 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2164-terminal-projections/README.md).

Continue with terminal calls and retained projections and the 30 local residuals. Retain the 747 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2163-overload-guards/README.md).

Continue with generated wx overloads and the 30 local residuals. Retain the 743 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2162-singleton-columns/README.md).

Use the Part 2161 residuals for the 30 different files. Extend singleton record columns, common selectors and dynamic map tails from the separate compiler census. Retain the 739 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2161-guarded-scans/README.md).

Use the Part 2160 residuals to extend scanner cursors, guarded startup and nested record states on the 33 different files. Retain the 736 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2160-projected-lists/README.md).

Use the Part 2159 residuals to extend deferred list construction, subscription maps and projected formatting on the 36 different files. Also address the three historical register differences and measure the remaining 597 release paths. Retain the 195 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2159-checked-servers/README.md).

Use the Part 2158 residuals to extend protected server calls, state projections and option handling on the 39 different files. Retain the 192 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2158-paired-scanners/README.md).

Use the Part 2157 residuals to extend protected parser loops and shared list dispatch on the 41 different files. Retain the 190 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2157-guarded-map-folds/README.md).

Use the Part 2156 residuals to extend checked record dispatch, linked callbacks and recursive guard propagation on the 44 different files. Retain the 187 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2156-map-continuations/README.md).

Use the Part 2155 residuals to extend checked map projections, callback frames and record updates on the 47 different files. Retain the 184 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2155-guarded-projections/README.md).

Use the Part 2154 residuals to extend branch joins, closed result projections and list recursion on the 51 different files. Retain the 180 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2154-closure-generators/README.md).

Use the Part 2153 residuals to extend closure argument ordering, tuple generators and branch joins on the 55 different files. Retain the 176 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2153-record-matrices/README.md).

Use the Part 2152 residuals to extend record dispatch, joined cases and projection liveness on the 61 different files. Retain the 170 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2152-ordered-projections/README.md).

Use the Part 2151 residuals to extend record dispatch, joined cases and projection liveness on the 68 different files. Retain the 163 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2151-checked-dispatch/README.md).

Use the Part 2150 residuals to extend guard dispatch, frame placement and lifetime analysis on the 76 different files. Retain the 155 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2150-checked-receivers/README.md).

Use the Part 2149 residuals to extend shared guard dispatch, frame placement and lifetime analysis on the 84 different files. Retain the 147 matches as controls. The final connected gate and complete fresh release comparison are pending. [Validation](validation/part-2149-prefix-guards/README.md).

Start from the Part 2148 scout ranking of 96 paths. Group guard selection, failure labels and frame lifetimes. Keep the 135 matching paths as controls. Run the complete connected gate on the finished package and fresh release comparison for acceptance. [Validation](validation/part-2148-callback-streams/README.md).

Use the Part 2147 ranking for the 8 residual paths, beginning with the remaining closure bodies, nested generators and guard matrices. Preserve 127 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2147-closure-rows/README.md).

Use the Part 2146 ranking for the 15 residual paths, beginning with the remaining guard matrices, anonymous functions and frame allocation. Preserve 120 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2146-guarded-cursors/README.md).

Use the Part 2145 ranking for the 22 residual paths, beginning with the remaining list cursors, guard matrices and callback lifetimes. Preserve 113 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2145-protected-inputs/README.md).

Use the Part 2144 ranking for the 29 residual paths, beginning with record guards and binary update branches. Preserve 106 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2144-protected-folds/README.md).

Use the Part 2143 ranking for the 37 residual paths, beginning with tuple folds, captured builders and protected effects. Preserve 98 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2143-predicate-closures/README.md).

Use the Part 2142 ranking for the 47 residual paths, beginning with closure inlining and predicate projections in core_lib. Preserve 88 controls. Run the connected gate on the finished package and the uncached release comparison for acceptance. [Validation](validation/part-2142-guard-branches/README.md).

Use the Part 2141 ranking for the remaining 59 diagnostic files. Preserve the 76 confirmed controls and run the connected regression and uncached release comparison at the final gate. [Validation](validation/part-2141-core-guards/README.md).

Use the Part 2140 groups and manifests to close shared generator, guard and frame decisions across the next 72 paths. Preserve the 63 confirmed files. Run full validation and all 1,366 uncached comparisons at the final gate. [Validation](validation/part-2140-list-cursors/README.md).

Finish the list generators in ct_proper_ext, the tuple prefixes in xref_scanner and the state transitions in dbg_wx_winman, erts_literal_area_collector and snmp_shadow_table. Preserve 58 matches. [Validation](validation/part-2139-typed-loops/README.md).

Continue 16 scout files with fold results, tuple and list prefix decisions and conditional formatting calls. Preserve 47 matches. [Validation](validation/part-2138-tuple-matrix/README.md).

Continue 26 scout files with release inlining, tuple decisions and closed map transitions. Keep 37 matches. [Validation](validation/part-2137-captured-callbacks/README.md).

Continue 33 scout files with captured callback arguments, failure edges and nested call scheduling. Keep 30 matches. [Validation](validation/part-2136-byte-matrix/README.md).

Continue 37 open scout files with shared binary positions, record guards and receive loops. Keep 26 exact controls. [Validation](validation/part-2135-nested-selection/README.md).

Continue the 39 open paths with nested tuple selection, list construction and formatting calls. Keep 24 exact controls. [Validation](validation/part-2134-numeric-state/README.md).

Continue the 41 open scout paths with chained float operations, tuple state and receive markers. Keep all 22 matching controls. [Validation](validation/part-2133-binary-ranges/README.md).

Continue with arithmetic, call resolution and binary match ranges across the 42 remaining scout images. Keep 21 whole-file controls. [Validation](validation/part-2132-record-projections/README.md).

Work through the 44 remaining scout files by shared record tests, frame placement and guarded projections. Preserve all 19 exact images as controls. The two remaining ct_hooks_lock functions involve shared record and list patterns. [Validation](validation/part-2131-closed-callbacks/README.md).

Investigate the 46 remaining scout differences, starting with shared frame width, heap and placement proofs. Keep the 17 exact paths as controls and reserve the full run for release acceptance. [Validation](validation/part-2130-projection-lifetimes/README.md).

Prioritize the 48-file direct scout by common frame placement, projection and map-entry proofs. Keep the twelve exact images as controls. [Validation](validation/part-2129-connected-windows-gate/README.md).

Run the local connected regression on the frozen compiler and prioritize the remaining release corpus by shared causes. [Validation](validation/part-2128-source-range-folds/README.md).

Finish sys_messages, then run the connected local regression and refresh acceptance evidence. [Validation](validation/part-2127-checked-header-folds/README.md).

Finish httpd_script_env and sys_messages with a fresh file check after each group. [Validation](validation/part-2126-message-dispatch/README.md).

Continue with diameter_etcp message dispatch and delayed argument construction, then httpd_script_env and sys_messages. [Validation](validation/part-2125-guarded-service-calls/README.md).

Continue with os_mon call lifetimes, guarded dispatch and list construction. [Validation](validation/part-2124-local-result-domains/README.md).

Propagate closed atom results and atom-or-list results through local selectors. Recheck net_adm and the same cohort. [Validation](validation/part-2123-closed-list-domains/README.md).

Trace finite list element domains through local calls, check unreachable tag alternatives and recompare the same twelve files. [Validation](validation/part-2122-utilization-joins/README.md).

Reduce remaining scheduler utilization joins and closure frames. Recompare the twelve images and the three controls after emission changes. [Validation](validation/part-2121-checked-call-results/README.md).

Part 2120 leaves 67 differing functions plus two extras. Continue with shared result types and list branches. [Validation](validation/part-2120-delayed-record-fields/README.md).

Part 2119 leaves 68 differing functions and two extras. Continue with deferred field reads across nested record updates. [Validation](validation/part-2119-shared-tuple-branches/README.md).

Part 2118 leaves handle_call/3, handle_cast/2, do_get_gen/3 and pull_in_deps/2 in asn1ct_func. Share nested tuple tests before assigning branch-local frames. [Validation](validation/part-2118-short-lived-operands/README.md).

Part 2117 leaves 77 differing functions. Prioritize excess call frames and checked tuple projections. [Validation](validation/part-2117-recursive-call-lifetimes/README.md).

Resolve projection and argument order in the four remaining cprof functions. Use the updated list of 81 differing and two extra functions for the cohort. [Validation](validation/part-2116-mapped-field-proofs/README.md).

Track proven tuple shapes and captured integer types through recursive helpers, then reconcile the remaining branch frames and operand order. [Validation](validation/part-2115-cons-element-proofs/README.md).

Use the function difference table to prioritize checked projections, generator proofs and frame slot ordering. Retain both counter states in the cprof checks. [Validation](validation/part-2114-sibling-generators/README.md).

Reconcile entry slot ordering and subsequent trims in net_adm and establish element types before removing generator checks. [Validation](validation/part-2113-aliased-entry-lists/README.md).

Resolve the remaining five projection and allocation differences in diameter_etcp, httpd_script_env and log_mf_h. [Validation](validation/part-2112-projected-tail-frames/README.md).

Prioritize projection placement around allocations in diameter_etcp, httpd_script_env and log_mf_h. Preserve the new call_gen/4 construction order. [Validation](validation/part-2111-safe-list-heads/README.md).

Resolve the remaining projection and allocation order in scheduler utilization/2 and the six excess allocate widths. Check complete images and retain the two matched closure schedules. [Validation](validation/part-2110-closure-argument-lifetimes/README.md).

Schedule the eight remaining excess allocate frames by common CFG and liveness conditions. Resolve the remaining ASN.1 call_gen/4 frame and Type metadata. Recheck the three exact controls and twelve full images. [Validation](validation/part-2109-owned-heap-trim/README.md).

Resolve the remaining Code schedules in xmerl build_dom/2 and compare the whole image, including FunT and Attr. Retain the exact Type chunk as a control. [Validation](validation/part-2108-atom-through-projection/README.md).

Keep checked tuple carriers across the early calls in xmerl build_dom/2, then schedule the remaining projections, joins and Y slots. The opcode ranking and per-function backlog cover all eleven differing modules. [Validation](validation/part-2107-keyfind-continuation/README.md).

Apply instruction and type analysis to log_mf_h put_int16/1 and finish file_open/2 and write_index_file/2 frame placement. Retain inc/2 and read_index_file/1 as exact instruction controls. [Validation](validation/part-2106-guarded-arithmetic-return/README.md).

Retain the preceding call result in X through the timeout arithmetic and relocate the tuple-arm checks before allocation. The log_mf_h read_index_file/1 instructions agree, while six other functions still have instruction differences. [Validation](validation/part-2105-delay-timeout-register/README.md).

Keep the timeout expression in X registers across the receive retry and finish the tuple entry dispatch before that arm allocates. Use separate branch liveness for utilization/2 and the fold callback. [Validation](validation/part-2104-disjoint-guard-chain/README.md).

Use dominance and liveness to place independent frames for the integer and tuple entries of scheduler utilization/1 and the equal-tag and conversion arms of utilization/2. Keep the callback and numeric guard controls. [Validation](validation/part-2103-numeric-guard-dominance/README.md).

Compare scheduler utilization/1 and utilization/2 frame scheduling, the utilization callback and the missing sched_tag/1 type descriptor. Keep the percent/1 and sample callback instruction controls. [Validation](validation/part-2102-closed-float-input/README.md).

Compare entry homes for the two checked utilization callback inputs and move its pure constructor after the final call. Keep the exact sample callback control. [Validation](validation/part-2101-retained-callback-field/README.md).

Close utilization entry frames, callback projection order and private float input facts. Carry the exact scheduler helper and accumulator as instruction controls. [Validation](validation/part-2100-checked-tuple-leaf/README.md).

Audit scheduler accumulator and callback projections, utilization entry frames and float input facts. Preserve the exact zip helper and whole-file EUnit control. [Validation](validation/part-2099-zipped-row-frame/README.md).

Close the zipped recursive frame and tuple allocation order. Audit the private input facts for scheduler percent/1 before changing its multiplication path. [Validation](validation/part-2098-frameless-division-closure/README.md).

Schedule zipped row arithmetic before the recursive frame and defer tuple allocation until after the recursive call. Keep the existing skip and error checks. [Validation](validation/part-2097-tuple-list-zip/README.md).

Compare zipped generator admission and helper ordering for scheduler and cprof. Resolve the parent dispatch and helper frame placement for asn1ct_func. [Validation](validation/part-2096-discarded-tuple-effects/README.md).

Follow the eleven-image work list, starting with discarded tuple-generator and zipped comprehension helper lowering. Close the host_file/0 direct result join and retain the exact EUnit and Xmerl namespace-arm controls. [Validation](validation/part-2095-matched-list-case-frame/README.md).

Close the start-element projection lifetimes and the end-element nested update forms in build_dom/2. Preserve the exact namespace arm, EUnit and parse_attributes/6 controls. [Validation](validation/part-2094-direct-checked-record-call/README.md).

Close build_dom/2, starting with the checked event and state projections, the start-element counter join, and the end-element record update continuation. Carry forward EUnit and parse_attributes/6 as controls. [Validation](validation/part-2092-direct-deferred-tuple-accumulator/README.md).

Carry forward EUnit as an exact control. Audit the remaining xmerl_sax_old_dom build_dom/2 and parse_attributes/6 bodies for shared checked record projections and list accumulator lifetimes, then extend the measured group by affected dependencies. [Validation](validation/part-2091-direct-eunit-release/README.md).

Continue with EUnit constructor lifetime in listeners/1 and post-try call projections in all_options/1. Then compare the complete module, including the dependent submit/3 closure digest. Check Runtime Terms on the current hosted head after the earlier ETS timeout. [Validation](validation/part-2090-direct-shared-tagged-receive/README.md).

Continue with EUnit constructor lifetime in listeners/1, the guarded mailbox loop, and the post-try call projections in all_options/1. Recompute the dependent submit/3 closure uniq after matching the complete emitted module. [Validation](validation/part-2089-direct-guarded-cons-recursion/README.md).

Run the required project gates on the published head and continue the twelve-file comparison. EUnit has five remaining instruction bodies, including four control-flow or constructor bodies and a dependent closure uniq. The xmerl build_dom/2 and parse_attributes/6 bodies need record-projection placement and frame lifetime work. [Validation](validation/part-2088-direct-frame-regressions/README.md).

Restore the five Windows compiler checks first seen failing in Part 2081 and the adjacent-record rejection first seen failing in Part 2083. Then continue with the EUnit listeners, guarded mailbox loop, option constructors and closure digest. Run the same twelve byte comparisons and exact controls. [Validation](validation/part-2087-direct-checked-receive-call/README.md).

The remaining EUnit bodies are submit/3, listeners/1, start_listeners/1, event_logger/1, event_logger_loop/2 and all_options/1. Separate constructor liveness and closure ordering from guarded receive layout and try cleanup while keeping the checked-cons proof. [Validation](validation/part-2086-direct-checked-cons-effects/README.md).

EUnit still needs fresh monitor marker placement and construction and frame scheduling for eight differing bodies. Derive scan marker ownership from the freshly returned monitor reference and keep the now-matching test/3 and test_run/2 bodies as controls. [Validation](validation/part-2085-direct-ordered-receives/README.md).

Use the updated twelve-module differences to batch source-level liveness and field scheduling. The earliest remaining xmerl_sax_old_dom blockers are projections across calls in parse_attributes/6 and multi-arm record updates in build_dom/2. [Validation](validation/part-2084-direct-tagged-call-cases/README.md).

For xmerl_sax_old_dom, compare the remaining build_dom/2 and parse_attributes/6 blocks before and after OTP projection sinking, Y allocation and type propagation. Retain the accepted cons order and tagged tuple reuse while closing the remaining whole-file differences. [Validation](validation/part-2083-direct-constructor-order/README.md).

Use the remaining log_mf_h:write_index_file/2 and other listed instruction differences to close the residual code and metadata gaps. Preserve the normalized read_index_file/1 proof in the selected cohort. [Validation](validation/part-2082-closed-catch-list-joins/README.md).

Use the Part 2081 instruction deltas to tackle the remaining projection and trim after log_mf_h:read_index_file/1 joins. Retain the new native guard and handler evidence while extending support to trimmed and receive frame epochs. [Validation](validation/part-2081-complex-branch-frames/README.md).

Continue with guarded and shared continuations after the validated dense-projection correction. Use the ranked Part 2079 data and preserve the final Part 2080 direct cohort. [Validation](validation/part-2080-dense-branch-projections/README.md).

Extend the shared frame and Y allocation from checked call decision trees to guarded and joined continuations. Use os_mon:get_env/2 and log_mf_h:read_index_file/1 to separate nested dynamic calls and exceptional paths after selection. [Validation](validation/part-2079-direct-branch-frames/README.md).

Extend the checked projection model to structured multi-block arms using the pinned sink and flow analysis. The active source-pass comparison has 66 Equal, 1 Unsupported and 1299 pending. Preserve the xmerl_xsd documentation host failure for its own correction. [Validation](validation/part-2078-direct-shared-tuple-frames/README.md).

Continue the uncached five-lane comparison and isolate any new differing source image before changing inputs. Use the 623-path historical worklist and the direct frame diagnosis for focused coverage. [Validation](validation/part-2077-historical-source-witnesses/README.md).

Use the direct emitter witnesses to connect checked projections to frame placement and Y-register lifetimes. Continue the independent uncached source-pass release run on its frozen assemblies. [Validation](validation/part-2076-binding-cost-and-direct-frame-diagnosis/README.md).

Continue the five-way uncached acceptance on the indexed ETS assemblies. The verified physical snapshot covers 47 of 1,366 paths. Use the updated 637-path historical worklist to select independent diagnostic comparisons. [Validation](validation/part-2075-release-corpus-47/README.md).

Verify the final PR 144 head after the dispatch rollback test correction. Continue the independent release comparison from its persisted results. [Validation](validation/part-2074-pr144-dispatch-rollback/README.md).

Verify the exact PR 144 head on GitHub after the Monitor645 checkout correction. Track the independent uncached release comparison from its persisted results. [Validation](validation/part-2073-pr144-windows-source-admission/README.md).

Inspect the required GitHub checks for the repaired PR 144 head and retain results from the exact build. The independent uncached release comparison continues. [Validation](validation/part-2072-pr144-source-admission/README.md).

Continue the 1,366-path uncached Windows release comparison on the indexed ETS assembly set. Preserve the first actual non-equal row and its physical image, then rank affected functions by the earliest common compiler pass. The release snapshot has seven exact completed paths and 1,359 pending paths. The connected project regression and readiness are archived. [Validation](validation/part-2071-ets-connected-regression/README.md).

Consult the 654-path historical worklist when a fresh result differs. The current uncached run and the archived worklist each retain their own input and comparison identities. [Ranked worklist](validation/part-2071-ets-connected-regression/worklist/cumulative-summary.terms).

Keep the current pinned assembly set and four running lanes. Preserve the first actual source-pass residual and recover its shared cause before changing inputs. [Validation](validation/part-2068-large-root-observation/README.md).

Use the updated 670-path historical worklist and the four-lane progress stream. Derive any implementation changes from actual source-pass comparison failures and keep the pinned native checks scoped. [Validation](validation/part-2067-updated-ranked-worklist/README.md).

Monitor the four-lane release partition. Pin the first differing or rejected input from its raw output before regrouping. Run the corrected QLC native fixture once the primary lane saves that image. [Validation](validation/part-2066-qlc-retake-and-observation-cost/README.md).

Use the exact path partitions to monitor all three release lanes and preserve any raw differing file. Verify the aggregate on the 1,366 physical output files when every path has an accepted row. Keep the focused qlc_pt retake separate. [Validation](validation/part-2065-corpus-gc-and-lanes/README.md).

Read the qlc_pt exact comparison when its D-volume retake completes. Run native QLC admission and execution on the file persisted by the independent artifact-preserving comparison. Continue the uncached release gate and diagnose only observed residuals. [Validation](validation/part-2064-string-transform-witnesses/README.md).

The frozen project regression and its continuations are archived. Monitor the uncached 1,366-file comparison and the isolated qlc_pt retake, with the original disk error preserved. If a file differs, regroup the observed differences by their earliest affected source pass before making changes. [Validation](validation/part-2063-connected-regression-continuation/README.md).

The 24-application frame scope is complete. Continue the remaining transform witness, full managed-source byte comparison and frozen repository gate. [Frame evidence](validation/part-2062-frame-family-source-witnesses/README.md).

Track the full uncached 1,366-image comparison and the separate Part 2057 repository gate. For actual byte differences, use the filtered function worklist and recover the earliest shared source cause. [Validation](validation/part-2061-source-form-admission-and-residual-map/README.md).

Use the two remaining targeted scopes and the static provider inventory to diagnose concrete failures. The 48-file residual scope is complete. Preserve the distinct frozen repository and queued whole-corpus gates. [Evidence](validation/part-2060-ranked-source-residuals/README.md).

Use the ready 1,366-path schedule after the current targeted passes identify or rule out remaining blockers. The whole comparison must compile every selected input without a result cache. [Prepared manifest](validation/part-2059-prioritized-corpus-manifests/planned-full-modules.txt).

Collect the active 48-image residual report, the 24-application frame comparison and the string-opcode and transform witnesses. Group actual residuals by their earliest changed operation. The 25-image string audit confirms existing interning follows each final instruction schedule. [Scope](validation/part-2058-corpus-profiles-and-string-schedule/README.md).

Finish the ranked source-pass residual comparison and retain any first failing common cause. Run the required connected repository gate on the Part 2057 package. The source-built Syntax Tools second stage and selected generator controls are byte-verified. [Evidence](validation/part-2057-managed-parse-transform-forms/README.md).

Inspect the generated-source scope and the next ranked residual sample using the independent worker queue. Group any remaining exception or exact-byte differences by the earliest common pass. Reserve the full repository gate for the validated connected batch. [Worker and corpus receipts](validation/part-2055-independent-source-pass-workers/README.md).

Compare the broader differing source-pass scope and rank the [825 differing direct images](validation/part-2047-full-direct-windows-diagnostic/README.md) from the [ranked worklist](validation/part-2049-rank-full-direct-residuals/README.md). Extend the [four-file binary and annotation scope](validation/part-2051-source-pass-binary-scope/README.md) with bounded worker lanes and [live corpus receipts](validation/part-2053-corpus-progress-stream/README.md). Keep the exact release controls and use the [private compiler worker binding](validation/part-2052-compiler-owned-workers/README.md) on the ranked frame witnesses. [Source controls](validation/part-2046-source-pass-release-controls/README.md).

Verify the remaining Y reservation order and root lifetimes after the corrected shared tuple projection schedule. Use xref_scanner:lex/1 and independent framed tuple and receive paths. [Validation](validation/part-2041-shared-arity-registers/README.md).

Trace frame allocation across branches where only a matched message or timeout branch requires saved arguments. Start with the remaining inet_res and socket cases and use gen_tcp_socket as a control. [Frame rank](validation/part-2038-builtin-comparison-types/baseline.rank.terms).

Continue shared frame lifetime work using the 95 current excess-width witnesses. Verify the source-generated OTP-pass experiment against real release modules with reproducible inputs and compare whole files. [Frame and type evidence](validation/part-2038-builtin-comparison-types/README.md).

Continue with the highest-coverage frame lifetime witnesses and the two regressions reproduced against archived byte-equal builds. Use current output, pinned SSA reservations and scoped ERTS checks to verify the next shared change. [Ranked remaining work](validation/part-2018-checked-heap-roots/residual-worklist.md).

Trace the pre-call placement of live values in the two effect branches still differing in check_flags/3. Confirm the captured order on a source fixture with separate owners and on already matching files before modifying the shared allocation path. [Validation](validation/part-2036-checked-wait-frame/README.md).

Continue the shared frame ownership group that separates a checked call result from values retained on another arm. Confirm the operand allocation and release order against reference source before changing the earlier allocation pass. [Validation](validation/part-2035-owned-constructor-roots/README.md).

Address the shared frame-lifetime residuals with proven outgoing constructor roots, ordering of saved arguments and branch-local trimming after a checked result. Reuse the 99-file evidence to select narrow confirmation scopes. [Validation](validation/part-2034-boolean-and-wait-labels/README.md).

Apply OTP Boolean argument facts to the grouped cons decisions and coalesce the consecutive labels entering the same wait instruction. Continue the owned-frame liveness group for call results and retained arguments. [Validation](validation/part-2033-cons-head-and-receive-results/README.md).

Share constructor decisions for distinct tagged list heads and eliminate discarded timeout results while retaining receive timing, effects and case labels. Preserve the two replayed historical byte matches as independent witnesses for selector liveness and trim placement. [Validation](validation/part-2032-owned-tuple-case-types/README.md).

Check the remaining closed local-case differences in tag-test typing and cold exit placement. For the two replayed historical matches, compare selector-carrier liveness across list dispatch and the original kill-set cost used by OTP trimming. [Validation](validation/part-2031-outgoing-projection-rotation/README.md).

Schedule outgoing tuple projections without destroying their live carrier and recover the two historical matches lost before Part 2017. Use the retained 539-module control receipt to measure restored matches independently of the final 1,366-file comparison. [Validation](validation/part-2030-local-selector-result-domain/README.md).

Part 2029 narrows the transient-frame gap after the local-call constructor partition. Continue proving the possible non-tuple results of local selectors and scheduling tuple arguments without overwriting their carrier. [Validation](validation/part-2029-transient-slot-owners/README.md).

The three missing cold case positions are restored. Recheck the known historical exact cohort and continue the remaining shared frame and dispatch groups. Finish the connected project gate and the uncached release acceptance. [Current comparison](validation/part-2026-cold-case-locations/README.md).

The Part 2018 checked-pair regression is restored by Part 2023. Continue the connected whole-project gate and retain the checked projection and exact-image controls. Current SSH, xref and compiler samples remain different in their large entry functions and need the shared frame and dispatch paths. [Validation](validation/part-2023-checked-pair-schedule/README.md).

Continue with the nearest release differences in SNMP ETS storage. Check the shared dictionary result, heap root and outgoing frame scheduling against the related DETS and Mnesia paths. Keep the restored yeccscan image as an exact control and retain the uncached 1,366-file final acceptance.

Recover known former whole-file matches identified by the archived ledger and the current comparison. The yeccscan difference is isolated to scan/3 protected result liveness. Continue the shared source frame planner for the wider mixed-arity and guarded decision groups. [Case validation](validation/part-2020-terminal-case-projections/README.md).

Continue the source-level projection and frame ownership group. Confirm candidate case arms against the current compiler and apply shared frame placement before assigning Y homes. The current entry reload result and the remaining frame evidence are in the [Part 2019 report](validation/part-2019-entry-argument-roots/README.md).

Continue the frame placement and cross-call Y-lifetime work from the [ranked residual worklist](validation/part-2018-checked-heap-roots/residual-worklist.md). Start with mixed framed and frameless terminal case arms, verify helper identity separately, and preserve both exact controls. Record the isolated project regression for Part 2018 and retain the uncached release acceptance at 1,366 files.

Run the mandatory PR 143 matrix and triage current-head review evidence. Continue released-image analysis with the allocation-root, tuple-projection, and helper-formation groups. [Validation](validation/part-2017-pr143-platform-compiler/README.md).

Continue the prepared-map layout and frame ownership groups. Reproduce the catalog async observer transport failure on the exact Windows input package. [Validation](validation/part-2016-pr143-computed-key-trim/README.md).

Continue from the 25 remaining Part 2015 cases. Prioritize the computed maps:get/3 key lifetime across the frame trim, then the remaining frame and dispatch groups. [Validation](validation/part-2015-pr143-map-join-registers/README.md).

Continue from the 26 remaining Part 2014 cases. Keep the original map carrier, prepared-map errors and shared frame ownership as the next compiler priorities. [Validation](validation/part-2014-pr143-tagged-tail-and-singletons/README.md).

Continue from the 28 remaining Part 2013 cases. Prioritize the original map input register, prepared-map failure edges and shared frame ownership. [Validation](validation/part-2013-pr143-boolean-and-native-entry/README.md).

Continue from the 30 failures in Part 2012. Resolve formal map input register ownership and the remaining shared frame and prepared-map groups. [Validation](validation/part-2012-pr143-map-intersection/README.md).

Use the 33 remaining cases in the Part 2011 focused retake. Start with prepared-map failure edges and shared frame ownership, and keep full CI and uncached corpus acceptance open. [Validation](validation/part-2011-pr143-record-list-tail/README.md).

Work from the 35 remaining failures of the published platform lane. Prioritize shared frame and argument ownership, prepared-map failure paths and general constructor facts. Exclude the verified closure-order fixture. Repeat the full PR gate and current readiness after the affected cohort is green. [Validation](validation/part-2009-pr143-platform-retake/README.md).

Extend the shared returning-call trim recipe across independently owned branches. Reuse predecessor proofs to sink checked projections after heap checks with exact roots. Keep the final uncached corpus and the full regression gate open. [Local Part 2003](validation/part-2003-local-cons-tuple-and-register-values/README.md).

Partition shared cons head tuple decisions by arity and tag before assigning frame homes. Extend virtual call argument handling and compare only the affected Different paths until the final uncached corpus and package gate. [Local Part 2002](validation/part-2002-local-fixed-list-and-bitstring-runs/README.md).

Extend the shared source planner with successor-specific values and carry short outgoing lifetimes across reused stack homes. Verify each group with selected Different images and preserve the full acceptance gate. [Local Part 2000](validation/part-2000-local-call-arguments-and-frame-slots/README.md).

Continue Part 1999 with outgoing value lifetime reductions and the shared terminal operand graph. [Scoped evidence](validation/part-1999-local-call-and-helper-identities/README.md).

Continue Part 1998 with stable local call targets and separate lexical helper ownership. [Scoped evidence](validation/part-1998-local-inherited-frames/README.md).

Continue Part 1996 by sharing existing frame homes and branch liveness in source call-result decisions. [Scoped evidence](validation/part-1996-local-root-schedule/README.md).

Continue Part 1995 with the pinned outgoing-call argument and Y-root scheduling rule using the existing frame ownership proof. [Scoped evidence](validation/part-1995-local-return-graphs/README.md).

Continue Part 1994 with pure named bindings and type guards around shared call-result construction. [Scoped evidence](validation/part-1994-local-call-results/README.md).

Continue the pinned returning-call frame recipe and checked operand schedule after Part 1993. [Scoped evidence](validation/part-1993-local-tuple-sinking/README.md).

Continue the shared compiler value graph with deferred tuple fields and the verified local Part 1992 source. [Scoped evidence](validation/part-1992-local-projection-liveness/README.md).

Continue shared projected-register and proper-list facts from the local Part 1991 compiler. [Scoped evidence](validation/part-1991-local-projected-frames/README.md).

Continue the local Windows OTP compiler parity package from the shared value planner. Verify pending-result copy order, extend projected branch ownership and checked operations, and run the required corpus and regression at acceptance. [Local evidence](validation/part-1990-local-parity/README.md).

The Part 1989 linked gate is complete. Continue the Part 1990 checked constructor and private entry groups. [Repository evidence](validation/part-1989-repository-gate/README.md).

Complete the linked Part 1989 source gate. Continue private caller type and checked carrier propagation in Part 1990. [Evidence](validation/part-1989/README.md).

The Part 1988 linked repository gate is complete. Continue Part 1989 with the remaining release instructions, frame and table differences. [Repository evidence](validation/part-1988-repository-gate/README.md).

Complete the linked repository gate for the batched Part 1988 source. Continue ZIP inlining, map pair lowering and shared integer-list selector groups. [Evidence](validation/part-1988/README.md).

Run the connected source-owned generator helper group. Complete the release activation and payload planning for the two outstanding CT branches. [Evidence](validation/part-1987/README.md).

Validate the source-proven exclusive tuple retry, neutral dictionary lookup heap and paired map/list helper changes together. Follow with the full linked repository gate. [Evidence](validation/part-1986/README.md).

Verify the combined saved-call exchange, dead tuple carriers, exact atom guard and preprojected guarded cons entry package. Continue qualifying the remaining entry frame and logging cohorts. [Evidence](validation/part-1985/README.md).

Complete the frozen register-ownership and guarded-entry package, then integrate the independently verified frame and helper changes with a shared repository gate. [Repository evidence](validation/part-1983-repository-gate/README.md).

Evaluate the dead tuple and fixed bitstring cohorts and retain the previous release controls. [Evidence](validation/part-1984/README.md).

The linked Part 1983 repository gate is complete. Proceed with the next frozen entry, bitstring and helper group. [Evidence](validation/part-1983/README.md).

The integrated Part 1983 gate closed the two Part 1982 lifecycle fixture failures and regenerated readiness. [Repository attempt](validation/part-1982-repository-failure/README.md).

Complete the integrated repository check and validate the next checked projection, tuple retry and retained list groups. [Evidence](validation/part-1982/README.md).

Validate the checked-list rejection and aliased cons entry paths in the next linked package. Continue with proved call-result frame and dictionary guard groups. [Evidence](validation/part-1981/README.md).

Run the linked checks for the five frame widths, nested binary context use, guarded module calls and writable binary list helpers. Use the current ranked cause table to pick the next implementation batch. [Evidence](validation/part-1980/README.md).

Validate the pending nested tuple checks, cons and nil branch order, positioned binary context reads and shared saved returns. Continue moving source-derived defects into connected local validation packages. [Evidence](validation/part-1978/README.md).

Recover the pre-existing allocation widths for all 212 identified functions after moving list projections before allocation. Validate the connected frame, argument and helper corrections together. [Evidence](validation/part-1977/README.md).

Use the updated instruction ranking to prioritize branch-local lifetimes and remaining helper families. [Evidence](validation/part-1976/README.md).

Validate deferred carrier projections across two calls, branch-local repeated bindings, and protected prefixes inferred from private callers. [Evidence](validation/part-1965/README.md).

Check last-use stack initialization before outgoing constructed arguments, shared failure returns in record continuations, and process-dictionary results forwarded in X0. [Evidence](validation/part-1964/README.md).

Continue recurring guard and constructor frame scheduling, remaining protected BER continuations, and captured wx state lifetimes. [Evidence](validation/part-1963/README.md).

Continue recurring guard and constructor frame scheduling, remaining protected BER continuations, and captured wx state lifetimes. [Evidence](validation/part-1962/README.md).

Continue recurring guard and constructor frame scheduling, remaining TCP continuations, and case-arm list proofs. [Evidence](validation/part-1961/README.md).

Continue source-defined ASN.1 result projections, checked entry-test dominance, selected record roots, and the WX and TCP near-parity paths. [Evidence](validation/part-1960/README.md).

Continue source-defined ASN.1 result projections, checked entry-test dominance, selected record roots, and the WX and TCP near-parity paths. [Evidence](validation/part-1959/README.md).

Continue source-defined ASN.1 result projections, checked entry-test dominance, selected record roots, and the WX and TCP near-parity paths. [Evidence](validation/part-1958/README.md).

Continue BER indefinite continuation and split lifetimes, shared guarded tail blocks, and the next measured projected-root and entry-frame groups. [Evidence](validation/part-1957/README.md).

Preserve direct same-register input atoms at the first ordinary call and classify a statically resolved external function as a literal during private argument analysis. Replay the two affected functions with the linked compiler before the next full corpus. [Evidence](validation/part-1956/README.md).

Handle zero-field checked updates, preserve the native Boolean return path in literal dispatch, and rerun the corrected linked release. [Evidence](validation/part-1955/README.md).

Restore pinned closure capture order in atom-owned branches and validate the protected try failure location. Rerun the linked package and complete release after the confirmed repairs. [Evidence](validation/part-1954/README.md).

Part 1953 verifies general nested wx event selection, X400 SET and extension selector passes, and two checked entry frame repairs. Continue common map tail calls, remaining X400 length shapes and frame liveness. [Evidence](validation/part-1953/README.md).

Part 1952 verifies complete Enrollment BER generation, grouped key tuple conversions, checked entry frames, native argument placement and wx call scheduling. Continue shared event selection, X400 SET comprehensions and remaining frame lifetime cohorts. [Evidence](validation/part-1952/README.md).

Part 1951 verifies checked SCTP receive continuations, wx event and initialization ordering, and literal BER terminal selectors. Continue remaining Enrollment records and frame lifetime cohorts. [Evidence](validation/part-1951/README.md).

Part 1950 verifies owned arithmetic construction, deferred handler fields, checked wrappers and binding-free terminal reconstruction. Continue frame lifetimes, inet_sctp and remaining Enrollment records. [Evidence](validation/part-1950/README.md).

Part 1949 verifies shared tagged list continuations, checked GUI branches, private call arguments, and ASN.1 record encoders and decoders. Continue Megaco term identifiers, wx XML resources and the remaining Enrollment records. [Evidence](validation/part-1949/README.md).

Part 1948 verifies checked directory choice calls, outgoing argument ownership and ASN.1 record schedules. Continue the near complete debugger and Megaco images and remaining Enrollment decoders. [Evidence](validation/part-1948/README.md).

Part 1947 verifies the checked Xmerl byte scanner, protected list roots, nested generator cursor ownership and BER record scheduling. Continue the near complete debugger directory and CMP images. [Evidence](validation/part-1947/README.md).

Part 1946 verifies retained record projections and calls, saved entry stack slots, strict comprehension aliases, Xmerl retained lists and ASN.1 field order. Continue byte scanner and nested generator schedules. [Evidence](validation/part-1946/README.md).

Part 1945 verifies guarded UDP result dispatch, Xmerl source and branch order, computed and case-valued list helpers, protected roots and ASN.1 field lifetimes. Continue the measured stack and call scheduling groups. [Evidence](validation/part-1945/README.md).

Part 1944 verifies terminal TRACE emission, sequential list helper bindings, direct list projection, protected call roots and binary-size type encoding. Continue ranked frame liveness and checked expression helper lowering. [Evidence](validation/part-1944/README.md).

Part 1943 verifies owned record action dispatch, direct parser returns, record field list generators, terminal argument moves and retained ASN.1 encoder pairs. Continue lexical comprehension bindings and existing-contract frame ownership. [Evidence](validation/part-1943/README.md).

Part 1942 verifies outgoing stack roots, terminal closure frames, record dispatch and bounded ASN.1 field paths. Continue shared frame liveness, helper lowering and retained record pair scheduling. [Evidence](validation/part-1942/README.md).

Part 1941 verifies shared proper-list entry, protected argument ownership, delayed terminal call copies, bounded ASN.1 records and direct staged list construction. Continue scope-ranked terminal closure and frame liveness work. [Evidence](validation/part-1941/README.md).

Part 1940 verifies bounded parser dispatch, retained tuple generators, binary measurement facts and shared protected call operands. Continue the ranked frame and entry-pattern groups. [Evidence](validation/part-1940/README.md).

Part 1939 verifies return frame trims, guarded comprehension stacks, two-column atom dispatch and constructor propagation. Continue scope-ranked frame and call layout work. [Evidence](validation/part-1939/README.md).

Part 1938 verifies source-proven value stacks, late atom membership, direct list construction and checked result ownership. Continue correcting partial trims and closed state ranges. [Evidence](validation/part-1938/README.md).

Part 1937 verifies source-owned private cons heads, measured choices and shared record decisions. Continue correcting allocation and function entry differences. [Evidence](validation/part-1937/README.md).

Part 1936 verifies source-owned private list operand types, nested decoder patterns and exact register proofs. Continue correcting allocation and function entry differences. [Evidence](validation/part-1936/README.md).

Part 1935 verifies source-owned tuple destinations, repeated record checks and projected heads. Continue correcting allocation and function entry differences. [Evidence](validation/part-1935/README.md).

Part 1934 verifies source-owned inets supervisor decisions, call argument liveness and bounded bit tables. Continue correcting allocation and function entry differences. [Evidence](validation/part-1934/README.md).

Part 1933 verifies source-owned closed decode contexts, tuple checks and call result liveness. Continue correcting allocation and function entry differences. [Evidence](validation/part-1933/README.md).

Part 1932 verifies source-owned protected tag decisions, writable append units and packed bit continuations. Continue correcting allocation and function entry differences. [Evidence](validation/part-1932/README.md).

Part 1931 verifies source-owned list decisions, binary construction units and named-bit packing. Continue correcting allocation and function entry differences. [Evidence](validation/part-1931/README.md).

Part 1930 verifies live entry arguments through handler installation and direct expansion of short protected return continuations. Continue correcting allocation and function entry differences. [Evidence](validation/part-1930/README.md).

Part 1929 verifies the repaired nested helper planning, frameless neutral arguments and protected register lifetimes. Continue correcting allocation and function entry differences. [Evidence](validation/part-1929/README.md).

Bind the nested-generator plan to both the label-count pass and emission, and cover later local helper calls and malformed ASN.1 inputs. [Held evidence](validation/part-1928/README.md).

Part 1927 verifies finite Boolean dispatch, source-owned signed remainder frames and protected wx class and index overloads. Continue list helper creation and entry frame liveness. [Evidence](validation/part-1927/README.md).

Part 1926 verifies source-owned CMS field joins, direct function-clause edges, short literal list prefixes and call results retained through callbacks. Continue finite Boolean dispatch, named-bit loops and source-owned binary frames. [Evidence](validation/part-1926/README.md).

Part 1925 verifies long literal binary prefixes, live copies in X registers, complete CRMF field forwarding and wx retained record effects. Continue exact call-result movement, entry frame ownership and literal list construction. [Evidence](validation/part-1925/README.md).

Part 1924 verifies lifted list values, protected wx constructors and checked OCSP default handling. Continue final source line retention, first projections through saved aliases and literal binary prefix selection. [Evidence](validation/part-1924/README.md).

Part 1923 verifies guarded receive entry selection, stable literal call setup and checked codec factories. Continue first projections through saved aliases and generated list helper discovery. [Evidence](validation/part-1923/README.md).

Part 1922 verifies computed binary widths, optional default fields and protected wx dispatch. Continue first projections through saved aliases and generated helper discovery. [Evidence](validation/part-1922/README.md).

Part 1921 verifies finite argument lifetimes, final atom entries, wx overloads and generated S/MIME closures. Continue sized binary register ownership, shared wx event and graphics paths, and checked ASN.1 default fields. [Evidence](validation/part-1921/README.md).

Part 1920 verifies final labels, bounded generated fields and checked bitmap commands. Continue finite Y-value lifetimes, late atom provenance, shared wx constructors and generated codec closures. [Evidence](validation/part-1920/README.md).

Part 1919 verifies generated field selectors, shared wx receivers and positioned binary constructors. Continue final label numbering, finite Y-value lifetimes and source-qualified codec layouts. [Evidence](validation/part-1919/README.md).

Part 1918 verifies nested configuration, generated sequence and checked receiver paths. Continue prepared argument schedules, matched binary producers, shared sparse forwarding and type and frame propagation. [Evidence](validation/part-1918/README.md).

Part 1917 verifies exact callback and codec images. Continue nested case liveness, wx receiver and conversion dispatch, and closure ordering and register allocation. [Evidence](validation/part-1917/README.md).

Part 1916 establishes three more exact images. Continue scoped wx callback folds, ordinary list and rounded-value ownership, ASN.1 required optional codec construction and nested case liveness. [Evidence](validation/part-1916/README.md).

Part 1915 establishes four exact images. Continue wx option and event dispatch, nested tagged projections and ASN.1 bit-string lowering. Verify source-owned list and floating register scheduling. [Evidence](validation/part-1915/README.md).

Part 1914 establishes three exact supervisor images. Verify the next generated ASN.1 default sequence and closed list callback package. Continue nested tagged projection and source-owned register scheduling. [Evidence](validation/part-1914/README.md).

Part 1913 verifies nil comparisons, retained constructions and checked source result ownership. Continue source-derived checked frame and dispatch grouping. Measure the dependency between helper construction and native register scheduling. [Evidence](validation/part-1913/README.md).

Part 1912 completes three exact HTTP, SSH and BER files. Verify nil guard normalization and list result typing across the linked scope. Resolve the remaining ct_config_plain export label numbering and prioritize nested checked projection and frame placement. [Release evidence](validation/part-1912/README.md).

Part 1911 closes the FTP, Diameter and Megaco supervisor raw targets. Confirm the linked HTTP and SSH supervisor file results and Safecurves generated BER ordering. Measure a separate nil guard cohort, then prioritize frames and checked entry ownership from the current residual counts. [Release evidence](validation/part-1911/README.md).

Part 1910 verifies the Wx, Megaco and BER changes. Verify the linked FTP process, Diameter arithmetic, Megaco supervisor and BER numeric/context package. Continue the closure failure and helper ordinal audit where Core local-definition names share a counter. [Release report](validation/part-1910/README.md).

Part 1909 retains all exact files. Complete the linked Wx, Megaco and BER release comparison. Prioritize validation of the three-level owned record frame changes and the BER measured encoder chain. Continue the constructor and list helper ordering audit on independent source fixtures, including old matching modules. [Release report](validation/part-1909/README.md).

Complete the linked Xmerl, SSH local I/O, terminal projection and shared BER comparison. Preserve the 424 exact files and retain all observed error stack and frame roots. The independently exact Wx list-effect and Megaco cold-layout candidates are the next whole-file targets. Keep the local-only delivery and continue the mixed anonymous/list helper ordering investigation. [Raw release result](validation/part-1908/README.md).

Complete the split tests, 129-module pilot and uncached full run for the linked DSA, SLH, CMS and CtEvent package. Retain all 420 accepted raw matches. Combine the separately verified shared BER and record projection passes after their native and raw controls. Classical single unfiltered list generators are the next highest measured source-helper group. [Latest full comparison](validation/part-1907/README.md) · [Source helper groups](validation/part-1907/source-helper-census/shape-summary.json).

Complete the uncached Part 1907 run with the raw KEM, SNMP supervisor and Mnesia Schema frame controls. Then integrate the separately verified DSA, CtEvent and SLH candidates with independent typed, frame and branch witnesses. Use the current function rank to prioritize broad list helper extraction over synthetic-only matches. Keep the delivery local. [Full Part 1906 result](validation/part-1906/README.md) · [Opcode and frame rank](validation/part-1906/compact-function-rank.terms).

Complete the frozen Part 1906 full release comparison with the two new scoped matches, debugger and mnesia_frag_hash. Preserve all 416 exact files and the independent normalized ASN.1 closure gains. Restore the previous Mnesia Schema frame width by preventing a two-atom rewrite on part of a longer guard chain. Verify scheduler changes against full typed operands and raw Type bytes. Continue local-only delivery. [Current raw comparison](validation/part-1905/README.md) · [Frame witness](validation/part-1905/frame-outlier-raw.terms).

Complete the uncached result for the linked two-atom branch, owned result trim and ASN.1 sized decoder changes. Continue with the source-proven Mnesia guard continuation, finite atom branches and zero-slot closure factories. Preserve the 415 exact files, report the sole remaining Dbgi cohort independently and use the ranked source grouping for later frame and list helpers. Keep delivery local. [Full comparison](validation/part-1904/README.md) · [Ranked common causes](validation/part-1902/partitioned-rank/README.md).

Complete the uncached linked check for the newly matching Megaco, DSS and PKCS-3 source paths and retain all 412 known raw matches. Continue the precise source-driven ASN.1 checked tail, owned record call frame and two-atom case branch groups. Keep native preparation, normalized instructions and complete raw files in separate reports. Continue local-only delivery. [Raw predecessor](validation/part-1902/full-release/README.md) · [Measured scope](validation/part-1902/scoped/README.md).

Use the Part 1898 frozen corpus as the byte comparison predecessor. Evaluate the one-call zero-data-frame controls and adjacent guard-generator groups, then check Type and Code ordering in the nearest release modules. Retain the exact prim_eval, systools and diameter_callback controls through the next complete uncached comparison. Keep every package local. [Current full comparison](validation/part-1898/full-release/README.md) · [Ranked groups](validation/part-1898/partitioned-rank/README.md).

Extend the accepted Part 1875 compiler through measured liveness, list-comprehension, range and source-location cohorts. Check previously equal controls and dependency-focused tests on the linked candidate, then run all 1,366 release inputs uncached and the complete local repository gate. [Ranked remaining causes](validation/part-1875/full-uncached/ranked-causes.md) · [Accepted local gates](validation/part-1875/local-gates/README.md).

Validate the Part 1875 send frame group, final diameter_make scratch motion and stdlib include paths on their locked scopes. Compare the linked candidate against the full 410/1,366 Part 1874 result. Then execute whole managed and readiness acceptance on the sealed sources. [Accepted release baseline](validation/part-1874/full-uncached/README.md).

Check the direct singleton-record tail argument allocation on the two SCTP modules and negative controls. Establish why the independent clobber move does not yet fire in the real diameter_make closure. Run the complete uncached comparison, then perform the standard local managed and readiness gates on the exact linked source. [Current evidence](validation/part-1873/README.md).

Verify the remaining three normalized losses in Diameter, ASN.1 and fprof with the exact linked compiler. Include the proven Observer, Reltool, Et and Inets source-provenance profiles and run the uncached corpus when the joined scope passes. [Part 1872 evidence](validation/part-1872/README.md).

Validate the straight constant, independent register and plain fun argument suffixes against the remaining Diameter and SASL cases. Check the 23-module strict generator helper group with exact relaxed, malformed and guarded controls. Keep the next complete corpus and managed gate bound to the linked compiler identity. [Current scope](validation/part-1871/README.md).

Restore the 12 normalized Part 1870 losses. The next candidate checks framed tail composition, ordinary consuming calls and nested cleanup selector spills in a bounded release scope. Use the pinned body triples for the nine cases first observed in the full comparison. Then run the linked uncached corpus and complete local managed gate. [Full evidence](validation/part-1870/full-uncached/README.md).

Recheck two SNMP tail wrappers, final proper-list operand timing and the independently validated kernel map. Run the complete uncached corpus on that validated source, then complete the local repository tests. [Current selection](validation/part-1869/README.md).

Check the live X-prefix transfer, terminal relay compaction and proper-list proof together. Retest the twelve parser and compiler modules, the six corrected tail wrappers and exact record controls. Integrate separately proven SNMP include provenance after these checks. [Part 1867 evidence](validation/part-1867/README.md).

Restore the prior parser frame widths after moving terminal list checks. Preserve the pinned line between a proven X-only relay and badmatch. Continue the six tail-wrapper corrections and numeric record proofs in the candidate lane. [Part 1866 evidence](validation/part-1866/README.md) · [Part 1865 full gate](validation/part-1865/README.md).

Retain the Part 1865 full result and repair the six normalized tail-wrapper losses by requiring an actual crossed constructor. Retest the two constructor positives, six tail wrappers, type and alias controls, then run the linked package again. Continue the measured SNMP EPP logical-path cohort and the proper-list provenance work separately. [Full evidence](validation/part-1865/README.md).

Complete the uncached Part 1865 release gate and check current source, byte equality, pinned ERTS and the full managed report before readiness. In parallel prepare the terminal-list badmatch frame, release-profile leaf inlining and tuple-entry list construction cases as a separate scoped candidate. [Part 1865 scope](validation/part-1865/README.md).

Check the 31-module exact pre-call copy ownership group, tagged projection spill, identity-fallback value selection and remaining direct keyfind matches. Then run the same independent uncached full partitions on the exact selected candidate. [Latest selection](validation/part-1864/README.md) · [Full rank](validation/part-1862/remaining-causes.md).

Restore the bare tuple check when the keyfind lookup source proves the matching tag. Protect positive typed wildcard cases, including ELDAPv3. Test the local atom-or-tuple summary on all source-proven release sites and byte-equal controls. Run a fresh complete corpus on the resulting frozen package and continue the highest-coverage same-root frame groups. Keep the preceding managed Jaro timeout and unchanged watchdog evidence. [Current rank](validation/part-1862/remaining-causes.md) · [Focused evidence](validation/part-1863/README.md).

Finish the frozen Part 1860 local repository gate. Preserve the full 409/1,366 comparison and 79 normalized gains. Then test the source-proven lower pre-call projection slots, shared arity-frame cleanup, tagged list traversal and immediate keyfind result type on selected real paths with exact controls. [Current evidence](validation/part-1860/README.md).

Use the 409/1,366 uncached Part 1858 result as the predecessor for the next local package. Complete the function rank. Restore direct outgoing X-register placement for the two newly measured normalized projection regressions. Evaluate the staged checked-projection heap, receive marker and flat-tuple list helper changes on their exact worker fixture cases and current byte-equal controls. [Scoped evidence](validation/part-1858/README.md).

The frozen Part 1853 release result is 407 Equal, 959 Different, 0 Unsupported and 0 SourceRejected. Its 9,784-case local regression retains one previously reproduced original Jaro timeout. Keep the raw failure and use the next changed compiler payload for the next complete corpus gate. [Full result](validation/part-1853/README.md).

Preserve the Part 1855 full managed report with 9,786 of 9,787 passed and a single original lifecycle deadline failure. Standard build and Tooling pass, and its uncached full result is 408 Equal and 958 Different. Continue the conservative leading checked tuple pair, rooted projection and named closure lifetime cases on separately staged sources. Validate deferred pure cons-head construction and the receive-marker producer and consumer lifetime as dependencies of the two frame outliers. [Current ranking](validation/part-1853/remaining-causes.md) · [Linked evidence](validation/part-1855/README.md).

Measure the fixed-point decode and rewrite costs on the exact frozen compiler inputs with the same single-worker selection before attributing a throughput change. [Timing evidence](validation/part-1853/timing-audit.md).

Complete the linked exact-compiler uncached corpus and standard repository regression. Continue the frame-ownership and type work using measured groups. [Candidate](validation/part-1837/README.md).

Validate the linked local compiler over the full Windows release with an uncached comparison. Rank earlier frame placement and copy interference with the verified diagnostic cache. [Evidence](validation/part-1835/README.md).

Apply the proven entry-register optimization to one reachable frame after frameless branches. Check shared labels, exceptional edges and stored values before the first clobber. Revalidate the affected group. [Ranking](validation/part-1832/README.md).

Run the uncached full corpus on the frozen Part 1833 compiler, then compare changed sections and functions independently from ERTS loading. Continue label order, pattern tuple aliases and producer proof propagation in the subsequent local package. [Candidate](validation/part-1833/README.md).

Measure typed integer guard operands and interprocedural call-argument lifetimes on the compiler candidate with 402 whole-file Windows matches. Revalidate the related supervisor functions that share constructor scheduling. [Baseline](validation/part-1831/README.md).

Compare the success and fallback liveness for guarded arithmetic GC BIFs and verify the preserved guard arguments. [Evidence](validation/part-1830/README.md).

The recovered C# compiler retained the equality status of all 1,366 Windows OTP 29.1.1 images. Rank the 966 differences by shared compiler operation before choosing the next lowering change. [Validation](validation/part-1821/results.json).

Part611 adds the selectable error_logger backend with all 29 exports. Both backends pass 143 targeted observations and 10 upstream tests. [Publication evidence](validation/error-logger-port-20261105/publication/README.md).

Supervisor follow-up covers the remaining upstream suite, distributed naming, logger metadata and platform and resource profiles. [Focused acceptance](validation/supervisor-port-20261106/README.md).

The selectable sys backend has focused Windows acceptance. Remaining acceptance covers full Common Test capture, distributed peers, other platforms and resource stress. [Part604](validation/part-604/README.md).

Part602 integrates the native node/dist reference query behind erts_debug and both erts_internal backends. Actual owner/header/storage census, all-scheduler admission, signal/heap classification and retirement are covered by262/262 observations plus59/59 scenarios per backend,13 physical and43 connected groups. Original Erlang/BEAM and98 exports remain. Full regression/readiness were deliberately not run; broader upstream/distributed/resource/platform acceptance and universal compatibility remain unverified. [Receipt](validation/erts-internal-part-593/README.md).

Part603 preserves DETS fixed-scan continuations across deletion. A retained FREE collection remains readable, while an unknown status at a recorded collection address reports bad_object. The public select/3 to select/1 regression and Windows validation are recorded in [Part603](validation/part-603/README.md).

Next NIF work: validate prepared-loader finish_loading custody, resource monitors/down, takeover and unload, and port guarded 32-bit regex/search layouts. Then execute the same resource/GC fixture on measured ARM64/Unix hosts and add separate ARM32/other 32-bit ABI admission. Keep original ERTS observations and .NET target results separate.

Part601 verifies the native-word resource/magic and atomics/counters port in Windows x86/x64 Debug and Release. All six final-source CI jobs pass, including actual C resource NIF execution, GC retirement and byte parity against pinned original ERTS with word sizes 4 and 8. Other managed resource platforms and full resource lifecycle parity remain open. [Exact scope and results](validation/part-601/README.md).



Next NIF work after Part600: port and validate actual 32-bit resource/magic headers, atomics/counters allocation and loader resource custody; compare local PID-reference/alias wire numbers against original 32-bit ERTS. Then add measured ARM32/other 32-bit OS/CPU NIF adapters and target execution. OpenBSD/NetBSD remain C-only evidence, and Solaris/AIX have no runtime acceptance. Extend the finite fixture to resources, threads, dirty scheduling, upgrades and teardown; retain separate host receipts.

Part600 established ordinary native-word storage/GC and finite NIF execution across its separately measured platforms. [Historical Part600 evidence](validation/part-600/README.md).


Part599: port and validate the 32-bit native-cell/word source profile, including numeric, binary, identifier and GC dependencies, before opening full Windows x86 VM admission. Replace the explicit expected-gate CI test with actual guest load_nif/original OTP comparison only after that port. ARM32/other ILP32 profiles and 32-bit resources remain unimplemented or unverified. FreeBSD 15 amd64 community CLR execution now passes the finite NIF fixture; other BSD/FreeBSD CPU/runtime versions remain separate gates. See [current evidence](validation/nif-freebsd-ilp32-20261105/README.md).


Part597 NIF platform follow-up: obtain a usable pinned .NET10 host on FreeBSD and execute the existing managed callback/image suite; OpenBSD/NetBSD currently have native C evidence only and no managed admission. Add real ILP32 layout/callback profiles on 32-bit hosts, then remaining OTP OS/CPU targets. Extend the finite fixture to resource/GC/thread/upgrade differential cases and validate macOS deployment/signing and packaging. Keep each host's evidence separate; full OTP parity is open. See [target evidence and gates](validation/part-597/README.md).


Part596 fixes PR119 test synchronization: await physical dirty-handler unwind and give the two timer539 cases an outer preparation/phase/drain budget while preserving internal watchdogs and assertions. Production source is unchanged. See [failure analysis and focused evidence](validation/part-596/README.md); fresh hosted checks remain pending.

Part595 repairs the remaining PR119 CI function407 failure: original OTP confirms one tail-badfun source frame, including the exact synthetic image. Focused6/6 and complete66/66 raw/typed outcomes pass. See [native proof and receipt](validation/part-595/README.md); fresh hosted checks remain pending.

Part594 repairs the four CI failures reported for PR119: complete badfun/badarity/apply stacks and bounded Jaro actor batches. Focused final-source checks are recorded in [the repair receipt](validation/part-594/README.md); full hosted validation remains separate.

Part593 complete for the targeted platform package: Windows/Linux/macOS each pass74 managed/86 original grouped checks,21 whole OTP scenarios/full error stacks per backend and bidirectional files. Both review findings, native cursors, reopened free lists and readonly errno are fixed; C#/Erlang selection remains. Descriptor54/54 and exact source/pin/census checks pass. See [bound receipts](validation/dets-reconciliation-20261104/README.md). No full local regression or universal compatibility promotion.

Earlier local Part592: deletion-only portability work is superseded by Part593. Preserve separate host receipts, focused checks and C#/Erlang selection.

Part591: review the isolated [DETS backend PR](dets-backends.md) and its focused OTP receipts. Keep full upstream-suite/resource/platform/interleaving and release-manifest startup acceptance explicit; preserve backend selection and do not promote canonical readiness from partial reports.

ETS PR116 review fixes: see [current evidence](validation/ets-review-20261104/README.md). Original Erlang remains selectable; directory rename and OS-atomic append are connected native acceptance scopes.

Part589 updates ASN.1 PR118 from timer main29b92f63d, retaining both components and the qualified file atom. Fresh focused build,65 checks/26 OTP outcomes and passive bindings pass. [Evidence](validation/part-589/README.md).

Part588 fixes the ASN.1 consumer CS0119 exposed after the file backend was added: qualify the existing file atom constant. Focused build and65 checks/26 fresh OTP outcomes pass; no runtime or compatibility change. [Evidence](validation/part-588/README.md).

[Part587](validation/part-587/README.md) fixes the gen_statem sys continuation review finding:97 retained managed machines become1 after32 generations. Both backends pass74+311 full observations/scenarios. Final-head hosted review/CI and wider OTP acceptance remain separate.

[gen_statem merge repair](validation/gen-statem-merge-20261104/README.md) reconciles gen_statem PR112 with code/file/gen_event main and refreshes declared source identities. Prior module comparisons remain historical; final-head hosted checks and the sys continuation review finding remain open.
Part586 fixes the omitted Monitor source-freeze manifest behind main CI41836436436 and adds a committed-manifest guard. No runtime or compatibility change. [Failure and focused validation](validation/part-586/README.md).

PR111 Part585 reconciles code/file/gen_event on current main, refreshes declared source/producer pins and checks the retained BEAM image hash. Fresh105/105 per backend passes; final-head CI remains required. [Repair evidence](validation/part-585/README.md).


Part584: review the selectable gen_event implementation and semantic constants PR; investigate the retained Managed depth3 zero-timeout upstream failure before merge. Primary105/105 per backend passes; no full regression/readiness refresh was run. [Scope and reports](validation/part-584/README.md).

[Part583](validation/part-583/README.md) repairs Windows checkout conversion of the Part582 source freeze. Raw source admission remains strict; no compatibility status is promoted.

[Part582](validation/part-582/README.md) reconciles file PR110 with code main, retains both backend selections and refreshes source/producer identities. Connected validation and final-head hosted CI apply; compatibility classifications remain unchanged.

[Part581](validation/part-581/README.md) repairs PR110 source admission and producer pins; runtime behavior and compatibility classifications are unchanged. Final-head hosted CI remains required.

Part574 consolidates the final Linux descriptor poll source and audits stale branches. Exact-head Linux/original replay, CI, review and merge remain pending; no API/full-contract promotion. See [branch decisions and acceptance gates](validation/part-574/README.md).

Draft Part568 prepares the bulk physical-occurrence runtime patch in a separate PR to main. Ordsets stays6 Verified/15 KnownDifferences; current whole ETF replay remains RED. See [evidence and open acceptance gates](validation/part-568/ordsets-bulk/README.md).

## Executable queue

- [Managed Unicode utility](validation/part-591/README.md): all20 C# utility exports, an Erlang-free managed closure and retained original/backend selection; current evidence and delivery gates remain explicit.

- Complete final-head CI for [PR114 analysis consumer boot/layout repair](validation/code-testanalysis-ci-20261104/README.md), preserving the unchanged2463-case oracle and original code routing. No full local regression or compatibility promotion.

- Preserve [file literal ownership and focused acceptance](validation/part-580/README.md); run the permanent literal audit when editing this module. Complete prim_file/prim_buffer/RAM native support, then replay the five independent raw/normal/RAM/consult/compressed gates in both backends. Keep verification focused and leave full compatibility/readiness unpromoted while the gates fail.

- Complete [code acceptance](validation/code-port-20261104/README.md) beyond the passing69-export/156+25 corpus: full consumer startup closure, documentation/gzip dependencies, platform errors, races and upstream code_SUITE. Preserve selected code:is_loaded routing and semantic literal ownership; no100% promotion from finite counts.
- Review the scoped gen_statem PR and its [gen_statem publication receipt](validation/gen-statem-port-20261104/README.md). Preserve explicit backend selection and original OTP assets; full upstream-suite, distributed/global/via, resource/platform and metadata acceptance remain separate work.

- [Downstream CI producer repair](validation/part-577/README.md): reconcile the remaining native/integrated producer identities and monitor completed final-head workflows.

- [Unicode CI repairs](validation/part-576/README.md): linear conversion accumulation, 20 focused groups, retained OTP buffer observations and refreshed source-plan bindings; final-head CI remains the delivery gate.

- [Unicode alternatives](validation/unicode-port-20261104/PUBLICATION.md): complete 22-export C# surface and retained original Erlang; focused validation and prior working-corpus evidence are tracked separately.


- Preserve both explicit [string backends](string-backends.md) and their [source-bound local acceptance](validation/string-otp-merge-20261104/README.md). Final delivery is tracked in [PR105](https://github.com/develmax/Erlang.Net/pull/105); further work must retain value/error/full-stack, backing and scheduler/resource controls.

- Validate the combined PR102/main0386ff27 source package, including the accepted [native async/cancellation contracts](validation/part-557/REPORT.md). Keep the [incoming next-step history](history/main-103-next-steps/index.md), existing library scope and unresolved public statistics contracts. The separate persistent-poll owner retains shared runtime/checklist ownership; do not start a competing full run on the PC.

- Follow [integration evidence](validation/integration-20261103/README.md) and [PR #102](https://github.com/develmax/Erlang.Net/pull/102) for the exact source checkpoint and delivery state. Continue the module acceptance tasks below after its recorded merge gates pass; preserve later isolated proposals until their own acceptance.

- Close the [ordsets acceptance gates](ORDSETS_COMPATIBILITY.md): shared term ordering/equality and `lists` helper closure, followed by complete regression and readiness publication. Preserve the exact OTP corpus and repaired native reverse source frames.

- Complete the [math backend acceptance gates](math-backends.md): platform numerical audit and complete regression/readiness publication. The 26 exports must not be presented as 100% semantic compatibility.

1. Read the [remaining-work index](remaining-work/INDEX.md), its linked checkpoint and the latest [changelog volume](../CHANGELOG.md). Resolve their recorded scope against the actual source and current task before implementation.
2. Select the next bounded task from that queue; retain its acceptance criteria, unresolved limitations and original-OTP comparison requirements.
3. Run checks appropriate to that task and record actual results and unrun gates in the changelog and owning plan.

The documentation split does not authorize publication, merge or a new runtime work part. Recorded historical CI and local results are evidence for their original revisions.

## Historical plans

All previous plans, including unfinished scope and handoffs, remain in [ordered historical volumes](history/next-steps/index.md). They preserve the source order and must be interpreted in their recorded checkpoint context. The old entry page started at Part485; consult the maintained queue for later work.

## Maintenance

Keep only current priorities and links here. Maintain detailed plans in remaining-work/, and record completed steps in the active changelog volume.

- Complete the frozen Part569 CI repair acceptance and merge after current mandatory checks/review. [Actual evidence](validation/part-569/ci-integrated-pins-and-reuse/hosted-results/README.md) separates passed9687 units/native cohort/async23 from the still-failed original main pipeline; do not retry unchanged or promote whole-module status.


Timer PR113: the user explicitly requested a full C# timer port with retained Erlang/BEAM and selectable implementation. This is the overriding authorization for this module; the general pure-OTP policy remains. See [timer backend and review evidence](timer-backends.md).
