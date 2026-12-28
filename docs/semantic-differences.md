# Semantic differences

[Part 2750](validation/part-2750/README.md) resolves the four hosted dictionary cases for the captured inputs. Nine additional signatures remain open alongside the original 24. The [register](remaining-work/divergences.json) keeps 15 order-sensitive observations separate. In particular, the [negative list controls](validation/part-2750/DIAGNOSTICS.md) still differ after the original waiting-peer heap results were corrected.

[Mature-worker comparison](validation/part-2749/matrix.json) narrowed 280 differing rows on merged main to 28 after the tuple change and zero after correcting minor destination sizing. [Physical rejection](validation/part-2749/README.md) removed 15 unwanted allocations at cancellation. These counts describe different tests. Full process inspection and spawn semantics remain open. The post-merge [catalog cleanup failure](validation/part-2749/catalog.json) concerns validation of one retiring driver and does not change the guest API ledger.

The [tuple allocation comparison](validation/part-2748/tuple-heap/matrix.json) resolves 3,514 ordinary and 4,408 limited observations. The limit set distinguishes 449 missed kills, 192 extra kills and 66 late exits from 3,701 size differences. Under synthetic pressure an 80-word request can still need a fragment if 86 free words span two segments. The [storage log](validation/part-2748/tuple-heap/storage.txt) preserves both totals and planned peaks. The two measured tuple corrections leave the wider process contracts and their original status intact.

[PR 175](validation/part-2748/ci-windows/README.md) records the raw Windows cursor at EOF and after a positioned write, the file server's explicit seeks, and the POSIX zero-length read correction. Sparse binary replies larger than 268,435,455 bytes yield enomem before materialization. The [Windows oracle](validation/part-2748/ci-windows/large.json) returned all 268,435,456 bytes for get_file/1, pread/3 and read/2. These three signatures are open in the [register](remaining-work/divergences.json). The [heap regressions](validation/part-2748/ci-windows/repromotion/comparison.json) fix former promotion slab ownership. Both erlang hibernation contracts remain open.

[Part 2748](validation/part-2748/README.md) keeps all 24 inherited contracts open. The [register](remaining-work/divergences.json) also tracks 29 additional signatures fixed for the measured cases, seven additional open signatures and 14 independent graph ordering observations. The [110 corrected startup rows](validation/part-2748/process/results/start-before.json) span 15 signatures, seven of them inherited. All 48 remaining differences in the original queue probe occur after delayed direct hibernation. The [host dictionary](validation/part-2748/process/results/dictionary.json) has 610 order differences across four signatures. A complete export table or a passing controlled profile does not certify the full contract.

[Part 2747](validation/part-2747/README.md) retains 24 inherited differences and records 19 additional corrections in bounded scopes. The four new entries cover local spawn abandonment, selected system information, process flags and reduction bumps. The [control replays](validation/part-2747/receipts/observations.json) preserve direct callback cost differences and the different statistics participant sets. Six allocator names still reject supported thresholds. Five [natural-order observations](validation/part-2747/memory/README.md) differ despite agreement with aligned key ordinals. See the [register](remaining-work/divergences.json).

[PR 175 integration](validation/merge-pr-175/README.md) preserves all 24 inherited differences and the evidence for 15 narrower corrections. Four initial platform timeouts are retained in the [development report](validation/merge-pr-175/development.json). The unchanged complete partition passed on replay. Scheduler selection and a deterministic replay example do not establish scheduling equivalence with ERTS.

[Part 2746](validation/part-2746/README.md) observed 15 differing Windows time conversions and 164 differing ETS traversals on the Part 2745 assemblies. Both match the 29.2.1 reference in the [358 paired observations](validation/part-2746/runtime/results.json) after using the active Windows time-zone rule, preserving collision chains during batch replacement and sharing the correct forward and reverse traversal order. Iteration order is observable in graph computations even where the public ETS API permits multiple orders. Other hash histories and timezone transitions remain outside this evidence.

[Part 2745](validation/part-2745/README.md) corrected the wait location for a fractional timeout, gen response-collection frames and maps callback frames in the covered failures. Windows filename conversion and literal apply calls match 41 missing-image and indirect-call observations per engine. Pending on_load, real image upgrades and callbacks remain unresolved. The stripped runs exercise a subset of each dependency graph. [Open items and separate findings](remaining-work/divergences.json). The [queue witness](validation/part-2745/queue/README.md) showed a distinct sharing loss in in/2 and out/1. Each of three guest callers now matches six OTP identity comparisons.

[Part 2744](validation/part-2744/README.md) reproduced local messages arriving after sender DOWN, then fixed the admission and publication race. [The divergence register](remaining-work/divergences.json) tracks this finding separately from the 24 inherited open signatures. Distributed publication and full physical memory equivalence remain outside this result.

[Part 2743](validation/part-2743/README.md) found no mismatch in local sender exit and receiver drain or kill. The 24 prior differences remain open.

[Part 2742](validation/part-2742/README.md) aligns local binary sends during recipient teardown with the existing dead-target path. The prior 24 differences remain open.

[Part 2741](validation/part-2741/README.md) checks observable exit behavior separately from native reference counts. All 24 classifications remain open.

[Part 2740](validation/part-2740/README.md) measured per-worker scratch retention separately from actor lifetimes. All 24 classifications remain open.

[Part 2739](validation/part-2739/README.md) retains bounded working storage per collecting thread outside guest heap accounting. All 24 classifications remain open.

[Part 2738](validation/part-2738/README.md) measures the native arena requirement independently of guest kill policy and host RSS. All 24 classifications remain open.

[Part 2737](validation/part-2737/README.md) uses greedy grouping of whole survivor sets. The 24 known differences remain open.

[Part 2736](validation/part-2736/README.md) tests native staging and stationary pinned objects. The Windows NIF control correction leaves all 24 classifications open.

[Part 2735](validation/part-2735/README.md) can sweep in place under a tight heap budget. Movement and CLR memory usage remain implementation-specific. All 24 classifications remain open.

[Part 2734](validation/part-2734/README.md) supersedes earlier descriptions of a fully nonmoving heap. Pinned slabs, capacity retention and temporary copying costs still differ from ERTS.

[Part 2733](validation/part-2733/README.md) adds a physical reserve for promotion. Live objects stay in place. Mixed slabs and promotions above the maximum single slab still differ from the OTP copying collector.

[Part 2732](validation/part-2732/README.md) counts active handlers and saved continuations. Source optimizations can alter handler depth. Shared wake graphs, other term layouts and partially live slabs can still give different heap sizes.

[Part 2731](validation/part-2731/README.md) fixes two observed allocation boundaries. The managed collector still uses nonmoving slabs and a separate estimate of copying space. Other instruction sequences, compound roots and binary pressure may produce different limits.

All eight historical native ordsets layouts match after the shared ordering fixes. The 15 affected MFAs still require whole-domain verification. Map enumeration varies across ERTS launches. Only successful proplists:get_keys/1 and from_map/1 lists are compared as multisets in the paired audit. EqOnly sign and process resource differences remain open. See [Part 2701](validation/part-2701/README.md).

[Inline CLR expressions](../examples/InlineErlang#scope) use checked CLR numeric types and generic CLR equality. Use an explicit process context for Erlang term semantics.

## Part 2676 - Domain names and BEAM reader compatibility

The monitor fixture and test host share the same source bytes. Their ten results were compared with OTP 29.2.1. No change to VM semantics is intended.

## Part 2675 - PR 165 source verification and review

The PR #165 fixes change file organization and source verification. They do not change the OTP baseline or assert new VM behavior.

## Part 2674 - Debugger color controls and NuGet symbols

Current, New and Changed describe bounded debugger previews at stops. They do not compare full Erlang terms. Portable PDBs describe CLR assemblies, including wrappers for embedded BEAM. They do not replace Erlang source maps or provide native symbols.

## Part 2673 - Erlang Observer and hybrid package identity

Busy schedulers measures simultaneous normal managed lane occupancy at sample time. It does not measure CPU utilization. Runtime tables report object counts and tracked payload bytes. Working set and GC metrics cover the host. Heap growth may be legitimate retention. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

The supervision tree reflects declared OTP ancestors and can omit or misidentify relationships. A queued message can legitimately be waiting for a matching receive. A stationary probe can indicate normal work outside instrumented code. Neither heuristic proves deadlock. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

Thread IDs refer to instrumented call chains. Waiting processes stop cooperatively. Other actors can continue, including timers. Mailbox history is a lossy, bounded observation of newly admitted and received messages. A supervision group reflects dictionary metadata, which can be missing, stale or supplied by the application. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

A changed preview can indicate a new binding at the same function depth. Two truncated previews can match despite differences outside the visible prefix. Record labels are hints based on tag and arity. Values are read only on suspended frames. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

Analysis is bounded. Unknown term ordering does not establish numeric types. Integer and size constraints can widen. Optional fields and computed keys may lose precision. The OTP execution oracle checks valid results only. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

The analyzer specializes structural aliases, callback signatures, named and anonymous funs and selected list operations. Dynamic applications, arbitrary overload correlations and unbounded recursion remain conservative. Literal fold order is tracked for short lists. The reference OTP run covers the valid chain and does not certify warnings against Dialyzer. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

The new table stores bounded inferred shapes and explicit contracts, with a separate public projection for source-free NuGet consumption. Only public nullary type aliases and required callbacks are projected. Opaque definitions are withheld. A consumer cannot recompute upstream bodies when the effective versions of their dependencies change. Package summaries describe the build that produced them. No OTP PLT binary compatibility or full success-typing equivalence. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

Inference operates on EPP forms, before project parse transforms. It widens bounded recursive shapes and skips uncertain dynamic calls. Explicit specs can hide erroneous results at call sites even when the implementation is diagnosed. Only the selected five fixture findings were compared with OTP Dialyzer. Warning locations and additional no-local-return messages differ. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed editor analysis

Editor analysis uses default compiler options and current workspace snapshots. It does not execute parse transforms or project build scripts. Unknown types, opaque boundaries and complex value flows can hide errors. Generated stubs raise not_implemented. [Evidence](validation/part-2665/README.md).

## Part 2664 - Shared Erlang IntelliSense

The editor processes a subset of EPP conditionals, includes and simple aliases. Runtime-dependent dispatch and generated identifiers can evade static rename. The full compiler remains authoritative for build diagnostics. [Evidence](validation/part-2664/README.md).

## Part 2663 - Visual Studio projects and shared Erlang language service

The editor indexes literal Erlang calls before expansion. Diagnostics are limited for preprocessed files. A workspace query has a bounded file scan and may omit results. Design-time builds skip code generation, so test discovery relies on an actual build. [Evidence](validation/part-2663/README.md).

## Part 2662 - Compiler debug maps and Visual Studio 2026

Compiler probes use effective EPP positions. The debugger does not recreate a macro expansion stack or guarantee every nested binding. Catch filters stop at a selected handler. Uncaught covers the top-level entry call. Scheduling, retained values and execution cost can differ from a normal build. [Guide](ERLANG_SDK.md#visual-studio-2026) · [Evidence](validation/part-2662/README.md)

## Part 2661 - Erlang source debugging in VS Code

Debugger probes can alter timing, memory retention and tail calls. Suspension is cooperative and the stack is limited to instrumented functions. Parsing before preprocessing limits scope precision and source locations. Watch reads bound variables only. [Guide](ERLANG_SDK.md#debug-erlang-applications-in-vs-code) · [Evidence](validation/part-2661/README.md)

## Part 2660 - EUnit and dotnet test for .erlproj

Local EUnit descriptors run sequentially in one process per function. Generator reports aggregate children and stop on the first error. Comparison checks deterministic return terms for ordinary tests and pass/fail for groups. Referenced library images come from the build. There is no comparison of trace output, child counts, timing or exception identity. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

The launcher starts OTP applications declared by the boot script. It does not invoke a console main. Standalone BEAM modules outside any application use on-demand loading. External runtime mode still delivers the library tree. Use a matching runtime and satisfy native OS dependencies. No automatic discovery of dynamically called applications, cross-compilation, hot upgrade or service installation. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

Local controller scope covers delivered applications. Kernel and stdlib satisfy bootstrap requirements. Application lists reflect local specifications. External dependencies need an installed provider. No distributed placement, coordinated application_starter phases across included applications, hot upgrade or full OTP boot protocol is claimed. Shutdown waits for the linked root, so a root trapping exits must cooperate. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

The SDK accepts a literal descriptor and literal configuration lists. It rebuilds the module list and validates dependency versions. The .NET host reads a build-time configuration snapshot for delivered applications. It supplies a limited set of missing lookups without starting callbacks. ERTS reads the exported files and handles its own application lifecycle. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

Console entry discovery is a .NET SDK convention. It does not start an OTP application or supervision tree. A Unified assembly can mix single-format modules. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

Startup-equivalent pruning can remove launch-time alternatives. The report cannot infer all dynamic uses. Blocked options have no savings estimate. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

The report describes the planned startup before command-line changes or dynamic registrations. Exported ERTS modules and .NET startup choices have separate rows. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

Delivery operates on whole assemblies. A mixed family includes both assemblies even when each module runs in just one format. A local project still supplies the formats it compiled. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Projects that do not expose OTP declarations contribute only the requirements of their selected dependencies. The host still needs explicit items for undeclared calls. A local project can differ from a released package if its version, evaluated conditions or available implementations have changed. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

Only packaged requirements for the selected target framework participate. Unpacked project declarations, older packages without manifests and dynamic module calls require explicit host items. Selecting a user implementation cannot synthesize a format absent from the referenced assemblies. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

The resolver uses startup requirements and static import data. Dynamic calls may require explicit roots. Automatic on_load staging, external dependencies and whole-application behavior remain separate checks. The host backend switch does not override OTP selections. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

BeamFile.Read returns structural declarations. A successful read does not establish that the loader can admit the instructions or that the module executes identically to ERTS. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

The console host invokes main/0 or main/1. OTP export produces ebin files and requires an external installation with dependencies. Moved CLR types require rebuilding existing binary consumers. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

The target passes retain the OTP optimizer and documentation changes. [165 shipped images](validation/part-2641/README.md) differ from the target output. For the runtime, erts_internal:cmp_term/4 is the built-in and the exact two-argument interface remains callable through the wrapper.

## Part 2642 - OTP candidate checks (before promotion)

The [candidate checks](validation/part-2642/README.md) distinguish provider stack locations from frozen fixture locations, worker stacks from evaluator stacks and shipped prebuilds from output of the installed compiler.

## Part 2641 - Runtime selection and target compiler differences

[OTP-29.2.1 differences](validation/part-2641/README.md) include four identical Code chunks with changed atom operands. Trusted BEAM startup can explicitly defer external imports to the registry, where missing calls raise undef. Strict selection remains the default.

## Part 2640 - Full OTP upgrade rehearsal

The [isolated upgrade audit](validation/part-2640/managed.json) found an absent erts_internal:cmp_term/4 and startup failures for code, io and dets under the tested dependency choices. Export presence alone does not verify behavior.

## Part 2639 - Isolated OTP update candidate

The staged OTP-29.2.1 comparison identifies a new cmp_term/4 primitive and a failure branch on put_record/6. Neither change is applied to the active runtime.

## Part 2636 - Domain constants

[All 10,745 cases](validation/part-2636-literals/README.md) passed. No change to OTP contracts or classifications.

## Part 2635 - Internal type names

[Internal type renames](validation/part-2632-types/README.md) change private CLR names visible to reflection and diagnostics. No Erlang semantic change is intended. External tools inspecting private names must use the new mapping.

## Part 2613 - Contributing

Use the [reporting checklist](../CONTRIBUTING.md#report-a-problem) to describe new discrepancies. Existing findings remain open.

## Part 2607 - Project guide

The example returns the same integer on both .NET paths. The Part 2605 differences remain open. See the [guide](project-guide.md) and [validation notes](changelog/0217.md).

## Part 2606 - CLR profile

The [profile](validation/part-2606/profile.md) uses four matching cases only. All previous differential failures remain.

## Part 2605 - Differential file execution

The [audit](validation/part-2605/audit.md) records default BEAM basename acceptance, C# on_load rejection, dependency resolution, Windows port errors and incomplete application startup in the selected hosts.

## Part 2604 - Managed CLI file input

The CLI and MSBuild ErlangSource now run the file pipeline. CompileModule still parses text without EPP. The file API enforces the module basename and applies supported transforms and lint.

## Part 2601 - Timeout accounting

The source-based mailbox checks include compilation in the outer time budget. The guest timeout and the cleanup assertions remain unchanged. Matching a release digest gives no additional runtime guarantees.

## Part 2600 - Signed zero in JSX

Both compiler outputs preserve negative zero. The [two JSX expectations](validation/part-2600-rebar/jsx-test.txt) use exact equality against positive zero. Keep OTP semantics.

## Part 2598 - Source rules and job state

The [build environment](../tools/Validation/Erlang.BeamCorpus/Inputs/recipes/windows.build.mk) supplies historical paths, seed compiler, target, wx availability and warning policy. The reader models selected make expressions without invoking a shell. Installation layout and generator staging still require source mapping.

## Part 2597 - Database and loader scope

The trusted transform path implements selected code operations for one private runtime. The ASN.1 host exchanges the protected set files emitted by asn1_db. ETS owner metadata and row order are not reproducible file content. Other table kinds, extended verification modes and arbitrary log recovery are outside these checks.

## Part 2596 — Compiler host limits

The compiler code path now handles late-bound remote module calls and successful and failed on-load callbacks. Cross-provider process dictionary state, cyclic initializer dependencies and hot replacement still need independent comparisons. This is a build-time loader in a private runtime. The ASN.1 path uses private file devices and ETS snapshots. Persistent database compatibility, every backend and arbitrary schemas remain unverified. Target recipes cover explicit overrides in four applications. Shared Windows flags, generated input preparation and install locations still depend on a distribution profile. [Measurement details](validation/part-2595-otp-inputs/README.md).

## Part 2594 — Source admission

The failed Windows jobs stopped before test execution. Updating input identities changes no Erlang semantics or runtime classifications.

## Part 2593 — Remaining scope after source-to-BEAM parity

There are no observed byte differences in the measured 1,366-file Windows OTP 29.1.1 release. The compiler uses the recorded Windows build environment, reachable translated passes and selected transform providers. The BER generator covers the exercised schema constructs. Arbitrary application build recipes, all ASN.1 options, unsupported transforms and complete diagnostic equivalence require additional inputs and tests. The separate managed-code generator has its own language coverage.

The [managed loader](validation/part-2593-compiler-passes/managed/summary.json) still lacks the complete driver primitive set for `erl_ddll`. In the isolated host, six on-load modules require additional services or native libraries. See the [audit](validation/part-2593-compiler-passes/audit/README.md) and [validation](validation/part-2593-compiler-passes/README.md).

## Earlier observations

Part 2592 still observes 27 differing files and one ERL003 rejection on 78 compact compiler inputs. The rejection occurs in release source preparation for a self-hosted transform. Width, allocation and branch differences overlap across functions. [Detailed evidence](validation/part-2592-pr150-validation/README.md).

Part 2591 restores the decoder and constructor placement contracts in the unprofiled emitter. The independent release pass experiment has a different compiler identity. Branch release equality still needs measurement after the merge. [Validation](validation/part-2591-frame-repair/README.md).

Part 2590 removes the witnessed source-form blocker for the prepared-host merl_transform path. The annotated forms match, but the release image differs: 17,852 bytes versus the 17,592-byte Windows reference. Code differs (4,487 versus 4,103 bytes); the remaining work includes allocation and flow. [Scoped validation](validation/part-2590-merl-transform/README.md).

Part 2589 removed 142 normalized Y references. The direct emitter still materializes some short-circuit booleans where OTP emits a branch. Matching normalized functions cover 958/2549 across 24 differing modules. [Validation](validation/part-2589-yregs/README.md).

Part 2529. 37 more functions now agree across all three modules. The negative again/1 fixture with an additional result field keeps the original value and still differs in instructions. [Validation](validation/part-2529-positioned-fields/README.md).

Part 2528. 36 tagged selections and the five remaining binary prefix loops now agree across the three modules. The negative open/1 fixture still differs in instructions. [Validation](validation/part-2528-tagged-prefix-calls/README.md).

Part 2527. 81 more functions now agree across all three modules. Five loops still require proof through the first member of a pair. [Validation](validation/part-2527-cursor-inputs/README.md).

Part 2526. Across the three modules 115 functions changed. The 29 open inputs now agree. The other 86 still need a bitstring proof before bit_size. The negative open/2 fixture retains the match error and still differs in instructions. [Validation](validation/part-2526-binary-prefix-fold/README.md).

Part 2525. 15 complete functions now agree across all three modules. [Validation](validation/part-2525-field-sequence/README.md).

Part 2524. 5 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2524-producer-spines/README.md).

Part 2523. 9 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2523-terminal-mapper-lines/README.md).

Part 2522. 14 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2522-generator-exits/README.md).

Part 2521. 5 complete functions now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2521-nested-mapper/README.md).

Part 2520. 17 complete functions now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2520-projected-list-cursors/README.md).

Part 2519. 1 complete function now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2519-mapper-calls/README.md).

Part 2518. 28 complete functions now agree in the six-module scope. Twelve generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2518-mapped-spine/README.md).

Part 2517. 21 complete functions now agree across all three modules. [Validation](validation/part-2517-byte-arms/README.md).

Part 2516. 115 complete functions now agree across all three modules. [Validation](validation/part-2516-length-arms/README.md).

Part 2515. 204 complete functions now agree across all three modules. [Validation](validation/part-2515-length-paths/README.md).

Part 2514. 15 complete functions now agree across all six modules. Twelve generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2514-cons-arms/README.md).

Part 2513. 15 complete functions now agree across all six modules. Twelve generated-only keys are listed separately from the reference denominator. [Validation](validation/part-2513-projected-arms/README.md).

Part 2512. Four lifted functions now match their reference instructions. The four enclosing functions still differ. The diagnostic includes 37 generated-only keys outside the reference denominator. [Validation](validation/part-2512-projection-captures/README.md).

Part 2511. route/3 now matches in the normalized comparison. [Validation](validation/part-2511-dynamic-tail-cycles/README.md).

Part 2510. The three versions gained 30, 35 and 37 normalized functions. [Validation](validation/part-2510-pair-lifetimes/README.md).

Part 2509. The previous json worker crash is fixed. The 112-way run/1 selection table matches OTP. An initial report assertion compared all selections in the fixture and failed. The separate step/2 behavior control still lacks two boolean selections. See the retained disassemblies. json still differs as a whole file. [Validation](validation/part-2509-guard-chains/README.md).

Part 2508. get_aes_salt/0 get_des_salt/0 now match in the normalized comparison. [Validation](validation/part-2508-projected-list/README.md).

Part 2507. terminate/2 now matches in the normalized comparison. [Validation](validation/part-2507-discarded-protection/README.md).

Part 2506. authenticate_outgoing/5 now matches in the normalized comparison. [Validation](validation/part-2506-call-result-join/README.md).

Part 2505. send_final_chunk/3 send_chunk/3 now match in the normalized comparison. [Validation](validation/part-2505-shared-fields/README.md).

Part 2504. transform/1 now matches in the normalized comparison. [Validation](validation/part-2504-keyed-field/README.md).

Part 2503. find_icon/1 now matches in the normalized comparison. [Validation](validation/part-2503-alternative-kills/README.md).

Part 2502. do_close/1 now matches in the normalized comparison. [Validation](validation/part-2502-branch-reader/README.md).

Part 2501. '-create_buttons/2-fun-5-'/3 now matches in the normalized comparison. [Validation](validation/part-2501-lifted-bindings/README.md).

Part 2500. '-init/1-fun-0-'/1 now matches in the normalized comparison. [Validation](validation/part-2500-prefix-result/README.md).

Part 2499. '-handle_cast/2-fun-1-'/2 now matches in the normalized comparison. [Validation](validation/part-2499-nested-predicate/README.md).

Part 2498. get_referenced_type/2 now matches in the normalized comparison. [Validation](validation/part-2498-nested-reference/README.md).

Part 2497. prepend_error/1 now matches in the normalized comparison. [Validation](validation/part-2497-projected-prefix/README.md).

Part 2496. term_to_string/1 now matches in the normalized comparison. [Validation](validation/part-2496-caught-payload/README.md).

Part 2495. '-do_filter_contents/4-lc$^0/1-0-'/2 '-do_filter_contents/4-lc$^1/1-1-'/2 now match in the normalized comparison. [Validation](validation/part-2495-mapped-suffix/README.md).

Part 2494. '-send_all/3-lc$^0/1-0-'/1 now matches in the normalized comparison. [Validation](validation/part-2494-checked-generator/README.md).

Part 2493. add_page/4 now matches in the normalized comparison. [Validation](validation/part-2493-retained-apply/README.md).

Part 2492. create_button/2 create_passive_checkbox/2 now match in the normalized comparison. [Validation](validation/part-2492-retained-builder/README.md).

Part 2491. find/1 format/3 now match in the normalized comparison. [Validation](validation/part-2491-branch-effects/README.md).

Part 2490. to_string/1 now matches in the normalized comparison. [Validation](validation/part-2490-guarded-conversion/README.md).

Part 2489. set_val/4 now matches in the normalized comparison. [Validation](validation/part-2489-retired-messages/README.md).

Part 2488. filter_actor/1 filter_user_actor/1 now match in the normalized comparison. [Validation](validation/part-2488-length-choice/README.md).

Part 2487. '-handle_info/2-lc$^0/1-0-'/1 now matches in the normalized comparison. [Validation](validation/part-2487-projected-calls/README.md).

Part 2486. try_encrypt/5 now matches in the normalized comparison. [Validation](validation/part-2486-dead-spills/README.md).

Part 2485. '-do_init/1-lc$^0/1-0-'/2 now matches in the normalized comparison. [Validation](validation/part-2485-branch-lists/README.md).

Part 2484. '-create_menu_item/5-lc$^0/1-0-'/1 now matches in the normalized comparison. [Validation](validation/part-2484-projected-reads/README.md).

Part 2483. insert_notifs/2 now matches in the normalized comparison. [Validation](validation/part-2483-saved-list-tests/README.md).

Part 2482. '-insert_notifs/2-lc$^0/1-0-'/1 now matches in the normalized comparison. [Validation](validation/part-2482-filtered-rows/README.md).

Part 2481. confirm/2 now matches in the normalized comparison. [Validation](validation/part-2481-joined-choices/README.md).

Part 2480. body/4 selective_decode1/2 now match in the normalized comparison. [Validation](validation/part-2480-carried-mapping/README.md).

Part 2479. footer/2 now matches in the normalized comparison. [Validation](validation/part-2479-projected-trim/README.md).

Part 2478. get_internal_help_doc/1 now matches in the normalized comparison. [Validation](validation/part-2478-branch-results/README.md).

Part 2477. '-handle_call/3-fun-0-'/2 handle_call/3 now match in the normalized comparison. [Validation](validation/part-2477-bif-products/README.md).

Part 2476. handle_call/3 handle_info/2 '-init/1-fun-4-'/1 now match in the normalized comparison. [Validation](validation/part-2476-retained-list-arguments/README.md).

Part 2475. ensure_tracer_module_loaded/2 now matches in the normalized comparison. [Validation](validation/part-2475-keyed-modules/README.md).

Part 2474. session_info/1 session_create/3 session_destroy/1 info/3 process/4 port/4 send/3 recv/3 function/4 now match in the normalized comparison. [Validation](validation/part-2474-inherited-errors/README.md).

Part 2473. do_parse_config/2 now matches in the normalized comparison. [Validation](validation/part-2473-record-options/README.md).

Part 2472. do_decode_msg/1 now matches in the normalized comparison. [Validation](validation/part-2472-binary-columns/README.md).

Part 2471. encode_msg/1 now matches in the normalized comparison. [Validation](validation/part-2471-tagged-bits/README.md).

Part 2470. decode_string/3 do_decode_strings/3 now match in the normalized comparison. [Validation](validation/part-2470-mode-scans/README.md).

Part 2469. host_to_string/1 now matches in the normalized comparison. [Validation](validation/part-2469-projected-series/README.md).

Part 2468. replace_val/3 '-do_parse_config/2-fun-0-'/2 now match in the normalized comparison. [Validation](validation/part-2468-shared-key-guards/README.md).

Part 2467. add_default_callbacks/1, decode_msg/1 and decode_options/1 now match in the normalized comparison. [Validation](validation/part-2467-terminal-fields/README.md).

Part 2466. code_character/1 and int16_to_hex/1 now match in the normalized comparison. [Validation](validation/part-2466-divided-ranges/README.md).

Part 2465. decode_error_code/1, encode_error_code/1 now match in the normalized comparison. [Validation](validation/part-2465-guarded-codes/README.md).

Part 2464. create_flex_panel/2 now matches in the normalized comparison. [Validation](validation/part-2464-offset-argument/README.md).

Part 2463. aes_decrypt/3, aes_encrypt/4, parse_config/1, clauses/2 now match in the normalized comparison. [Validation](validation/part-2463-outgoing-values/README.md).

Part 2462. to_xml/3 now matches in the normalized comparison. [Validation](validation/part-2462-branch-products/README.md).

Part 2461. The five-element tuple partition in to_xml/3 matches after rebasing its internal labels. The complete function still differs. [Validation](validation/part-2461-mapped-sequences/README.md).

Part 2460. The three-element tuple partition in to_xml/3 matches after rebasing its internal labels. The complete function still differs. [Validation](validation/part-2460-projected-products/README.md).

Part 2459. to_ref/1 now matches in the normalized comparison. [Validation](validation/part-2459-column-tails/README.md).

Part 2458. wrap_utype/3 now matches in the normalized comparison. [Validation](validation/part-2458-saved-products/README.md).

Part 2457. infer_module_app/1 set_arg_anns/3 now match in the normalized comparison. [Validation](validation/part-2457-record-replacements/README.md).

Part 2456. find/3 update/3 now match in the normalized comparison. [Validation](validation/part-2456-predicate-scans/README.md).

Part 2455. '-arg_anns/3-lc$^0/1-0-'/3 '-map/4-lc$^0/1-0-'/4 now match in the normalized comparison. [Validation](validation/part-2455-mapped-captures/README.md).

Part 2454. disconnect/1 terminate/2 now match in the normalized comparison. [Validation](validation/part-2454-projected-calls/README.md).

Part 2453. '-init/3-fun-0-'/2 now matches in the normalized comparison. [Validation](validation/part-2453-excluded-keys/README.md).

Part 2452. mod/1 now matches in the normalized comparison. [Validation](validation/part-2452-tuple-list-omission/README.md).

Part 2451. parse_event/7 now matches in the normalized comparison. [Validation](validation/part-2451-list-products/README.md).

Part 2450. parse_event/2 now matches in the normalized comparison. [Validation](validation/part-2450-arity-products/README.md).

Part 2449. change_pattern/1 now matches in the normalized comparison. [Validation](validation/part-2449-tail-success/README.md).

Part 2448. parse_seq_event/5 now matches in the normalized comparison. [Validation](validation/part-2448-tagged-products/README.md).

Part 2447. make_pattern/1 now matches in the normalized comparison. [Validation](validation/part-2447-constructor-runs/README.md).

Part 2446. old_ctp/1 old_tp/2 error_to_exit/1 now match in the normalized comparison. [Validation](validation/part-2446-tuple-inputs/README.md).

Part 2445. concat_tags/2 decode_strings/2 now match in the normalized comparison. [Validation](validation/part-2445-proven-tail-guards/README.md).

Part 2444. ensure_started/0 now matches in the normalized comparison. [Validation](validation/part-2444-arm-constants/README.md).

Part 2443. arg_descs/1 arg_name/1 arg_names/1 is_desc/1 is_name/1 range_desc/1 now match in the normalized comparison. [Validation](validation/part-2443-predicate-references/README.md).

Part 2442. get_connection/2 is_predefined/2 now match in the normalized comparison. [Validation](validation/part-2442-shared-columns/README.md).

Part 2441. get_socket_opts/3 set_socket_opts/3 now match in the normalized comparison. [Validation](validation/part-2441-apply-frames/README.md).

Part 2440. handle_headers/2 now matches in the normalized comparison. [Validation](validation/part-2440-rebuilt-pairs/README.md).

Part 2439. call/3 now matches in the normalized comparison. [Validation](validation/part-2439-local-selector/README.md).

Part 2438. init/3 now matches in the normalized comparison. [Validation](validation/part-2438-setup-delivery/README.md).

Part 2437. loop_it/4 now matches in the normalized comparison. [Validation](validation/part-2437-watched-exit/README.md).

Part 2436. start_it_old/4 now matches in the normalized comparison. [Validation](validation/part-2436-callback-replies/README.md).

Part 2435. start_it/4 now matches in the normalized comparison. [Validation](validation/part-2435-wrapped-options/README.md).

Part 2434. main_loop/2 now matches in the normalized comparison. [Validation](validation/part-2434-typed-mail/README.md).

Part 2433. handle_msg/2 now matches in the normalized comparison. [Validation](validation/part-2433-pending-answers/README.md).

Part 2432. kill_all_procs_1/3 now matches in the normalized comparison. [Validation](validation/part-2432-visit-counters/README.md).

Part 2431. get_child_i/3 prep_stop/2 relay_to_group_leader/2 now match in the normalized comparison. The initial preview missed prep_stop because staged nested lists rejected variable heads. Use the existing guarded self and variable operand reader. [Validation](validation/part-2431-retained-routes/README.md).

Part 2430. start_it_new/7 start_supervisor/3 start_the_app/5 now matches in the normalized comparison. [Validation](validation/part-2430-caught-groups/README.md).

Part 2429. call/2 now matches in the normalized comparison. [Validation](validation/part-2429-dual-marker/README.md).

Part 2428. init_loop/4 start_it/2 terminate_loop/2 now matches in the normalized comparison. [Validation](validation/part-2428-mail-columns/README.md).

Part 2427. ca/4 mk_caps/2 set_cap/2 now matches in the normalized comparison. [Validation](validation/part-2427-fold-columns/README.md).

Part 2426. build_CEA/5 rCEA/3 rCER/3 now matches in the normalized comparison. [Validation](validation/part-2426-joined-columns/README.md).

Part 2425. cap/2 ipaddr/1 vsa_apps/1 now matches in the normalized comparison. [Validation](validation/part-2425-guarded-callbacks/README.md).

Part 2424. '-bCER/2-lc$^0/1-0-'/2 bCER/2 capx_to_caps/2 cea_from_cer/2 map/3 now matches in the normalized comparison. [Validation](validation/part-2424-remote-columns/README.md).

Part 2423. vid/2 vsa/2 now matches in the normalized comparison. [Validation](validation/part-2423-singleton-alternatives/README.md).

Part 2422. The order change is only visible before normalization. Both original and generated function orders are in initial/order-diagnostic.log. [Validation](validation/part-2422-projected-order/README.md).

Part 2421. All 36 functions of ct_conn_log_h agree after normalization. The two nested generators precede their owning closure instead of following it. This changes AtU8, Code, FunT, LocT, Attr and Line. [Validation](validation/part-2421-nested-envelopes/README.md).

Part 2420. write_report/5 now matches in the normalized comparison. [Validation](validation/part-2420-guarded-record-forward/README.md).

Part 2419. write_report_with_header/6 now matches in the normalized comparison. [Validation](validation/part-2419-retained-columns/README.md).

Part 2418. write_error/5 now matches in the normalized comparison. [Validation](validation/part-2418-excluded-columns/README.md).

Part 2417. format_title/3 now matches in the normalized comparison. [Validation](validation/part-2417-finite-projection/README.md).

Part 2416. open_files/3 now matches in the normalized comparison. [Validation](validation/part-2416-grouped-record-fold/README.md).

Part 2415. do_open_files/2 now matches in the normalized comparison. [Validation](validation/part-2415-pair-accumulator/README.md).

Part 2414. The nested lookup now agrees. [Validation](validation/part-2414-nested-lookups/README.md).

Part 2413. The recursive formatting helper now agrees. [Validation](validation/part-2413-mapped-pairs/README.md).

Part 2412. Both aggregate consumers now agree. [Validation](validation/part-2412-projected-fields/README.md).

Part 2411. Both record enrichment functions now agree. [Validation](validation/part-2411-record-aliases/README.md).

Part 2410. The lifted fold callback and its parent now agree. [Validation](validation/part-2410-captured-difference/README.md).

Part 2409. identify/1 now agrees. [Validation](validation/part-2409-guarded-rows/README.md).

Part 2408. codec/2 now agrees. [Validation](validation/part-2408-pair-flow/README.md).

Part 2407. make/3 now agrees. [Validation](validation/part-2407-saved-closure/README.md).

Part 2406. is_path/1 now agrees. [Validation](validation/part-2406-nested-cells/README.md).

Part 2405. The imports/2 generator now agrees. [Validation](validation/part-2405-membership-projection/README.md).

Part 2404. vid/4 now agrees. [Validation](validation/part-2404-difference-dispatch/README.md).

Part 2403. merge/3 and v/4 agree. [Validation](validation/part-2403-key-append/README.md).

Part 2402. The helper names and call sites in diameter_make were compared independently of the file result. [Validation](validation/part-2402-singleton-traversals/README.md).

Part 2401. log_internal/2 now agrees. All 24 functions of logger_simple_h agree. [Validation](validation/part-2401-timed-monitor/README.md).

Part 2400. display/1 now agrees. [Validation](validation/part-2400-protected-pairs/README.md).

Part 2399. display_report/1 now agrees. [Validation](validation/part-2399-collection-dispatch/README.md).

Part 2398. display_date/1 now agrees. [Validation](validation/part-2398-tuple-append/README.md).

Part 2397. The recursive closure in replay_buffer/1 now agrees. [Validation](validation/part-2397-recursive-map-fields/README.md).

Part 2396. do_log/1 now agrees. [Validation](validation/part-2396-nested-map-defaults/README.md).

Part 2395. loop/2 now agrees. [Validation](validation/part-2395-receive-map-guards/README.md).

Part 2394. drop_msg/1 and update_buffer/2 now agree. [Validation](validation/part-2394-map-value-joins/README.md).

Part 2393. log/2 and display_log/1 now agree. [Validation](validation/part-2393-nested-map-paths/README.md).

Part 2392. cpc_receive/4 now agrees. All 29 normalized functions in erts_code_purger match. [Validation](validation/part-2392-recursive-mailbox/README.md).

Part 2391. handle_request/2 now agrees. [Validation](validation/part-2391-tagged-effects/README.md).

Part 2390. test_progress/4 now agrees. [Validation](validation/part-2390-monitor-joins/README.md).

Part 2389. do_finish_after_on_load/3 and cpc_make_requests/4 now agree. [Validation](validation/part-2389-guarded-cursor/README.md).

Part 2388. check_proc_code/4, cpc_sched_kill/2 and cpc_sched_kill_waiting/1 now agree. [Validation](validation/part-2388-counted-queue/README.md).

Part 2387. Both cpc_list_rm/2 and cpc_handle_down/2 agree. [Validation](validation/part-2387-field-proofs/README.md).

Part 2386. Both do_test_hard_purge/4 and do_test_soft_purge/4 agree. [Validation](validation/part-2386-notified-products/README.md).

Part 2385. All 29 normalized functions of pubkey_os_cacerts now agree. [Validation](validation/part-2385-fallback-lifetimes/README.md).

Part 2384. pubkey_os_cacerts:format_error/2 now agrees. [Validation](validation/part-2384-projected-map/README.md).

Part 2383. pubkey_os_cacerts:load/2 now agrees. [Validation](validation/part-2383-finite-retry/README.md).

Part 2382. ct_conn_log_h:pad0/2, pad_char_end/3 and logger_simple_h:pad/2 now agree. [Validation](validation/part-2382-length-continuations/README.md).

Part 2381. pubkey_os_cacerts:dir_or_file/1 and load/0 now agree. [Validation](validation/part-2381-disjoint-payloads/README.md).

Part 2380. pubkey_os_cacerts:load_from_files/1, its callback and its lifted comprehension now agree. The callbacks in decode_result/1 and load_win32/0 also agree. [Validation](validation/part-2380-protected-append/README.md).

Part 2379. pubkey_os_cacerts:load_from_file/1 and decode_result/1 now agree. [Validation](validation/part-2379-protected-sources/README.md).

Part 2378. diameter_capx:try_it/1 and diameter_make:make/4 now agree. [Validation](validation/part-2378-protected-calls/README.md).

Part 2377. diameter_capx:bcaps/2 now returns directly on the unchanged path and preserves the two saved values only on conversion. [Validation](validation/part-2377-projected-return/README.md).

Part 2376. Both traversal functions and the callback of ct_conn_log_h:terminate/2 now agree. [Validation](validation/part-2376-nested-rows/README.md).

Part 2375 requires the fresh reference on every successful receive path before skipping earlier messages. [Validation](validation/part-2375-map-watch/README.md).

Part 2374 preserves the ordinary matcher when the reply field is already bound. [Validation](validation/part-2374-send-continuations/README.md).

Part 2373 requires distinct message and result fields and an exhaustive proof of the pair returned by each producer. [Validation](validation/part-2373-product-sends/README.md).

Part 2372 joins all normal receive exits, including timeout results. Mixed returns retain the checked match. [Validation](validation/part-2372-receive-product-returns/README.md).

Part 2371 sinks only a fresh result projection. Repeated bindings, additional clauses or timeouts use existing paths. [Validation](validation/part-2371-projected-replies/README.md).

Part 2370 requires a single entry, no intervening branch and a dead length after the operation. [Validation](validation/part-2370-measured-arguments/README.md).

Part 2369 leaves guard and pattern reads of bound literals intact. A managed diagnostic on two earlier matching kernel images reported invalid literal terms. [Validation](validation/part-2369-dominating-literals/README.md).

Part 2368 retains the acquired value across request construction and reuses the expired try token for the failure result. [Validation](validation/part-2368-protected-resources/README.md).

Part 2367 limits the protected region to conversion and preserves the counter across that call. [Validation](validation/part-2367-indexed-conversion/README.md).

Part 2366 carries tuple shape and bounded integer fields through reverse only with closed callers and proven seeds. [Validation](validation/part-2366-reversed-pairs/README.md).

Part 2365 preserves fallback arguments across list reads and schedules suffix handling after the last failing test. [Validation](validation/part-2365-prefix-columns/README.md).

Part 2364 keeps the bound sender through the scan and shares a receive loop between successful and caught exits. [Validation](validation/part-2364-mailbox-paths/README.md).

Part 2363 retains pair checks for exported folds and propagates mask bounds through known state pairs. [Validation](validation/part-2363-paired-masks/README.md).

Part 2362 partitions tuple and atom keys and bounds normalized integer fields from the producer. [Validation](validation/part-2362-normalized-fields/README.md).

Part 2361 narrows tuple projections after tag tests and releases dead retry operands. [Validation](validation/part-2361-reply-retries/README.md).

Part 2360 intersects guard bounds and retains a length only across calls followed by a dependent test. [Validation](validation/part-2360-bounded-requests/README.md).

Part 2359 keeps the carrier live across binary construction and consumes it after the GC point. [Validation](validation/part-2359-projected-binaries/README.md).

Part 2358 requires a fresh writable seed on every nonrecursive edge. [Validation](validation/part-2358-receive-accumulator/README.md).

Part 2357 removes identity tests only with an exhaustive final clause. [Validation](validation/part-2357-protected-values/README.md).

Part 2356 propagates atom guards through record aliases and updates. [Validation](validation/part-2356-guarded-inputs/README.md).

Part 2355 splits ordered literal prefixes before planning terminal calls. [Validation](validation/part-2355-column-branches/README.md).

Part 2354 reuses the dead carrier register for a checked field. [Validation](validation/part-2354-record-selector/README.md).

Part 2353 shares matching return blocks after an arity dispatch. [Validation](validation/part-2353-tag-returns/README.md).

Part 2352 delays tuple projection and assigns simultaneous list spills in definition order. [Validation](validation/part-2352-live-projections/README.md).

Part 2351 shares tail projections across literal and wildcard singleton heads. [Validation](validation/part-2351-cons-branches/README.md).

Part 2350 separates early fields from fields whose first use follows an ordinary call. [Validation](validation/part-2350-field-destinations/README.md).

Part 2349 retains early reads for independent arguments without an existing stack home. [Validation](validation/part-2349-retained-tuple-arguments/README.md).

Part 2348 keeps a field before closure creation when it is captured. [Validation](validation/part-2348-delayed-call-fields/README.md).

Part 2347 retains the failure edge for an unknown short-circuit right operand. [Validation](validation/part-2347-projected-closure-inputs/README.md).

Part 2346 does not apply straight-line bitwise scheduling across guard exits. [Validation](validation/part-2346-bitwise-result-registers/README.md).

Part 2345 keeps unknown numeric operands and fallible line information intact. [Validation](validation/part-2345-guard-entry-order/README.md).

Part 2344 preserves the stack source beyond the first call and stops at any unrelated instruction. [Validation](validation/part-2344-copied-tuple-arguments/README.md).

Part 2343 distinguishes consumed and discarded sends. Strict patterns use their original mismatch path. [Validation](validation/part-2343-list-send-effects/README.md).

Part 2342 handles linear tuple argument chains and returned pairs. Branches and protected regions are excluded from this rewrite. [Validation](validation/part-2342-tuple-projection-lifetimes/README.md).

Part 2341 retains key failures and unknown map checks. The managed test decoder rejected an external fun literal accepted by ERTS. [Validation](validation/part-2341-recursive-map-inputs/README.md).

Part 2340 preserves failure for partial guards and unknown selectors. The failed nil test leaves hd fallible. [Validation](validation/part-2340-frameless-guard-inputs/README.md).

Part 2339 keeps existing checks and excludes dependent reads, intervening labels and live temporaries. [Validation](validation/part-2339-independent-tail-fields/README.md).

Part 2338 retains checks for a changed record tag, a conflicting handler return or an escaped target. [Validation](validation/part-2338-record-callers/README.md).

Part 2337 emits only the chosen closure, after the checks and calls supplying its environment. The public parser variant retains its dynamic checks. [Validation](validation/part-2337-selected-closures/README.md).

Part 2336 keeps tuple shape checks at exported entries and only discards throw stacks when caller handlers cover the throw. [Validation](validation/part-2336-signed-slice-options/README.md).

Part 2335 delays tuple projection until after callbacks and keeps the checked call when function arity is uncertain. [Validation](validation/part-2335-slice-producers/README.md).

Part 2334 uses ordinary append for an externally reachable accumulator. A closed call graph with fresh seeds permits destructive update. [Validation](validation/part-2334-writable-binary-folds/README.md).

Part 2333 keeps the exception reason live across list allocation until the error call. Nonmatching exceptions retain the original trace. [Validation](validation/part-2333-protected-arguments/README.md).

Part 2332 distinguishes proven binary input from a successful byte_size guard. The latter requires suffix alignment and restoration on failure. [Validation](validation/part-2332-fixed-binary-generators/README.md).

Part 2331 preserves ordinary calls inside generators when an explicit inline target is absent. [Validation](validation/part-2331-inline-generators/README.md).

Part 2330 tests the paired cons pattern before the residual length guards. Catch arguments include the checked subtraction and the length call. [Validation](validation/part-2330-protected-zip-loops/README.md).

Part 2329 retains the catch result in X0 until the last payload check so case_clause receives the full result. [Validation](validation/part-2329-protected-cursor-joins/README.md).

Part 2328 retains the tuple across append only when every producer returns the required width. The original input is available to the failure clause. [Validation](validation/part-2328-retained-tuple-appends/README.md).

Part 2327 retains the original list until the partition is selected. Only known boolean inputs allow the second mode to be implicit. [Validation](validation/part-2327-partitioned-cons-rows/README.md).

Part 2326 checks the mask before allocating. A conflicting tag invalidates its own size proof only. [Validation](validation/part-2326-masked-list-cursors/README.md).

Part 2325 retains tag checks when any successful producer can return a different tag of the same arity. [Validation](validation/part-2325-tagged-list-continuations/README.md).

Part 2324 projects the caught reason after the tag test. The normal arm keeps X0 intact. [Validation](validation/part-2324-caught-reason-selection/README.md).

Part 2323 retains the original head on failed singleton tests. Ordered producers use exact equality before arithmetic ordering. [Validation](validation/part-2323-counted-head-selection/README.md).

Part 2322 keeps errors on the first bitwise operation and only annotates later uses of its input as integers. [Validation](validation/part-2322-measured-call-arguments/README.md).

Part 2321 only narrows a positive length to an inclusive integer lower bound. Other numeric inputs retain strict comparisons and integer zero patterns. [Validation](validation/part-2321-forwarded-length-bounds/README.md).

Part 2320 restricts position bounds to closed entry paths with a nonnegative seed. Open calls still accept arbitrary terms. [Validation](validation/part-2320-measured-list-offsets/README.md).

Part 2319 retains eager side effects even if the first boolean is false. Failed head patterns skip a row, while a checked field access can throw. [Validation](validation/part-2319-eager-predicate-loops/README.md).

Part 2318 does not reorder overlapping tuple arms and retains the distinction between a closed list and an unused tail. [Validation](validation/part-2318-tuple-list-dispatch/README.md).

Part 2317 only folds a failed match into a literal when all failing returns agree. An effectful argument precedes any subsequent record exception. [Validation](validation/part-2317-nested-maybe-results/README.md).

Part 2316 retains invariant arguments and the list tail across failing maybe matches. Only a proven binary return justifies strengthening numeric equality. [Validation](validation/part-2316-maybe-list-continuations/README.md).

Part 2315 retains badarg for an unknown left operand. Only a proven boolean return can skip that edge. [Validation](validation/part-2315-sibling-closure-lists/README.md).

Part 2314 retains the producer on a failed pair match and the unmodified selector on a case failure. [Validation](validation/part-2314-delayed-record-reads/README.md).

Part 2313 requires all callers to constrain the guard column. A reconstructed pair can reuse its original register when the tag and payload agree. [Validation](validation/part-2313-closed-guard-directions/README.md).

Part 2312 tests a single complex literal as a unit and keeps selector projections available for the failure path. [Validation](validation/part-2312-literal-record-fields/README.md).

Part 2311 keeps the original tail for a failed second match and stages both record updates before either side effect. The OTP identifier join includes reference in the encoded mask. [Validation](validation/part-2311-record-stack-joins/README.md).

Part 2310 preserves the whole lookup result on failed matches. Safe function calls depend on all incoming edges. [Validation](validation/part-2310-record-callback-dispatch/README.md).

Part 2309 keeps the accepted payload after remove_message and validates the captured owner and the bound receive field. [Validation](validation/part-2309-captured-receive-tails/README.md).

Part 2308 uses the union of pid and port at the common node call. Paired projections require a proven record return and two nested pairs. [Validation](validation/part-2308-projected-record-pairs/README.md).

Part 2307 keeps the original selector in X0 for wrong tags, while a default payload and a failed lookup can share a return. [Validation](validation/part-2307-nested-tagged-alternatives/README.md).

Part 2306 uses a returned whole-value alias only on the matched edge. Unknown external results still require the original match. [Validation](validation/part-2306-tuple-result-flow/README.md).

Part 2305 replaces a temporary with a swap only with a proven dead slot. Longer proper prefixes still call append. [Validation](validation/part-2305-trimmed-arguments/README.md).

Part 2304 retains the second tuple across calls and keeps repeated bindings in the general matcher. [Validation](validation/part-2304-tuple-field-lists/README.md).

Part 2303 specializes a lookup only after proving both the sentinel and arity of all returning tuples. [Validation](validation/part-2303-guarded-state-traversal/README.md).

Part 2302 keeps the raw exception across the reporting call and checks the result before cleanup inside the protected region. [Validation](validation/part-2302-reported-callbacks/README.md).

Part 2301 keeps depth as a separate live value across independent visits. A local boolean proof removes only the unreachable case failure. [Validation](validation/part-2301-depth-walk/README.md).

Part 2300 keeps the same-tag retry until both state and payload match. A shared predecessor prevents destructive transfer. [Validation](validation/part-2300-nested-state-fallback/README.md).

Part 2299 projects a common child only after the arity test and preserves original children until reconstruction completes. [Validation](validation/part-2299-recursive-record-visitors/README.md).

Part 2298 preserves the case_clause value for non-maps and the process dictionary side effect before a failing map update. [Validation](validation/part-2298-record-map-lifetimes/README.md).

Part 2297 requires a concrete proper list producer and checks each returning edge before typing a projected caller input. [Validation](validation/part-2297-fold-remainder/README.md).

Part 2296 retains unknown initial values for a possibly empty fold. The map proof applies only to the tested operand. [Validation](validation/part-2296-map-fold-edges/README.md).

Part 2295 keeps evaluated arguments before default calls. The tuple carrier can only be overwritten on its final read. [Validation](validation/part-2295-record-products/README.md).

Part 2294 uses the exact pair or error result of maps:take/2 only for direct calls. Invalid maps still raise. [Validation](validation/part-2294-take-edges/README.md).

Part 2293 expands bounded linear call templates and constructors with nullary default calls. Unknown tuple producers retain their checks. [Validation](validation/part-2293-release-inlining/README.md).

Part 2292 retains the second pair across effects and eliminates accumulator slots only with a closed empty-input proof. [Validation](validation/part-2292-joined-projections/README.md).

Part 2291 removes the final atom comparison only after checking all calls including recursive paths and rejecting exported or captured targets. [Validation](validation/part-2291-callback-tables/README.md).

Part 2290 retains a tuple across a call when its trailing fields survive together. Unknown producer arity still requires a match. [Validation](validation/part-2290-tagged-streams/README.md).

Part 2289 retains the failure context across catch and projects a shared pair only after arity validation. Stack-free throw requires the caller proof. [Validation](validation/part-2289-retained-call-arguments/README.md).

Part 2288 consumes the second list element only on success. Integer depth annotations require a closed set of integer seeds and arithmetic updates. [Validation](validation/part-2288-nested-character-scans/README.md).

Part 2287 joins equivalent guard outcomes and uses exact exclusions only for exact inequality. A retained cursor alias keeps the original list live. [Validation](validation/part-2287-guarded-character-scans/README.md).

Part 2286 schedules projections and state updates by reply shape. Only proven product paths may use the typed receiver. Distinct match errors preserve the triggering expression. [Validation](validation/part-2286-state-dispatch/README.md).

Part 2285 ends protection before validating the reply and reuses the expired handler slot. Only the successful PID guard supplies a typed update. [Validation](validation/part-2285-protected-record-updates/README.md).

Part 2284 preserves the failed case value when a record field is neither true nor false. Record fold proofs require the empty path and every successful reducer. [Validation](validation/part-2284-guarded-replies/README.md).

Part 2283 sinks tuple projections to their first use and reuses the dead input for the last projection. Exported entries retain shape checks. [Validation](validation/part-2283-record-exits/README.md).

Part 2282 allocates for values live across try and trims dead inputs on the caught edge. Unmatched replies produce try_clause after try_end. [Validation](validation/part-2282-protected-choices/README.md).

Part 2281 tracks the reference over a closed relay and clears it after the independent PID arm. The receive loop may not skip older PID messages. [Validation](validation/part-2281-signal-choices/README.md).

Part 2280 uses the newly created monitor reference to skip stale messages only when the sole successful receive arm checks that reference. [Validation](validation/part-2280-monitored-return/README.md).

Part 2279 selects command tags before testing the record. Missing tags still hit function_clause and invalid records keep per-arm failure locations. [Validation](validation/part-2279-option-rows/README.md).

Part 2278 reuses a dying tuple register when every fallback ignores the carrier. An effect chain may have only one ordinary nested call per step. Multiple simultaneous results remain on the general path. [Validation](validation/part-2278-tagged-effects/README.md).

Part 2277 retains the original tail for case_clause and the exact chunk for badmatch. Cursor restoration precedes each variable length read. [Validation](validation/part-2277-counted-tails/README.md).

Part 2276 removes tuple tests in closed consumers only when all incoming paths check the same alias. Escaped targets retain failure paths. [Validation](validation/part-2276-checked-carriers/README.md).

Part 2275 delays the product until after recursion while preserving conversion order. A direct badmatch needs no temporary slot if the normal successor overwrites it immediately. [Validation](validation/part-2275-delayed-input-products/README.md).

Part 2274 projects only the required heads along a common list prefix and keeps the final element alive across the membership predicate. [Validation](validation/part-2274-list-apply-alternatives/README.md).

Part 2273 keeps the key and list across the producer call, discards both after constructing the callback and requires closed caller evidence before removing a cons test. [Validation](validation/part-2273-captured-reductions/README.md).

Part 2272 partitions tuple arities before frame allocation, preserving the original selector for the catch-all. A protected read and the later update each retain their own badrecord location. [Validation](validation/part-2272-variant-continuations/README.md).

Part 2271 keeps the message available until a row commits, including failure of a guard on a saved record. A proven boolean predicate permits a two-way branch. [Validation](validation/part-2271-receive-route-columns/README.md).

Part 2270 keeps the handler active only for the protected call. A failed result test outside the handler preserves try_clause. [Validation](validation/part-2270-protected-tail-entry/README.md).

Part 2269 reuses a dead capture slot for the spawned PID, retains the recipient across both exits and applies integer guard refinement only with proven seeds and a decrement back edge. [Validation](validation/part-2269-spawn-wait-lifetimes/README.md).

Part 2268 places record checks after earlier effects, preserves badarg for nonboolean results and drops the last saved field only after projection. [Validation](validation/part-2268-record-use-order/README.md).

Part 2267 checks the entire nested shape before overwriting a case selector. Only a proven fresh producer on every emitted edge allows a destructive update. [Validation](validation/part-2267-nested-variant-rows/README.md).

Part 2266 shares a continuation for a discarded guarded local call and atom fallback. Entry registers are used only before any prior effects. [Validation](validation/part-2266-guarded-effect-joins/README.md).

Part 2265 keeps literal tests ahead of implicit equality guards, delays result extraction and releases dead Y slots only on the timeout continuation. [Validation](validation/part-2265-receive-columns/README.md).

Part 2264 reuses the consumed carrier for nested tuple construction only when the projected register dies and the pair is no longer needed. [Validation](validation/part-2264-projected-pair-exits/README.md).

Part 2263 retains the original list on rejection, substitutes a proven literal after the head test and saves the recursive tail directly. [Validation](validation/part-2263-list-column-lifetimes/README.md).

Part 2262 keeps a record proof across calls when the binding is unchanged. The final queue update retains a single Y slot. [Validation](validation/part-2262-shared-record-continuations/README.md).

Part 2261 preserves function_clause before selecting a record and badrecord after a matching tag. Only a proven source projection uses the shared record update plan. [Validation](validation/part-2261-tagged-field-updates/README.md).

Part 2260 distinguishes incoming arguments from call results in Y assignment. A call between the nil test and tuple construction still needs a saved result. [Validation](validation/part-2260-retained-tuple-roots/README.md).

Part 2259 moves a shared line past a safe call to the throwing operation and limits Y reordering to straight-line regions ending in full trim or exit. [Validation](validation/part-2259-saved-constructor-inputs/README.md).

Part 2258 keeps dictionary hits outside the miss frame and preserves the original map across failed projection guards. A missing maps:get/3 key uses the proven constant default. [Validation](validation/part-2258-terminal-lookups/README.md).

Part 2257 requires binary producers on all private entry edges and integer-preserving offset recursion. Exported inputs retain guards. [Validation](validation/part-2257-offset-scans/README.md).

Part 2256 preserves the list tail through tuple allocation and rejects unproven captures. [Validation](validation/part-2256-callback-options/README.md).

Part 2255 retains the entire case selector until all list and tuple checks succeed and compares atom names by value. [Validation](validation/part-2255-continuation-rows/README.md).

Part 2254 retains the incoming cons if a fallback can observe it and uses an untyped comparison only for two proven return atoms. [Validation](validation/part-2254-guarded-streams/README.md).

Part 2253 keeps replies sent before monitor creation eligible for selective receive. Require closed argument proofs to specialize private calls. [Validation](validation/part-2253-correlated-dispatch/README.md).

Part 2252 requires numeric proof through private callers before adding a type to the counter. [Validation](validation/part-2252-counted-transfers/README.md).

Part 2251 requires a closed incoming pair proof before removing timer tuple checks. [Validation](validation/part-2251-deferred-transfers/README.md).

Part 2250 retains checks for exported consumers and producers with another tuple tag. [Validation](validation/part-2250-closed-result-edges/README.md).

Part 2249 requires a binary or a single proven tuple shape for simplifying guarded result tests. [Validation](validation/part-2249-binary-state-choices/README.md).

Part 2248 retains the discriminator test for an exported function and respects map failure order. [Validation](validation/part-2248-shared-state-writes/README.md).

Part 2247 keeps the process query inside the effect branch and consumes the raw stack trace before retrieving the handler setting. [Validation](validation/part-2247-protected-effects/README.md).

Part 2246 requires different tuple arities for the failure alternatives before removing a tag test. [Validation](validation/part-2246-variant-map-transfers/README.md).

Part 2245 uses closed caller map evidence. The child map is checked after evaluating the local call. [Validation](validation/part-2245-nested-map-transfers/README.md).

Part 2244 separates repeated local names in immediate effects. Outer bindings still require equality. [Validation](validation/part-2244-private-bindings/README.md).

Part 2243 proves a binary remainder after earlier alternatives consume all competing tags. [Validation](validation/part-2243-shared-prefix/README.md).

Part 2242 uses the bit_size success edge for a known match context. The input stays live for badmatch. [Validation](validation/part-2242-dynamic-suffix/README.md).

Part 2241 keeps the original tuple check for an exposed parameter and the badmatch edge for unknown callback results. [Validation](validation/part-2241-measured-list-folds/README.md).

Part 2240 tests the map before allocation and reads every projected field before replacing the source. [Validation](validation/part-2240-map-continuations/README.md).

Part 2239 tracks binary result fields across matching branches. Union operands that cannot be proven binary retain the generic check. [Validation](validation/part-2239-clamped-sizes/README.md).

Part 2238 retains the original arguments through size guard failures, including nonbinary inputs. [Validation](validation/part-2238-guarded-sizes/README.md).

Part 2237 retains the original callback value through diagnostics and handles failed arithmetic guards on the second pair edge. [Validation](validation/part-2237-measured-products/README.md).

Part 2236 uses a successful length guard to establish proper list input. A binary guard dominates byte_size and the index addition. [Validation](validation/part-2236-caught-list-folds/README.md).

Part 2235 preserves field demand and fallthrough order on guard failure before allocating branch frames. [Validation](validation/part-2235-guarded-record-alternatives/README.md).

Part 2234 uses a dominating successful match as a record proof on local calls and retains badrecord for unproven inputs. [Validation](validation/part-2234-forwarded-record-updates/README.md).

Part 2233 retains a function-clause failure on empty or improper input and requires a proven positive counter before specializing numbered list branches. [Validation](validation/part-2233-numbered-list-branches/README.md).

Part 2232 reuses a released handler slot for the whole caught value and preserves it on failed guards. Nested handlers remain outside this trim proof. [Validation](validation/part-2232-caught-pairs/README.md).

Part 2231 elides the final tag comparison only when all successful local returns are covered by the two tags. [Validation](validation/part-2231-tagged-transfers/README.md).

Part 2230 can retire the carrier at its final projection on guarded and unguarded exits. A repeated binding keeps the exact test. [Validation](validation/part-2230-record-carriers/README.md).

Part 2229 preserves an independent field read when the old outgoing register is still live. [Validation](validation/part-2229-outgoing-tuples/README.md).

Part 2228 forwards copies only while the original register is live after frame scheduling. The producer and consumer may still differ in other functions. [Validation](validation/part-2228-live-entry-copies/README.md).

Part 2227 partitions disjoint request heads before frame allocation and checks the short-circuit input independently of the pair proof. [Validation](validation/part-2227-partitioned-replies/README.md).

Part 2226 keeps failing preparation outside the handler and preserves the original reason and trace after successful cleanup. [Validation](validation/part-2226-protected-record-folds/README.md).

Part 2225 retains tuple checks on open inputs and releases projected fields only after their last read. [Validation](validation/part-2225-projected-callbacks/README.md).

Part 2224 keeps unproven exports untyped and drops outer facts for shadowed generator names. The private probe still differs in constant argument propagation. [Validation](validation/part-2224-cons-send-inputs/README.md).

Part 2223 preserves the badarg path for unknown predicates and numeric equality for numeric literals. [Validation](validation/part-2223-comparison-effects/README.md).

Part 2222 keeps ordinary updates for public, escaped or shared arguments. Record aliases captured by callbacks do not qualify. [Validation](validation/part-2222-record-transfers/README.md).

Part 2221 preserves the length error edge for improper lists and the original stack save across a register exchange. [Validation](validation/part-2221-short-lived-call-results/README.md).

Part 2220 preserves entry checks on shadowed or unknown arguments and orders loads before stack relocation. [Validation](validation/part-2220-captured-pair-facts/README.md).

Part 2219 keeps X0 live until the result has been copied, then sorts contiguous stack loads. Projected arguments can reuse unmodified incoming values. [Validation](validation/part-2219-stack-call-scheduling/README.md).

Part 2218 keeps badmap separate from a missing key and retains the record guard on open inputs. [Validation](validation/part-2218-record-map-folds/README.md).

Part 2217 keeps a case failure for an unknown predicate result and separates disjoint atom and tuple branches before allocation. [Validation](validation/part-2217-record-fold-branches/README.md).

Part 2216 moves a zero-argument BIF result to X0 only when the complete rotation is proven and the next instruction is a tail call. [Validation](validation/part-2216-tail-copy-cycles/README.md).

Part 2215 requires a full local boolean proof to remove bad_filter for direct predicate calls. Comparisons preserve numeric equality. [Validation](validation/part-2215-captured-filter-frames/README.md).

Part 2214 only removes outer pair and nil tests for a direct maps:to_list/1 result. Arbitrary outer sources retain the original checks. [Validation](validation/part-2214-nested-map-generators/README.md).

Part 2213 orders saved inputs and closures in two-root straight-line frames. Partial trims, branch joins and sequential argument copies are excluded. [Validation](validation/part-2213-entry-closure-arguments/README.md).

Part 2212 removes a slot after its last outgoing load only if the continuation has no more Y accesses. Chains with joins or later reads retain the old path. [Validation](validation/part-2212-last-stack-argument/README.md).

Part 2211 limits projection to proven terminal tuple shapes. Prefix slots used only on sibling paths no longer trigger a synthetic trim. Other modules still differ. [Validation](validation/part-2211-pair-case-continuations/README.md).

Part 2210 tracks private mask updates and preserves the public fallback. Scheme selection and nested query and error returns still differ. [Validation](validation/part-2210-private-state-scans/README.md).

Part 2209 retains checks for unknown return shapes and falls back on prefix overlaps. Nested host and credential branches still differ. [Validation](validation/part-2209-projected-tail-calls/README.md).

Part 2208 limits omitted tests to proven local inputs. The original cursor stays available on unmatched scan input. Nested pair dispatch and prefix sharing still differ. [Validation](validation/part-2208-ordered-scan-guards/README.md).

Part 2207 retains untyped operands for exported and mixed callers. The FTP reader still differs in control flow. [Validation](validation/part-2207-masked-input-ranges/README.md).

Part 2206 proves the captured integer width and byte alignment for unfiltered generators on a known proper list. Open inputs keep generator validation. [Validation](validation/part-2206-dynamic-segments/README.md).

Part 2205 limits omitted tests to proven local inputs. Address comprehension helpers are still missing in the direct output. [Validation](validation/part-2205-closed-scalar-domains/README.md).

Part 2204 restores binary arguments on error. Other binary patterns still materialize a frame and preserve more values than OTP. [Validation](validation/part-2204-fixed-codec-positions/README.md).

Part 2203 limits tuple tag elimination to proven local producers. Unknown inputs keep the tag and map checks. General SSA allocation is incomplete. [Validation](validation/part-2203-checked-product-dispatch/README.md).

Part 2202 preserves exceptions from length on an improper list. The code purger request handler still places its frame earlier than OTP. [Validation](validation/part-2202-guarded-type-proofs/README.md).

Part 2201 preserves the pre-sort order during swap selection and combines callback and closure failure stubs. Observations cover only selected doclet rejection and independent programs. [Validation](validation/part-2201-checked-list-producers/README.md).

Part 2200 removes a redundant join clear for an already retired list root. Transport checks cover invalid inputs and leave network operations untested. [Validation](validation/part-2200-record-guard-forwarding/README.md).

Part 2021 preserves the typed register annotation during protected list result compaction. The regenerated scanner matches the entire reference file and its selected execution results. [Validation](validation/part-2021-typed-catch-results/README.md).

Part 2020 matches the pinned complete choose/2 instruction sequence in the projected terminal case fixture. Whole-file and native execution evidence is measured separately. [Validation](validation/part-2020-terminal-case-projections/README.md).

Part 2019 retains the guarded tail call return-address frame while removing the argument Y spill. Three frame gaps narrow and one normalized function matches. The final scoped whole-file statuses are preserved. [Validation](validation/part-2019-entry-argument-roots/README.md).

Part 2018 compacts checked tuple projection frames across joins with a proved GC root prefix. Five absolute frame width differences narrow. The 12 changed normalized bodies and all measured whole-file statuses retain their equality classification. [Validation](validation/part-2018-checked-heap-roots/README.md).

Part 1989 records five restored physical frame vectors. The 48 normalized gains and raw outcomes are measured separately. [Repository evidence](validation/part-1989-repository-gate/README.md).

Part 1989 records compiler, raw frame, normalized instruction, loader and native behavior outcomes independently. [Evidence](validation/part-1989/README.md).

Part 1988 separates the new complete match ct_config_xml from the other 17 normalized gains and the measured physical frame cohort. [Repository evidence](validation/part-1988-repository-gate/README.md).

Part 1988 records ordered generated helper keys and physical stack widths alongside raw and behavioral outcomes. [Evidence](validation/part-1988/README.md).

Part 1987 measures actual physical SNMP width recovery as True. Raw image, instruction, frame and behavior results are tracked separately. [Evidence](validation/part-1987/README.md).

Part 1986 measured 4 normalized function gains and 0 losses, with native argument, XML guard and positioned binary observations. [Evidence](validation/part-1986/README.md).

Part 1985 closes the admitted dead checked tuple definitions and the diameter header allocation. Two prim_zip widths and the ordinal zero compile helper remain open. [Evidence](validation/part-1985/README.md).

The Part 1983 lifecycle fixture corrections await the owned dispatcher and externally observable logger cancellation. All 10,383 tests and the independent native gates passed. [Repository evidence](validation/part-1983-repository-gate/README.md).

Part 1984 removes two guarded binary frames and emits one previously absent helper identity. [Evidence](validation/part-1984/README.md).

Part 1983 recorded 55 normalized body gains, 0 losses and separately measured raw file equality. [Evidence](validation/part-1983/README.md).

Part 1982 measured 13 normalized function gains and 0 losses with raw comparison and native load admission reported separately. [Evidence](validation/part-1982/README.md).

Part 1981 measured 21 normalized function gains and 0 losses. The confirmed wide-frame and native outcomes use the identified candidate bytes. [Evidence](validation/part-1981/README.md).

Part 1980 gained one raw module and 25 normalized functions. The remaining shared differences are led by frame liveness and pure projections before allocation. [Evidence](validation/part-1980/README.md).

Part 1978 reports 6 normalized function gains and 0 losses, with the 212 known frame widths restored. [Evidence](validation/part-1978/README.md).

Part 1977 records 9 normalized function gains and 212 functions with a greater allocation distance from pinned OTP. [Evidence](validation/part-1977/README.md).

Part 1976 gains 125 normalized functions with zero normalized losses. [Evidence](validation/part-1976/README.md).

Part 1965 gains 3 normalized functions with zero normalized losses. [Evidence](validation/part-1965/README.md).

Part 1964 gains 13 normalized functions with zero normalized losses. [Evidence](validation/part-1964/README.md).

Part 1963 gains 11 normalized functions with zero normalized losses. [Evidence](validation/part-1963/README.md).

Part 1962 gains 14 normalized functions with zero normalized losses. [Evidence](validation/part-1962/README.md).

Part 1961 gains 5 normalized functions with zero normalized losses. [Evidence](validation/part-1961/README.md).

Part 1960 gains 15 normalized functions with zero normalized losses. [Evidence](validation/part-1960/README.md).

Part 1959 gains 36 normalized functions with zero normalized losses. [Evidence](validation/part-1959/README.md).

Part 1958 gains 23 normalized functions with zero normalized losses. [Evidence](validation/part-1958/README.md).

Part 1957 restores both private-argument instruction matches and records byte identity, normalized instructions and native behavior separately. [Evidence](validation/part-1957/README.md).

Part 1956 identifies two inherited private argument emission regressions in make_var/1 and lists_foldl_reverse/2. The raw image count gains three and loses zero against Part 1953. [Evidence](validation/part-1956/README.md).

Part 1955 preserves original exception evidence for checked empty record updates and a raw literal-dispatch difference in erl_bifs. [Evidence](validation/part-1955/README.md).

Part 1954 finds 29 normalized gains, one closure capture-order loss and one executable line table loss in ssl_crl_hash_dir. [Evidence](validation/part-1954/README.md).

Part 1953 gains 81 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1953/README.md).

Part 1952 gains 88 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1952/README.md).

Part 1951 gains 23 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1951/README.md).

Part 1950 gains 85 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1950/README.md).

Part 1949 gains 20 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1949/README.md).

Part 1948 gains 18 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1948/README.md).

Part 1947 gains 28 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1947/README.md).

Part 1946 gains 32 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1946/README.md).

Part 1945 gains 35 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1945/README.md).

Part 1944 gains 11 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1944/README.md).

Part 1943 gains 62 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1943/README.md).

Part 1942 gains 175 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1942/README.md).

Part 1941 gains 394 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1941/README.md).

Part 1940 gains 899 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1940/README.md).

Part 1939 gains 20 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1939/README.md).

Part 1938 gains 261 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1938/README.md).

Part 1937 gains 37 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1937/README.md).

Part 1936 gains 487 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1936/README.md).

Part 1935 gains 93 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1935/README.md).

Part 1934 gains 25 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1934/README.md).

Part 1933 gains 21 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1933/README.md).

Part 1932 gains 14 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1932/README.md).

Part 1931 gains 28 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1931/README.md).

Part 1930 gains 16 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1930/README.md).

Part 1929 gains 27 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1929/README.md).

Part 1928 records invalid local call targets in the held asn1ct image. The native cases that passed only covered other paths. [Held evidence](validation/part-1928/README.md).

Part 1927 gains 11 normalized function matches and loses 0. Raw files and runtime behavior remain separate measurements. [Evidence](validation/part-1927/README.md).

Part 1926 gains 197 normalized function matches and loses 0. Native outcomes, instruction shapes and whole-file equality remain independently measured. [Evidence](validation/part-1926/README.md).

Part 1925 gains 131 normalized function matches and loses 0. Exact files and observations remain separately measured. [Evidence](validation/part-1925/README.md).

Part 1924 gains 61 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies pure recursive list mapping, retained tuple list frames, named default fields and guarded closure definition order. [Evidence](validation/part-1924/README.md).

Part 1923 gains 241 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies guarded receive frames, dependent call arguments, protected wx lists and lifted ASN.1 closures. [Evidence](validation/part-1923/README.md).

Part 1922 gains 146 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies binary positions, computed sizes and padding, named defaults and protected saved calls. [Evidence](validation/part-1922/README.md).

Part 1921 gains 228 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies guarded-call projection after argument scheduling, lifetime-aware stack initialization, final atom use and linked generated closures. [Evidence](validation/part-1921/README.md).

Part 1920 gains 49 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies closed generated defaults, checked bitmap argument overloads, variable match ownership and deferred closure entries. [Evidence](validation/part-1920/README.md).

Part 1919 gains 152 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies closed field dispatch, required-prefix frames, checked receivers and positioned binary operand facts. [Evidence](validation/part-1919/README.md).

Part 1918 gains 78 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies nested branch failures and liveness, decoder frames, generated local definition order and checked receiver and environment ownership. [Evidence](validation/part-1918/README.md).

Part 1917 gains 11 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies callback option guards, specialized ASN.1 construction, proper list-source proofs and retained float rounding. [Evidence](validation/part-1917/README.md).

Part 1916 gains 59 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent selection verifies nested tagged dispatch, bit-string encoding, floating conversions and wrong environment references. [Evidence](validation/part-1916/README.md).

Part 1915 gains 38 normalized function matches and loses 0. Exact file and execution observations stay separate. The permanent test selection verifies closed-nonnumeric comparisons, order-sensitive ingress and independent result ownership. [Evidence](validation/part-1915/README.md).

Part 1914 gains 93 normalized function matches and loses 0. Exact file and execution observations stay separate. The independent scalar group eliminates 93 generic instructions across 46 images. [Evidence](validation/part-1914/README.md).

Part 1913 gains 53 normalized function matches and loses 0. Exact file and execution observations stay separate. The nil group eliminates 584 generic instructions across 210 independently changed images. [Evidence](validation/part-1913/README.md).

Part 1912 gains 156 normalized function matches and 20 raw section matches. One frame distance increases and ct_config_plain loses exact ExpT while gaining exact LocT. Neither module-state metrics nor runtime behavior are inferred from normalization. [Release evidence](validation/part-1912/README.md).

Part 1911 adds 131 normalized matches. The linked source keeps FTP receive selection, Diameter arithmetic evaluation and Megaco child ownership. Independent source captures native effect order and failure stacks. Source-known NIF entry points are excluded from the closed binary continuation proof. [Release evidence](validation/part-1911/README.md).

Part 1910 eliminates 147 normalized function-body differences and keeps all prior exact bodies. Checked record slots are cleared only after call arguments are rooted, and the cold block order retains the same failing expressions. The wx test exercises local stubs and the Megaco test uses loopback. [Release report](validation/part-1910/README.md).

Part 1909 yields 64 normalized function-body gains and 0 losses. Checked records retain their failure site and final projected value. Native fixtures reproduce terminal list effect and Xmerl match precedence. The SSH differential uses local process stubs with no network sessions. [Release report](validation/part-1909/README.md).

Part 1908 verifies four additional complete release images and 368 normalized function bodies. The catch branch retains original effects and failure operands. Native ASN.1 branches preserve decoder sizes and typed guards. The original test adapter failures and the exact compiler-preserving correction are retained in the same release report. [Native and focused results](validation/part-1908/README.md).

Part 1907 confirms raw KEM and the SNMP supervisor result with native error and typed operand checks. The Mnesia Schema two-slot frame is restored by requiring the complete two-atom predicate at the branch combine boundary. Raw section equality increases in ten image sections. [Measured scope](validation/part-1907/README.md).

Part 1906 closes file-level differences in Debugger and Mnesia Frag Hash. Source-proven zero-slot closure removal and branch-owned record calls retain release and fixture behavior. The complete comparison records 273 normalized gains and no normalized losses. Wider raw equivalence and the complete repository gate remain open. [Evidence](validation/part-1906/README.md).

Part 1905 verifies the Et viewer two-atom branch and preserves its selected producer, failure selector and source annotation. The checked ASN.1 decoder gains six normalized bodies and the Mnesia owned result trim gains one body. One frame grows in a three-atom Mnesia Schema predicate; the raw disassembly identifies a root cause at the partially combined guard chain. [Comparison](validation/part-1905/README.md).

The Part 1904 byte comparison adds the checked ASN.1 decoder paths for DSS and PKCS-3 and the checked nested tuple alias in megaco_user_default. Native results include decoder failure reasons and stack positions. Thirty-one changed images prepare, and strong register initialization checks pass on the 20 affected record modules. Other code generation differences remain open. [Evidence](validation/part-1904/README.md).

Part 1902 confirms 954 remaining whole-file differences in the Windows OTP 29.1.1 compiler comparison. Code generation, register lifetimes, helper identity and source line numbering remain open. Eight previously different Line chunks and five Dbgi chunks match. The exact local managed report remains blocked by five suite failures. Four reproduce as passing checks on both tested payloads after the heavy lanes finish. The original Jaro fixture still reaches its inner worker deadline on both .NET payloads and completes in the pinned native ERTS comparison. [Compiler evidence](validation/part-1902/full-release/README.md) · [Original managed result](validation/part-1898/local-managed-final/README.md).

The Windows OTP 29.1.1 compiler comparison retains 954 whole-file differences in Part 1898. Code layout, stack allocation, recursive helper identities, type metadata and first-use Line order remain open. Megaco now reproduces the pinned failing-record stack, and its generated Line chunk still differs. The full-file and runtime reports retain their own scopes. [Release evidence](validation/part-1898/full-release/README.md).

## Part601 resource/magic32 scope — 2026-11-05

Part 1839 restores ten normalized instruction matches affected by argument placement. Two additional ASN.1 functions and their Type sections gain equality. The full corpus still has 962 whole-file differences. [Evidence](validation/part-1839/README.md).

The focused Part 1837 retake restores the SSL wrapper instruction sequence changed by early closed-binding substitution. The same analysis keeps the earlier stack convergence changes. Whole-file parity remains separately measured. [Evidence](validation/part-1837/README.md).

Part 1835 removes proven temporary entry copies in owned branch frames. Shared joins and exceptional flow still need broader evidence. No new whole-file match is inferred from the sampled functions. [Evidence](validation/part-1835/README.md).

Part 1834 recovers ten normalized functions in its focused comparison. Remaining common groups include excess Y slots, earlier match and frame placement, and generated function and section differences. They still require the full Windows release comparison. [Evidence](validation/part-1834/README.md).

Part 1833 recovers six normalized function matches on a 44-module sample. Earlier SSA lowering, frame placement, register lifetimes and section tables still differ. Whole-file comparison of this candidate across the full Windows release is pending. [Evidence](validation/part-1833/README.md).

Leaf arithmetic now preserves GC BIF roots without a frame for exit-only failure. Guard fallback edges retain their previous layout. Full-image differences remain in 966 release modules. [Evidence](validation/part-1830/README.md).

Part 1825 groups closed atom branches with literal returns or ordinary calls. Grouped clauses with guards, other selectors and deeper match lowering still require additional compiler work. [Evidence](validation/part-1825/README.md).

Part 1824 removes unnecessary frames after guarded entry checks. Value dispatch, register assignment, type inference and release tables still differ in parts of the corpus. [Evidence](validation/part-1824/README.md).

Part 1823 reduces stack frames where a single-result BEAM instruction consumes a last-use Y value. The scope is the C# branch allocator. Several remaining allocation differences depend on frame placement and earlier SSA lowering. [Evidence](validation/part-1823/README.md).

The Windows OTP 29.1.1 BEAM comparison in part 1821 retained the same 966 differing images. Whole-image equality and behavior remain separately measured. [Validation](validation/part-1821/results.json).

Part602 integrates the native node/dist reference query behind erts_debug and both erts_internal backends. Actual owner/header/storage census, all-scheduler admission, signal/heap classification and retirement are covered by262/262 observations plus59/59 scenarios per backend,13 physical and43 connected groups. Original Erlang/BEAM and98 exports remain. Full regression/readiness were deliberately not run; broader upstream/distributed/resource/platform acceptance and universal compatibility remain unverified. [Receipt](validation/erts-internal-part-593/README.md).

Part601 verifies the native-word resource/magic and atomics/counters port in Windows x86/x64 Debug and Release. All six final-source CI jobs pass, including actual C resource NIF execution, GC retirement and byte parity against pinned original ERTS with word sizes 4 and 8. Other managed resource platforms and full resource lifecycle parity remain open. [Exact scope and results](validation/part-601/README.md).

The release ErtsResource layout is modeled in managed Debug and Release. Prepared-loader prefix conversion is implemented but full finish_loading custody is unverified. Other managed OS/CPU resource profiles, native ERTS-debug resource internals, ARM32/other 32-bit admission, regex/search and monitor/down/takeover/thread/upgrade/unload completeness remain open.

## Historical Part600 native-word32 scope — 2026-11-05


Windows x86 now starts the VM and executes the finite original BEAM/native NIF fixture. Native cells use real pointer-sized storage and GCHandle roots; double/bignum/reference/binary/external-identifier layouts follow the pinned OTP native word width. Earlier Part599 expected-gate evidence is historical. Final hosted evidence: [receipt](validation/part-600/README.md).

This is not full 32-bit OTP acceptance. Physical native resource/magic, atomics/counters allocation and finish_loading resource headers remain 64-bit guarded. PID-reference physical arity is modeled, while full 32-bit alias/wire parity remains unverified. ARM32, other 32-bit OS/CPU hosts and big endian are not admitted as NIF platforms. Original32-bit ERTS, full lifecycle/API parity, performance and full repository regression are unrun.

Part589 updates ASN.1 PR118 from timer main29b92f63d, retaining both components and the qualified file atom. Fresh focused build,65 checks/26 OTP outcomes and passive bindings pass. [Evidence](validation/part-589/README.md).

## Historical Part598/599: FreeBSD execution and x86 ABI-only scope — 2026-11-05

The tested FreeBSD 15 amd64 profile uses a pinned community .NET10.0.13 host and
an explicit resolved OpenSSL 3 SONAME. Its ordinary and unchanged native image
results match same-host original OTP. Portable one-VM ownership remains.

Windows x86 public structures, descriptor initialization and native varargs are
verified in CLR x86. Full32-bit guest/NIF execution remains unavailable: the
native-cell source profile rejects ProcessRuntime construction, and full loader
admission stays closed. Resource/GC/old-version/scalar completeness and ARM32
are not inferred from ABI measurements. See [source-bound scope](validation/nif-freebsd-ilp32-20261105/README.md).


## Historical Part597: NIF platform boundary — 2026-11-05

The portable Unix bridge has one process-owned runtime, including after owner
disposal; it does not offer glibc namespace isolation. Reviewed descriptor loading
and the reviewed reallocation extension are explicitly unavailable there.
macOS executable-bound OTP bundles require the native CLR launcher; ordinary
dotnet does not export enif symbols from its main executable. 32-bit NIF ABI
layouts and Solaris/AIX/OpenBSD/NetBSD host admission are not implemented.
FreeBSD has C-only target evidence, without .NET execution. Finite NIF fixture
parity does not establish resource/GC/thread/upgrade/full API compatibility.
See [current evidence](validation/nif-platform-ci-20261105/README.md).


Part603 preserves DETS fixed-scan continuations across deletion. A retained FREE collection remains readable, while an unknown status at a recorded collection address reports bad_object. The public select/3 to select/1 regression and Windows validation are recorded in [Part603](validation/part-603/README.md).

Part593 complete for the targeted platform package: Windows/Linux/macOS each pass74 managed/86 original grouped checks,21 whole OTP scenarios/full error stacks per backend and bidirectional files. Both review findings, native cursors, reopened free lists and readonly errno are fixed; C#/Erlang selection remains. Descriptor54/54 and exact source/pin/census checks pass. See [bound receipts](validation/dets-reconciliation-20261104/README.md). No full local regression or universal compatibility promotion.

Part592 splits prim_file deletion into a common C# result boundary and Windows/POSIX implementations. Unix unlink preserves raw filename bytes and uses separate Linux/Darwin errno tables; Windows directory/invalid-name errors now follow OTP. Focused Windows native-OTP and cross-ABI/path evidence is recorded in [the receipt](validation/prim-file-platform-delete-20261104/README.md). This earlier deletion-only checkpoint is superseded by Part593; full Unix file bindings are now implemented and targeted host execution is in progress.

Part591 DETS adds all64 explicit exports through selectable C#/original Erlang alternatives, native v9 incremental storage and connected file/buffer/RAM/resource-lifetime primitives. Focused backend/upstream/interchange acceptance and limitations are in [the receipt](validation/dets-publication-20261104/README.md). Original Erlang is unchanged; no full regression or global readiness refresh.

Part588 fixes the ASN.1 consumer CS0119 exposed after the file backend was added: qualify the existing file atom constant. Focused build and65 checks/26 fresh OTP outcomes pass; no runtime or compatibility change. [Evidence](validation/part-588/README.md).

Part586 fixes the omitted Monitor source-freeze manifest behind main CI41836436436 and adds a committed-manifest guard. No runtime or compatibility change. [Failure and focused validation](validation/part-586/README.md).

PR111 Part585 reconciles code/file/gen_event on current main, refreshes declared source/producer pins and checks the retained BEAM image hash. Fresh105/105 per backend passes; final-head CI remains required. [Repair evidence](validation/part-585/README.md).

gen_event Part584 retains a scheduling-sensitive upstream_call failure at gen_event_SUITE.erl:853 (depth3 Managed): wait_response(...,0) can see an already queued reply where the testcase expected timeout. No expected values or stacks are normalized. Primary105/105 per backend passes, while universal scheduling/resource/distribution parity is unproved. [Evidence](validation/part-584/README.md).

File Part580: C# and original alternatives retain separate identities and match 408 exact focused observations after literal extraction. All five independent complete filesystem cycles still fail in each backend on incomplete native/provider support. No 100% compatibility or global readiness claim. See [contract and remaining gates](file-backends.md).

ETS Part586 preserves OTP source exception coordinates through named catalogs, including the two distinct failed function-application frames. Original BEAM and C# retain separate acceptance. Table references are alpha-renamed; i/0 projects only its fixed header and table presence. [Evidence](validation/ets-pr-20261104/README.md).

[Part583](validation/part-583/README.md) repairs Windows checkout conversion of the Part582 source freeze. Raw source admission remains strict; no compatibility status is promoted.

[Part582](validation/part-582/README.md) reconciles file PR110 with code main, retains both backend selections and refreshes source/producer identities. Connected validation and final-head hosted CI apply; compatibility classifications remain unchanged.

[Part581](validation/part-581/README.md) repairs PR110 source admission and producer pins; runtime behavior and compatibility classifications are unchanged. Final-head hosted CI remains required.

Code backend publication (2026-11-04): all69 signatures have C#/original alternatives;156 full observations and25 lifecycle results pass per backend on current main, alongside17 connected groups. Existing non-BEAMASM coverage/debug differs from OTP JIT; full release/docs/gzip/platform/resource acceptance remains open. See [code receipt](validation/code-port-20261104/README.md).
gen_statem: retain both explicit alternatives and complete stack comparisons, including duplicate failed-fun/caller frames. Focused evidence and remaining upstream/platform/resource/distribution/metadata limits are recorded in [gen_statem publication](validation/gen-statem-port-20261104/README.md); global classifications stay unchanged.

PR108 CI follow-up: complete downstream producer bindings and early N1 producer rejection; [evidence and final CI gate](validation/part-577/README.md). Unicode implementation and compatibility classifications are unchanged.

Unicode PR108 follow-up: conversion accumulation is linear while preserving OTP segment-boundary capacity. Source-plan gates and the inherited String documentation pin are repaired; see [focused evidence](validation/part-576/README.md). No compatibility classification is promoted.

Unicode: all 22 exports have explicit Managed/Beam alternatives; see [publication scope](validation/unicode-port-20261104/PUBLICATION.md). Prior finite comparisons do not establish universal or rebased-head acceptance.

Current string integration: all71 C# APIs and original Erlang/BEAM are explicitly selectable. Source errors/full stacks, lazy chardata, numeric and Jaro behavior match the retained8522-case/depth comparisons for both backends;14 cooperation tests and9706 full tests pass. Existing allocation limits and native-caller/async semantics remain. Finite results and original receipts retain their scope; classifications remain unchanged. See [current evidence](validation/string-otp-merge-20261104/README.md).

Part574 consolidates the final Linux descriptor poll source and audits stale branches. Exact-head Linux/original replay, CI, review and merge remain pending; no API/full-contract promotion. See [branch decisions and acceptance gates](validation/part-574/README.md).

Current ordsets checkpoint: repaired missing native reverse helper frames in managed `lists:umerge/1`, observable through `ordsets:union/1` on malformed nested lists. Exact corpus evidence and remaining universal acceptance gates are in [ordsets compatibility](ORDSETS_COMPATIBILITY.md). No whole-module promotion.

Draft Part568 prepares the bulk physical-occurrence runtime patch in a separate PR to main. Ordsets stays6 Verified/15 KnownDifferences; current whole ETF replay remains RED. See [evidence and open acceptance gates](validation/part-568/ordsets-bulk/README.md).

Current math checkpoint: the pinned OTP corpus passed for both backends on Windows x64, Linux x64 and macOS ARM64 on the recorded earlier integration heads; [exact CI receipts](validation/integration-20261103/math-ci-41638368916/README.md) preserve runtime/oracle identities. Final-head validation and complete contract applicability remain separate gates;26/26 exports is not100% compatibility. See [math backends](math-backends.md).

Part484: the original BEAM priority save-pointer behavior is now preserved during cooperative length guards;the preceding candidate-revalidation experiment was incompatible and its failed original control is retained. This repairs a scoped receive subcontract and does not promote any full MFA. Part484 executes cooperative length/1 and numeric addition in original BEAM receive guards, closing megaco_trans_sender preparation without rewriting its Erlang algorithm. It reuses existing native operations and typed frame/root/handler checks. A genuine OTP running-trace priority scenario exposed an error in the candidate-revalidation prototype even though its6539 regression tests passed: preserve the running guard result and commit through the current save pointer; only actual host-side unlinking rescans. The new control compares the full result and64017-cell remaining queue (64036 raw ETF bytes). Original576 complete outcomes/queues also match main, warm and cold public .NET consumers. Final affected6539/6539,focus13/13 and final fixture-metadata7/7 pass. Megaco retains150 public checks/2003 prior outcomes and95 source/support assets. All previous1316 primary images remain prepared:1317/1321 (99.7%),Megaco65/65. Four bare-registry native captures remain:erts_internal,erl_ddll,ets,re. Preparation is distinct from full module/API/application/performance compatibility. Catalog8888→8895;708 APIs,118 full contracts,31 known differences,559 pending and1682 source bindings remain unchanged;API/full deltas0/0. Readiness uses an explicit prior8888+current-affected preflight;exact Part484 publication-head full CI/artifact remains required. Part483 mergedfa7afb371;its separate merge CI40183200007 and downloaded artifact independently pass8888/8888,25 whole corpora and17 cold families.


# Known semantic boundaries

Part 352 closes the complete unary contracts for six type predicates on the supported Erlang term model. `is_list/1` accepts improper Cons and nil; `is_function/1` does not inspect arity or code lifetime; PID, port and reference predicates do not inspect liveness. Native records remain separate types. The source partition covers representations not separately sampled, without claiming new native observations. All other 581 classifications and previous Verified scopes and evidence are unchanged.

Part351 implements process scheduling priority and owner admission, with21 production files, eight new HOST checks and three portable scenarios. Actual canonical local validation passes **7297 tests/11 integration outcomes/two packages**, preserving7286 earlier ordered names and twelve bounded child controls. Registry587; compatibility **10 Verified/24 Known differences/553 pending**, with74 current runtime-source guards. Scheduling priority now works; heap/GC/MQD/affinity options remain unsupported. statistics/1 has a source-proven valid-key refusal. Published350 CI passes7286/11 and original passes6313/fd8; its predeclared map stdout variance retains separate strict refusal. Current-head351 CI and new priority original comparisons remain pending publication. [Evidence](validation/part-351/). Physical BEAM scheduling/performance and whole spawn_opt parity are not claimed.

Post-full reporting correction: erlang:spawn_opt/2,3,4,5 move from Needs verification to Known differences because valid OTP priority, message_queue_data, heap, GC and scheduler options are rejected by the managed parser. This source-proven correction changes the final ledger to 10 verified,23 known differences,554 pending (erlang10/6/335); all583 other entries and59 source guards remain unchanged. The immutable full350 input ledger remains10/19/558; this is a later reporting change, not a rewritten full result. No new native execution or runtime implementation is claimed. The first documentation finalizer invocation refused a relative guard path before creating its overlay; the absolute-path invocation completed without SDK or Main mutation.

Part350 adds18 portable scenarios (six predicates/twelve numeric boundaries), with no production C# changes; a separate post-full source audit marks four spawn_opt APIs as Known differences. Actual canonical full passes **7286 tests/11integration outcomes/two package outputs**, preserving7268 old ordered names plus18 new cases and12 bounded child controls. Final registry reporting is587/14modules and **10 verified,23 known differences,554 pending**, with59 runtime-source guards; the immutable full-run input had10/19/558. Exact focused/source/raw evidence and failed harness/preparation/audit histories remain separate. Prior published349 CI independently passes7268/11 with ten verified contracts. Original348 independently passes6295/fd8 semantic contracts; one predeclared map stdout variance retains strict raw refusal without normalization. New original comparisons and current-head350 CI remain pending publication. [Evidence](validation/part-350/). Six new predicate witnesses and finite numeric boundaries do not constitute new complete API compatibility audits.

Part349 verifies exactly **erlang:is_atom/1,is_integer/1,is_float/1,is_number/1,is_tuple/1** using complete pinned-source contract review, actual original345 witnesses, current source and CI348. Registry remains587/14modules: **10 verified,19 known differences,558 pending**; erlang351 splits10/2/339. Preserve582 other entries and extend source guards35→59. Actual original345 passes6290/fd8 with strict raw equality; original346 real-peer8 passes typed/source/normal-cleanup gates. CI348 passes7268/11. Runtime remains3487268/11/two packages, no C# or new full run. Reader correction/EOL/incident histories and native identity/interoperability limits remain explicit. [Evidence](validation/part-349/). Predicates are verified for the supported term model; process_info physical omissions remain known. Native-only peer observations do not prove managed/native TCP compatibility.

Part348 replaces recursive compound-term comparison/internal hashing with explicit traversal frames, preserving scalar order, numeric exactness, node snapshots and the internal hash fold. Actual local validation passes **7268 tests,11 integration outcomes and two package outputs**, preserving all7259 previous ordered tests plus9 new permanent checks and12 bounded child controls. Old tuple compare/hash stack exhaustion at depth32768 is separately demonstrated; private green22/five compiled and permanent9 observations remain managed evidence. Registry remains587/14modules (erlang351,proc_lib39), with **5 verified,19 known differences,563 pending** and35 current source guards. CI346/347 each passes7259/11; original3456290/fd8 and corrected346real-peer8 remain pending. No new original, whole-module, native hash identity or performance parity claim. [Evidence](validation/part-348/). Internal CLR HashCode is process-seeded and is not Erlang phash; synchronous traversal still has no newly implemented scheduler/cancellation cooperation.

Part347 corrects only the reporting classification of erlang:process_info/1,2: default queries omit four native physical fields and explicit queries reject their valid keys. Counts are now **5 verified,19 known differences,563 pending**, preserving all other585 entries/evidence and30source bindings. Registry remains587/14modules. Runtime remains published345 **7259 tests/11integration outcomes/two packages**; no new build, full test or original result is claimed. Published345 CI independently passes7259/11. Fresh original3456290/fd8,CI346 and corrected346 real-peer8 remain pending. [Evidence](validation/part-347/). Physical heap/stack/GC omissions are proven contract differences; other query partitions remain separately scoped. Unverified does not conceal a known differing branch.

Part346 is a source/control correction to stop peer discovery after the first admitted PID, preserving exclusive-write and ownership gates. Runtime remains published345: **7259 tests,11 integration outcomes,two packages,587 APIs/14modules;5 verified,17 known differences,565 pending**. Published344 real-peer8 failed at a duplicate peer ownership-file write; seven normal acquisitions remain partial and the second attempted PID is unknown. Five deterministic controls and source review pass; fresh original8 under corrected manifestC1B3C8 is pending. No new SDK full run, runtime C# change, API promotion or TCP compatibility claim. [Evidence](validation/part-346/). Keep native acquisition/control failures separate from language semantic failures and finite compatibility claims.

Part345 follows pinned OTP guard BIF/local/import/no_auto_import resolution and adds38-category witnesses for five pending type predicates. Actual canonical local validation passes **7259 tests,11 integration outcomes and two package outputs**, preserving all7224 previous ordered tests plus35 new permanent targets. The first35 focused checks passed; a separate stale legacy attribute expectation and a separate invalid import-name admission probe were repaired; corrected41 and permanent35 pass. Registry remains **587 APIs across14 modules** (erlang351,proc_lib39), with **5 Verified compatible,17 Known differences,565 Needs verification**. Published342 original comparison passes6261/fd8; published343 passes6270/fd8 including nine length cases, with strict raw equality separately refused for one predeclared map stdout ordering variance. CI343 and344 each pass7224/11. Published344 real-peer8 failed at duplicate exclusive peer-file creation; seven other acquisitions are partial evidence, not complete8PASS. Fresh345 original verification remains pending. [Evidence](validation/part-345/). No type-predicate promotion follows solely from fixture presence or successful selected cases; retain the complete native/source/current-binding gate.

Part344 changes original-observation tooling only. Four procfs discovery handlers now tolerate a disappearing process; ownership, generation, permission and normal cleanup requirements remain enforced. Exact six-file source and deterministic controls pass independent review. The previous eight-case original run remains failed/incomplete, with seven partial acquisitions; no fresh original result or full SDK run is claimed. Runtime baseline343 remains7224 tests/11 integrations,587 APIs and5/17/565 compatibility counts. A new original eight-case capture requires the reviewed manifest61E52EC3EEE23FD4084772C0E383470C7FD09DAC6A6F16D7BD50AD3A6CB85229. Historical syscall and peer-crash/cleanup ordering are unproven. [Evidence](validation/part-344/).

Part343 implements cooperative erlang:length/1 across ordinary calls, async guards, transactional patterns and receive selection, while retaining the separate synchronous OTP match-spec path. Actual isolated validation passes **7224 tests, 11 integration outcomes and two package outputs**, preserving all7200 previous ordered tests and adding24 controls. The registry remains **587 APIs across14 modules** (erlang351, proc_lib39). Compatibility is **5 Verified compatible,17 Known differences,565 Needs verification**: length moves only to pending verification after its concrete scheduling defect is repaired. Nine proposed original-comparable length cases are not native observations. Published342 Windows CI passes7200/11. The published342 eight-case real-peer collector failed on its first MFA case with ProcessLookupError before peer identity or spawn results were recorded; the other seven have partial observations, not an eight-case comparison PASS. The6261 ordinary342 comparison remains pending. No complete erlang/proc_lib, TCP interoperability, physical VM or performance parity is claimed. [Evidence](validation/part-343/). Keep the historical5/18/564 part342 ledger immutable; only the length scheduling difference changes classification.

Part342 resolves anonymous/captured source functions in a fresh receiving runtime using the exact current/old code image, without executing the receiver constructor. Actual local validation passes **7200/7200 tests, 11 integration outcomes and two package outputs**, preserving all7194 previous ordered test names and adding six tests. Registry remains **587 APIs across14 modules** (erlang351, proc_lib39); compatibility remains **5 Verified compatible,18 Known differences,564 Needs verification**. The separate eight-case original real-peer collector and enlarged6261-case ordinary comparison remain pending; no whole-module, native/SDK TCP or performance compatibility is claimed. Preserve the pre-SDK CRLF-plan refusal and7184/16 sandbox native-pipe failure; the same-DLL approved permission probe and25 existing port cases pass, followed by a complete7200/11 run. Exact owned30 files are published;102 unowned closure differences are explicitly EOL-only, all2178 unowned C# and17 owned C# inputs match, and Main unowned bytes are preserved. Published341 Windows CI independently passes7194/11. [Evidence](validation/part-342/). Captured-function source execution is locally repaired; its known-difference classification remains until independent original observations are compared. Physical fields, spawn tuning and logger breadth remain explicit limitations.

Part341 changes reporting only: **587 implemented APIs**, **5 Verified compatible**, **18 Known differences**, **564 Needs verification**. [Module summary](MODULE_READINESS.md) and [command-level contracts, evidence and remaining checks](API_COMPATIBILITY.md) separate implementation presence from compatibility. The five verified logical contracts are erlang:self/0, node/0, is_map/1, is_binary/1 and is_bitstring/1. Current-source hashes invalidate stale verified claims. The new reporting admission/generator checks and actual CLI generation pass separately against the immutable 7193-test runtime baseline. Published part340 Windows CI is independently verified at7193/11; its pinned-original comparison completes6260/6260 plus fd8/8 with strict equality. No fresh full runtime run or whole-module/performance compatibility is claimed for this tooling increment. Known differences remain actionable; pending also includes commands not yet fully audited. The private captured-source-function repair is not delivered in this report increment.

Part 340 implements all 39 registered proc_lib exports, including six node-qualified spawn/spawn_link/spawn_opt overloads and real remote process labels through rpc/erpc. Actual validation passes 7193/7193 tests and 11 integration/package outcomes after the recorded failed launches. Retain the initial Windows PowerShell preflight exit 1, the second build failure caused by an omitted immutable build/Erlang.Net.targets input, and the third result of 7191 passed/2 failed. The first two did not reach guest tests; all 88 new tests passed in the third. Two historical negative protocol fixtures are explicitly migrated because their previously unsupported spawn/alias packets are now implemented, preserving malformed-frame and missing-feature refusals. The corrected pipeline uses PowerShell 7 and the complete tracked input set outside documentation. All 7105 previous ordered test names and 576 registry rows/custom Limits remain exact. Registry: 587 APIs across 14 modules; proc_lib 39/39, rpc 2/35, erpc 3/33; erlang 351 unchanged. Connected spawn/TT/link/monitor/priority/alias33/34, visible/hidden/current-generation nodes and apply/3 native1023-argument traversal are implemented. The new 44 portable cases, 11 direct contracts, 23 connected HOST checks and 11 RPC/lifecycle HOST checks pass. Original part 339 supplies 12 independently audited observations, with a precise contract crosswalk and explicit unmatched whole-trace fields. Published part 338 original 6216/fd8 and CI 7105/11 plus part 339 CI 7105/11 are complete; the old predeclared map stdout-order strict refusal remains separate. Current part 340 CI/original comparison awaits publication. The receiver must still resolve anonymous/captured source funs when its matching module is loaded but the closure constructor has never run there; current connected fun tests use external functions. This concrete gap is next, with an independent real two-node original observer. API presence is not whole-module compatibility: inherited native tuning, physical heap/stack/scheduler values, broad logger/RPC exports, physical TCP interoperability and performance parity remain partial.

Part338 implements proc_lib init_p/3,5, hibernate/3 and wake_up/3, shared initialization and real crash logger dependencies. Actual frozen-source 7105/7105 tests; a separate exact readiness/integration suffix completes11 outcomes after restoring one omitted immutable comparison report. The initial exit1 is preserved; no uninterrupted full-pass claim. All7017 previous ordered tests and540 registry rows remain exact. Registry576 across12 modules; proc_lib33/39. Add logger26, application4 and error_logger2 source-guided exports with real per-runtime configuration, guest callback delivery, standard streams and iterative term limiting. Local crash reports preserve data and field order but expose heap_size/stack_size as undefined because public CLR process_info deliberately lacks BEAM physical metrics. No physical values are fabricated; the two explicit platform alternatives are recorded. Published337 CI7017/11 and separate original6171/fd8 are independently complete, including all prior6114 ordered contracts and57 new formatter cases. The known map stdout-order variance remains a separate strict refusal. Six node proc_lib overloads, remote RPC label queries, full logger background/overload/configuration/formatting, physical scheduling/resources and performance parity remain unfinished. Current338 original verification awaits publication. API presence is not semantic completion.

Part337 delivers proc_lib format/1,2,3 and report_cb/2 with an independent76/76 original term comparison (57 reports including12 raw iolists,19 backend primitives). Actual full7017/7017 tests and11 integration/package outcomes pass; all6952 prior ordered names and536 registry rows/custom Limits remain exact. Registry540 across9 modules; proc_lib29/39, sys2/36, erlang351 unchanged. Original expectations come solely from independently captured pinned OTP returns. Both source-derived28 pretty assertions and actual callback/deep-continuation controls pass separately. Source37 new production files and exact package6 are bound. Published335 CI6952/11 and original6114/fd8 are independently complete, with the existing map stdout variance retained as a strict refusal. Published336 collector76 and CI6952/11 are verified. Ten proc_lib exports remain: initializer/hibernate/wake-up and six node overloads, with genuine crash logging and connected spawning still being implemented. Generic IO formatting, broad Unicode-version/configured printable-range, native physical/scheduler and performance equivalence remain partial. Current337 CI/enlarged ordinary oracle await publication; API presence is not whole-module completion.

Part336 publishes a standalone original formatter observation collector, not a runtime increment. Published334 original passes6085/6085 plusfd8 with all6042 previous ordered contracts and43 new metadata/label cases verified; one predeclared map stdout-order variance remains a separate strict refusal. Published335 remains the runtime baseline:6952 local tests/11 integrations,536 APIs in9 modules, proc_lib25/39 and sys2/36. Current335 CI/original are pending. The private formatter has57 SDK report observations,19 primitive observations,28 source-derived backend assertions and an actual callback-await control; no original formatter match or four new exports is claimed. Continue the real lifecycle/crash-report and connected-node dependencies.

Part335: proc_lib stop creates its outer monitor before sys dispatch, catches exit only and shares one monotonic timeout budget through the final real DOWN. A different exit before ACK retains the sys wrapper; after ACK its DOWN reason is returned directly as an exit. Local infinite gen calls preserve raw noconnection while finite/remote alias calls translate it to nodedown. Invalid-timeout error-class paths retain the source outer-monitor behavior. System ACK precedes terminate callback/child shutdown; aliases suppress late replies. Broader sys/gen protocol and live connected-peer equivalence remain incomplete.

Part334: proc_lib initial-call queries preserve specific dictionary-item precedence over dictionary-list fallback; initial_call makes Argument__1..N atoms and translate_initial_call retains the native default. Labels are arbitrary real dictionary values, return ok, do not inherit into children, and unavailable/invalid targets return undefined through the source exception boundary. Connected remote RPC and nonlocal numeric PID-channel parsing remain incomplete; lifecycle/crash reports, report formatting and unrestricted native tuning are not completed by these four APIs.

Part333: start_monitor ACK retains its original real monitor. NACK, early DOWN and timeout paths send the same consumed DOWN to the mailbox tail through actual erlang send. Option-bearing startup checks MFA guards before ordered lists:member/keyfind monitor rejection; wrong-arity monitor tuples retain case_clause. Existing option parsing, atomic links/monitors and spawn wrapper metadata are reused. Other native tuning options, remote overloads, full stack/tracing/scheduler/physical parity remain incomplete.

Part332: matching queued messages precede invalid timeout VALUE rejection; the timeout EXPRESSION still executes once before selection, including its side effects/errors. Startup uses actual ack/nack/DOWN and removes a link before timeout kill. Existing zero-timeout snapshot policy is retained without claiming exact VM concurrent-arrival scheduling. Crash logging, complete stack parity and gen/sys integration remain incomplete; original332 is pending.

Part331 proc_lib preserves is_list Cons/Nil guards including improper lists: invalid nonlist inputs fail in the caller, while improper MFA arguments fail in the child. Only ancestry is inherited, arbitrary init_ack terms are accepted, and registered parent/native wrapper initial-call identities are retained. Crash logging, full stack shape, remote/start/options APIs and new proc_lib-specific original tracing remain incomplete. Original331 is pending; corrected330 guest cleanup original2/SDK2 matches exact329 within the recorded depth256/100ms scope.

Part330 closes a test-catalog gap with separate named/anonymous recursive try-after external-kill observations. Both local SDK cases pass; source-built original comparison is pending. The100ms no-cleanup observation is bounded evidence, not a universal interleaving proof. Managed source-image leases and actual Unwound have no direct native object-equivalence claim.

Part236 retains failed235 originalcomplete5726/5727 with1 inherited map-action-order discrepancy;all14new hard-pattern cases match,fd8/8 andexact-headWindowsCI6407/full pass. All4804SDKcontracts/4798comparable/151diag/778expressions/sixexclusions and actualsource-build/job/log/ZIP/extracted-byte provenance retained. SeparateBEAMjobfailedversionpath beforeexport (0fixtures), repairedconsistent PREFIX/lib/erlang paths withconfigureprefix unchanged; newrunpending. Flatmap atom-key indices/backwards values explain contextualfirst/second observations; actualindicesunmeasured andruntimefixpending. Registry484;erlang326/35192.9% presence,wholemodulepartial; no native success promotion or loader proof.

Part235 ports hard-pattern termination/deferred composite traversal/recoverable same-clause diagnostic boundaries and adds standalone original BEAM fixture tooling/manual source-built workflow. Main and isolated6407/6407/full pass;4790 inherited ordered complete source/generated/outcome/context/policy/stream contracts unchanged,14new sources,4804SDK/4798comparable/151diagnoses/sixexclusions/484MFAs. Registryerlang326/35192.9% presence,wholemodulepartial. Historical234original5713+fd8/CI6393 remainsverified; new5727+fd8/CI6407 and genuine5BEAM/4originalexecution outputs pending publication. No CLR loader or physical native resource proof, new dependency or public package publication.

Part234 verifies published233/fd3f150: complete5713/5713 source-built OTP-29.1.1 comparisons (778expressions,4784modules,151diagnoses), independentfd8/8 and exact-headWindowsCI6393/full. Allordered4790SDKcontracts/sixexclusions/source/generatedhashes/outcomes/context/policy/bytes and actualsource-build/job/log/artifactdigests retained. Six corrected232sources and43newscenarios independently match; failed232 remainsimmutable. Registry484;erlang326/35192.9% APIpresence, wholemodule/physicalresources/profiler/loading/distribution/upstream/performance remainpartial. Current4096allocationgatepasses, priorfailurecauseunknown.

Part233 repairs six pinned232 discrepancies with explicit inherited-source corrections and adds real system_profile controls/lifecycle. Main and isolated6393/6393/full pass;4747 inherited contracts retain independent outcomes/order/context/policy/bytes,43new sources,151 diagnoses/six exclusions unchanged. Registry484;erlang326/35192.9% API presence,wholemodulepartial. Native5713+fd8/exact-headCI6393 pending publication; failed232 remains immutable. Original CPU stale exception registers and physical profiler effects remain explicit gaps; no fake events, allocation budget increase or native outcome normalization.

Part232 preserves FAILED original231/d2e2e03 complete5664/5670 with6 source discrepancies,4741modules/151diagnoses/778expressions and no abort;independentfd8/8 passes. WindowsCI6346/6347 failed inherited4096 allocation host with actualbytesunknown, fullpipelinefalse. Exact4747 SDK contracts/order/hashes/outcomes/context/policy/finitebytes/151diagnoses/sixexclusions and pinnedsource/artifact/log/extractedreport provenance retained. Registry482;erlang324/35192.3% presence,wholemodulepartial. Source-guided repairs isolated; no Main behavior/outcome/exclusion change. Failed evidence remains immutable.

Part231 integrates actual CPU configuration,match-spec/local process tracing,queue monitoring,wall/userCPU statistics,owner diagnostic display andEXIT token/origin semantics. Main and isolated6347/6347/full pass;4496 inherited ordered complete contracts,151 diagnoses and six exclusions unchanged,251 new sources and eight hosts. Registry482;erlang324/35192.3% API presence. Original5670+fd8/same-headCI pending232;2305419/5419+fd8/CI6076 remains previous proof. Closed0033 unchanged,new0034; no historical107 snapshot import. Whole erlang/physical resources/scheduler/heaps/loading/distribution/upstream/performance partial.

Part230 verifies published229/029aa00: complete5419/5419 source-built OTP-29.1.1 comparisons (778 expressions,4490 modules,151 diagnoses), independent fd8/8 and exact-head WindowsCI6076/full. Exact ordered contracts/source/generated hashes/outcomes/context/policies/bytes, six exclusions and pinned source/artifact/log provenance retained; stale individual API step states recorded. Registry470;erlang312/35188.9% API presence. Failed226/228 immutable; whole erlang, physical resources/scheduler/heaps/loading/distribution/upstream/performance partial. Combined6347/full candidate is separate unpublished work.

Part229 repairs original228 observer-context/sequence-destination/synchronous tagged-clock/asynchronous initializer discrepancies. Main and isolated6076/6076/full pass;4476 inherited identities/order/independent outcomes retained,8 explicit source corrections recorded,20 new scenarios,151 diagnoses and6 exclusions unchanged. Registry470;erlang312/35188.9% API presence. Raw native abort output/stage retained without decoder/outcome normalization. Original5419+8fd and same-head CI pending230; failed228 remains immutable. Whole erlang and physical heaps/scheduler/resources/code-loading/distribution/upstream/performance remain partial.

Part228 original227 FAILED/ABORTED:5399 planned,5200 executed,5195pass5fail,4422 module rows/no diagnoses;199unexecuted. Raw failure/aborted source/digests retained;fd8/8 and exact-head WindowsCI6056/full pass separately. Two process-info assertions use unequal monitored runner contexts; sequence destination/spawn serial/payload and ETF abort stage require source audits. No source/runtime repair, exclusion or outcome weakening in this checkpoint. Main implementation remains227/9f716f4; registry470,erlang312/35188.9% API presence, whole erlang partial. Prior LinuxCI wording corrected: CI windows-latest; original ubuntu-latest.

Part227 repairs the actual original225 discrepancies: spawn_request wrapper redispatch/callback error metadata, native field access permissions, and constructor-only underscore validation. Main and isolated6056/6056/full pass. All4454 inherited contracts remain, exactly3 source corrections recorded,22 scenarios appended and exact aborted source becomes diagnostic151; six exclusions unchanged. Registry470;erlang312/351 (88.9% API presence). Original5399+8fd and same-head CI pending228; whole erlang remains partial. Failed226 evidence and initial6053/6054 fixture error retained.

Part226: original225 FAILED/ABORTED planned5376/executed5071,5069pass2fail,4293module rows/no diagnoses;305unexecuted. Wrapper atom-argument redispatch and anonymous-private field access differ;quoted underscore local construction originalvalidatorabort. Raw failures/provenance retained;fd8/8 andCI6033/full separatelypass. Source repair in isolatedcopy,Main225 frozen. Registry470;erlang312/35188.9% presence notfullcompatibility. No exclusions/outcomeweakening;whole erlang continues.

Part225: source-guided spawn_request,native records/types/defaults/definitions,observable process_info and actual sequential/system reply tracing.6033/6033/full Windows main/draft,470 directMFAs;all4186 inherited contracts preserved,268 appended modules and18 new diagnoses.4454 SDK/4448 comparable/150 diagnoses;original5376+8fd and same-head CI pending226. Registry470;erlang312/35188.9% API presence,records8/8,lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53. Native2 numeric hash assertions remain SDK-derived pending original proof;physical heaps/scheduler/resources,complete lint/warnings/stacks/code staging/distribution/upstream/performance partial. Unpublished token assertion corrected from original producer sentinel;raw prior/cancelled evidence retained,no published outcome/exclusion changed. Closed0032 unchanged,new0033 active. Whole erlang goal continues.

Part224: frozen223 original5090/5090 + independent inherited fd8/8; same-head Linux CI5720/5720/full with identical ordered Windows test names. Selected CPU formatter and major/minor managed GC request/reply cases agree with OTP. Registry449;erlang299/351 (85.2% API presence,52 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Full module,physical BEAM heap/scheduler/resources/distribution/upstream and performance remain partial.

Part223: pure format_cpu_topology/1 and real garbage_collect/0,1,2 sync/async process requests;garbage_collect_message_area/0 follows actual original undefined stub. **5720/5720/full Windows main and isolated composite draft**,54 new compiled scenarios plus actual GC/death-race host check;all4132 inherited source/outcome/generated hash/context/policy/finite byte contracts,132 diagnoses and six exclusions preserved. Registry449;erlang299/351 (85.2% API presence,52 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Original5090 corpus plus8 fd and exact-head CI pending224;2225036/5036+8/8 and5660/full CI historical. Global CLR collection differs from BEAM per-process heaps;physical scheduling/resources/distribution/full upstream contracts remain partial. Continue whole erlang with completed isolated spawn_request/native-record foundation and further agent slices.

Part222: repaired221 head **5036/5036** original corpus comparisons plus **8/8 inherited fd IO**,**5660/full exact-head Linux CI**. Hibernate255/256 wake boundaries now agree with original undef-after-wake behavior;all39 hibernate/delay scenarios pass. Failed initial2205033/5034 remains in221,without exclusions. All4132 source/outcome/generated hashes/context/policy/finite bytes,132 diagnoses,six exclusions preserved. Registry444;erlang294/351 (83.8% API presence,57 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Physical BEAM heap/shrinking/GC/scheduler/resources/distribution/full upstream remain partial. Continue whole erlang with CPU/GC,spawn/native and agent process-info/seq-trace/native syntax slices.

Part221: initial220 original **5033/5034** plus **8/8 inherited fd**,exact-head5658/full CI;sole mismatch hibernate3 arity256 after wake. Source distinguishes courtesy MAX_ARG255 from apply MAX_REG1024,so missing arity256 export raises undef after wake. Removed incorrect wake cap;one explicit fixture assertion correction keeps independent done,two new dormant255/256 boundary scenarios appended. **5660/5660/full Windows repair**,all4129 other source/hash contracts and all4130 independent outcomes/context/policy/finite bytes preserved,132 diagnoses/six exclusions unchanged. Registry444;erlang294/351 (83.8% API presence,57 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Patched original5036+8 and CI pending222. Physical heaps/GC/scheduler/resource/distribution/full upstream remain partial. Continue whole erlang goal;CPU/GC/spawn/native prototypes are separate unpublished next slices.

Part220: hibernate/0,3 and delay_trap/2 implemented with actual mailbox waiting,discarded old catch/after stack for MFA hibernation and preserved continuation for hibernate0. Unsigned32 receive timeouts use segmented CLR waits. **5658/5658/full Windows main and isolated draft**,37 new source contracts;all4093 inherited source/outcome/hash/context/policy/finite-byte contracts,132 diagnoses and six exclusions preserved. Registry444;erlang294/351 (83.8% API presence,57 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Original5034 corpus plus8 inherited fd and exact-head CI pending221;2194997/4997+8/8 and5618/full CI remain historical. Physical per-process heap shrinking/GC,scheduling/distribution/resources/full module contracts remain partial. Continue whole erlang goal and integrate independently audited agent work.

Part219:218 spawn_opt head **4997/4997** original corpus comparisons plus **8/8 inherited fd IO**,**5618/full exact-head Linux CI**. All46 new spawn_opt scenarios execute with the original,covering overloads,atomic link/monitor,tag/alias/priority delivery,duplicate/reset/badopt metadata,self-node/unconnected and child failures. Registry441;erlang291/351 (82.9% API presence,60 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. CPU scheduling priority,heap/GC/message-queue allocation/scheduler/async_dist options,connected distribution,physical resources and whole erlang/upstream/performance remain partial. Continue the whole erlang goal with hibernate/delay prototypes.

Part218: four real spawn_opt2/3/4/5 exports with atomic link/monitor installation,custom tags/aliases/priority-delivery flags,duplicate overwrite/type/option/error-info contracts and self-node/unconnected fallback. **5618/full Windows main and isolated draft**,46 new source contracts;all4047 inherited sources/outcomes/hashes/contexts/policies/finite bytes,132 diagnoses and six exclusions preserved. Registry441;erlang291/351 (82.9% API presence,60 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53. Original4997 corpus plus8 inherited fd IO/same-head CI pending219;2174951/4951+8/8 with5568/full CI remains separate. Non-link/monitor CPU priority/heap/GC/message queue allocation/scheduler/async_dist,connected distribution/resources/full contracts remain partial;continue whole erlang goal.

Part217: corrected216 head **4951/4951** source-built original corpus comparisons plus **8/8 independent inherited fd IO** and **5568/full exact-head Linux CI**. All five initial corpus/fd IO mismatches from216 are fixed;initial4946/4951 and3/8 remain immutable failures. Registry437;erlang287/351 (81.8% API presence,64 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Selected fd tuple/types/settings/metadata,actual stream/list/packet1/2/4/line/EOF/no-child status behavior verified. Windows local5568/full and idle-reader cancellation belong to216;native original Linux proof is separate. FD TTY/control/flags/concurrent external descriptors/missing standard handles,other platforms/native ABI/resources/scheduling/distribution/upstream/performance remain unfinished. Continue the whole erlang goal with source-guided spawn_opt and hibernate prototypes.

Part216: original215 run completed **4946/4951** plus independent inherited fd **3/8**,with five fd metadata/settings failures in each track;no historical failures. Exact-head Linux CI5567/full passed separately. Fixed fd os_pid to {os_pid,undefined} in singleton/full info and rejected exit_status per original. **5568/full Windows local repair**,all4033 old contracts preserved;five explicit new-fixture corrections retain independent done outcomes. Patched original4951 plus8 inherited fd comparisons pending217. Reporter checkpoint batching retains every final/failure/abort row. Registry437;erlang287/351 (81.8% API presence,64 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. FD TTY/flags/control/concurrent external resource use,native ABI/platform/distribution/resources/upstream/performance remain unfinished;continue whole erlang goal.

Part215: borrowed fd resource transport, actual Linux descriptors/Windows handles, no child os_pid/exit_status;14 compiled parsing/metadata contracts plus8 real pipe/file IO checks and1 idle-reader cancellation. **5567/full Windows local pipeline**, all4033 inherited source/outcome/generated hash/context/policy/finite byte contracts and132 diagnoses/six exclusions preserved. Registry437;erlang287/351 (81.8% API presence,64 missing),lists91/91,maps34/34,gen_server10/41,supervisor14/23,io1/53 unchanged. Original4951 corpus plus8 independent inherited Linux fd IO comparisons and same-head CI pending216. Historical2144937/4937 with5544/full CI remains separate. FD TTY/window-size/flags/concurrent external descriptor lifecycle, native ABI/platform/errno/resource/scheduling/distribution/upstream/performance remain unfinished;continue the whole erlang goal.

Part214:source-built original **4937/4937** and **5544/full same-head CI** atcc37f72. All selected comparisons pass;continue remaining erlang/port scope. [Proof](validation/part-214/differential.json),[guard](validation/part-214/strict-guard.json).170 port source cases (28base/21line/47lifecycle/12packet-boundary/19output-pressure/18message-pressure/25native-options) execute actual owned resources and preserved failure/exit/monitor semantics. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native driver ABI/fd/remaining options/metadata/msgq busy/full scheduling/platform/distribution/resources/upstream/performance remain unfinished.

Part213: remaining spawn-port option parsing now controls real Windows handles and Linux64 GNU libc descriptors: in/out, shared stderr_to_stdout, independent arg0, nouse_stdio and overlapped_io. **5544/full main and isolated draft on Windows**, 25 new source scenarios; all 4008 inherited contracts/hashes/policies/bytes and six exclusions preserved. [Tests](validation/part-213/tests.json), [corpus](validation/part-213/corpus-audit.json). Linux execution, original4937 and same-head CI are pending214; historical2124912/4912 and5519/full remain separate. Registry437; erlang287/351,64missing,81.8% API presence, not semantic completion. Native driver ABI/fd, Windows batch/DOS formats, other libc/32-bit/macOS transport, all errno/resource/scheduling/distribution/upstream/performance contracts remain unfinished.

Part212:source-built original **4912/4912** and **5519/full same-head CI** at064d136. All selected comparisons pass;continue remaining erlang/port scope. [Proof](validation/part-212/differential.json),[guard](validation/part-212/strict-guard.json).145 port source cases (28base/21line/47lifecycle/12packet-boundary/19output-pressure/18message-pressure) execute actual owned resources and preserved failure/exit/monitor semantics. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native driver ABI/fd/remaining options/metadata/msgq busy/full scheduling/platform/distribution/resources/upstream/performance remain unfinished.

Part211:distinct process-to-port signal byte queue with busy_limits_msgq high> and low< hysteresis,disabled/clamped positive limits;Erlang !/send2/send3/send_nosuspend await actual pressure or decline without sending. Protocol close drains accepted writes below the driver high watermark. **5519/full main and isolated draft**,18 new source cases plus OS file-drain check;all3990 inherited fixture contracts/hashes/policies/bytes and six exclusions preserved. [Tests](validation/part-211/tests.json),[corpus](validation/part-211/corpus-audit.json). Original4912 and same-head CI pending212;historical2104894/4894 and5500/full remain separate. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native partial-write accounting/task memory/physical scheduling,C# synchronous host helper,fd/stdio/arg0/shared stderr/remaining options/distribution/resources/upstream/performance remain unfinished.

Part210:source-built original **4894/4894** and **5500/full same-head CI** at2e42c46. All selected comparisons pass;continue remaining erlang/port scope. [Proof](validation/part-210/differential.json),[guard](validation/part-210/strict-guard.json).127 port source cases (28base/21line/47lifecycle/12packet-boundary/19pressure) execute actual owned resources and preserved failure/exit/monitor semantics. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native driver ABI/fd/remaining options/metadata/msgq busy/full scheduling/platform/distribution/resources/upstream/performance remain unfinished.

Part209:real asynchronous output byte queue replaces semaphore-based busy detection. busy_limits_port high/low hysteresis,disabled mode,nosuspend rejection and regular admission resume;queue_size,parallelism scheduling hint and atom line default512. **5500/full local pipeline**,19 new source cases;all3971 inherited fixture contracts/hashes/policies and six exclusions preserved. [Tests](validation/part-209/tests.json),[corpus](validation/part-209/corpus-audit.json). Original4894 and same-head CI pending210;historical2084875/4875 and5481/full remain separate. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native partial-write accounting/scheduling,msgq backpressure,fd/stdio/arg0/shared stderr/remaining options/resources/distribution/upstream/performance remain unfinished.

Part208:source-built original **4875/4875** and **5481/full same-head CI** at99a0c02. All selected comparisons pass;continue remaining erlang/port scope. [Proof](validation/part-208/differential.json),[guard](validation/part-208/strict-guard.json).108 port source cases (28base/21line/47lifecycle/12packet-boundary) execute actual owned resources and preserved failure/exit/monitor semantics. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native driver ABI/fd/remaining options/metadata/busy/full scheduling/platform/distribution/resources/upstream/performance remain unfinished.

Part207:packet1/2 output overflow now accepts the command then closes the real driver with einval/EXIT/DOWN;255/65535 inclusive boundaries,empty frames and malformed iodata distinguish driver failure from badarg. **5481/full main/draft**,12 new source cases. [Tests](validation/part-207/tests.json),[corpus](validation/part-207/corpus-audit.json). Registry437/erlang287/351 unchanged;64missing,81.8% presence,not semantic completion. Original4875 pending208;2064863/4863 with5469/full CI remains separate. Native ABI/fd/remaining options/metadata/busy/platform/full resources/upstream/performance unfinished.

Part206:source-built original **4863/4863** and **5469/full same-head CI** at7485cd7. All selected comparisons pass;continue remaining erlang/port contracts. [Proof](validation/part-206/differential.json),[guard](validation/part-206/strict-guard.json).96 port scenarios (28base/21line/47lifecycle) execute actual owned probes,monitors/aliases/tags/priority/demonitor/death/exit/links. Registry437;erlang287/351,64missing,81.8% API presence,not semantic completion. Native ABI/fd/other options/metadata/busy/full signal/platform/distribution/resource/upstream/performance remain unfinished.

Part205:source-directed port monitors/DOWN/name/alias/tag/priority/demonitor and observer/owner death cleanup;explicit exit/exit_signal normal/custom/kill=>killed,priority/dead/foreign links and actual monitored_by. **5469/full main/draft**,47 new source scenarios. [Tests](validation/part-205/tests.json),[corpus](validation/part-205/corpus-audit.json). Registry437/erlang287/351 unchanged (81.8% presence,64 missing). Original4863 pending206;2044816/4816 with5422/full same-head CI remains historical proof. Native ABI/fd/other options/metadata/busy/full signals/platform/distribution/resources/upstream/performance unfinished;continue the whole goal.

Part204:source-built original **4816/4816** and **5422/full same-head CI** atd86498f. All selected comparisons pass;continue remaining contracts. [Proof](validation/part-204/differential.json),[guard](validation/part-204/strict-guard.json).49 port scenarios execute actual portable child processes,IO/packet/EOF/status,ownership/names/data,callback rejection and command information barrier. Registry437;erlang287/351,64 missing,81.8% API presence,not semantic completion. Full native drivers/fd/all options/metadata/port monitors/exit2/priority links/busy/platform errno/distribution/resources/upstream/performance remain unfinished. Source-directed port monitors and exit are the next unit;whole goal continues.

Part203:source-directed {line,N} mode with original four byte states,CRLF/exact-cap eol/noeol,EOF tail delivery and explicit-close discard. **5422/full main and draft**,21 new source scenarios;437 MFAs unchanged,erlang287/351 (81.8% presence,64 missing). [Tests](validation/part-203/tests.json),[corpus](validation/part-203/corpus-audit.json). Original4816 pending204;2024795/4795 with5401/full CI verified independently. Native drivers/fd/all settings/metadata/monitors/exit2/priority links/busy/platform errno/distribution/resources/upstream/performance remain unfinished. Continue port lifecycle and the whole erlang goal.

Part202:source-built original **4795/4795** and **5401/full same-head CI** at2e345a1. All selected comparisons pass;continue remaining contracts. [Proof](validation/part-202/differential.json),[guard](validation/part-202/strict-guard.json).28 new port scenarios execute actual portable child processes,IO/packet/EOF/status,ownership/names/data,callback rejection and command information barrier. Registry437;erlang287/351,64 missing,81.8% API presence,not semantic completion. Full native drivers/fd/all options/metadata/port monitors/exit2/priority links/busy/platform errno/distribution/resources/upstream/performance remain unfinished. Source-directed line mode is being validated in an isolated prototype;whole goal continues.

Part201: implement13 port MFAs over real owned external-process resources;spawn/spawn_executable,stream/binary/packet1/2/4,args/cd/env,eof/exit status,owner links/shared names/data,close/death cleanup and driver callback rejection. **5401/full local** with28 new source scenarios and an actual executable/OS-PID/owner-death host check. [Tests](validation/part-201/tests.json),[corpus](validation/part-201/corpus-audit.json). Registry437;erlang287/351,64 missing,81.8% API presence,not semantic completion. Original4795 pending202;historical2004767/4767 with5359/full CI remains separate. Native drivers/fd/all options/metadata/busy watermarks/full signal scheduling/port monitors/platform errno/distribution/resource/performance remain unfinished;incoming packets have explicit16MiB managed cap. Continue port coverage and the whole erlang goal.

Part200:source-built original **4767/4767** and **5359/full same-head CI** atb842b49. All selected comparisons pass;continue remaining APIs. [Proof](validation/part-200/differential.json),[guard](validation/part-200/strict-guard.json).46 cookie contracts and all68 independent output contracts checked;one finite map-order alternative and one source-preserving SSA policy unchanged from199. Registry424;erlang274/351,77 missing,78.1% API presence. Full auth/distribution/ports/HAMT/native metadata/resources/upstream/performance remain unfinished;whole goal continues.

Part199:real owned save_calls ring and queued process_flag3 with target/death handling;extend existingprocess_flag2 and process_info2 last_calls. **5359/full main and draft**;42 new source scenarios and32 queued-death/ring host. All3821 inherited source/outcome/hash/context/policy/finite byte contracts preserved. [Audit](validation/part-199/corpus-audit.json),[tests](validation/part-199/tests.json). Registry424;erlang274/351,77 missing,78.1% API presence. Original4767 pending200;1984725/4725 with5315/full same-head CI verified separately. Native BEAM/JIT/internal/sensitive/physical scheduling/heap/resources/upstream/performance parity unfinished;whole goal continues.

Part198:source-built original **4725/4725** and **5315/full same-head CI** at7b90493. All selected comparisons pass;continue remaining APIs. [Proof](validation/part-198/differential.json),[guard](validation/part-198/strict-guard.json).46 cookie contracts and all68 independent output contracts checked;one finite map-order alternative and one source-preserving SSA policy unchanged from197. Registry423;erlang273/351,78 missing,77.8% API presence. Full auth/distribution/ports/HAMT/native metadata/resources/upstream/performance remain unfinished;whole goal continues.

Part197:source-guided current-state monitor_node2/3,dmonitor_node3,disconnect_node1 with actual nodedown and kernel gen_server infinity/retry protocol;**5315/full main and draft**.72 new source scenarios and named host;all3749 old contracts/policies/finite bytes preserved. [Audit](validation/part-197/corpus-audit.json),[tests](validation/part-197/tests.json). Registry423;erlang273/351,78 missing,77.8% API presence. Original4725 pending198;1964653/4653 and5238/full same-head CI remain separate proof. Connected monitor/channel lifetime,active-connect,dynamic naming,transport/resources/upstream/performance unfinished;whole goal continues.

Part196:source-built original **4653/4653** and **5238/full same-head CI** ateb24acd. All selected comparisons pass;continue remaining APIs. [Proof](validation/part-196/differential.json),[guard](validation/part-196/strict-guard.json).46 cookie contracts and all68 independent output contracts checked;one finite map-order alternative and one source-preserving SSA policy unchanged from195. Registry419;erlang269/351,82 missing,76.6% API presence. Full auth/distribution/ports/HAMT/native metadata/resources/upstream/performance remain unfinished;whole goal continues.

Part195:actual auth-service cookie wrappers get_cookie0/1,set_cookie1/2 and source-guided internal atom-key map printing;**5238/full main and draft**.46 new compiled cases;3703 old sources/outcomes/generated hashes/contexts/primary bytes preserved,exactly two194-backed metadata migrations. [Audit](validation/part-195/corpus-audit.json),[tests](validation/part-195/tests.json). Registry419;erlang269/351,82 missing,76.6% API presence. Original4653 pending196;1924605/4607 and194120 diagnoses remain separate. Automatic auth startup/cookie initialization/networking/HAMT/platform/resources/upstream/performance unfinished;whole goal continues.

Part194:120 native compiler/pass/context diagnoses complete,zero compatibility-corpus coverage;**5186/full same-head CI** at3e39638. Node-qualified tuple spawn returns PID after default SSA continuation removal;isolated no_ssa_opt retains done in all three contexts. Raw map printer uses internal atom identity order. [Matrix](validation/part-194/outcome-matrix.json),[guard](validation/part-194/strict-guard.json). Sources/expectations/policies/exclusions unchanged;retain1924605/4607. Registry415;erlang265/351,86 missing,75.5% API presence. Next internal map printer order and narrowly audited fixture policy;whole module continues.

Part193:isolated native investigation now includes both retained192 failures in120 compiler/pass/context evaluations. **5186/full local**;production/MFAs/all3703 fixture contracts and six exclusions unchanged. Native matrix pending194;192 remains4605/4607. [Audit](validation/part-193/reference-audit.json),[tests](validation/part-193/tests.json). Pinned erl_utils.h confirms flatmap atoms use internal identities;display order is not name order. Registry415;erlang265/351,86 missing,75.5% API presence. Repair only after independent diagnosis;whole goal continues.

Part192:source-built original **4605/4607** and **5186/full same-head CI** atde1ea33. 2 discrepancies retained;repair before promotion. [Proof](validation/part-192/differential.json),[guard](validation/part-192/strict-guard.json). All3703 SDK contracts/3697 comparable modules,778 expressions,132 diagnoses,six exclusions and68 independent byte expectations preserved. Registry415;erlang265/351,86 missing,75.5% API presence,not semantic completion. Preserve1884488/4525 and explicit37 output migrations;networking/dynamic naming/nativeGC/host imports/platform/resources/grammar/upstream/performance and remaining APIs continue.

Part191:node-qualified spawn/spawn_link/spawn_monitor2/4 execute actual local callbacks/MFA or create owned local crasher processes for unconnected remote nodes. Atomic monitor/link,group leader inheritance,noconnection EXIT/DOWN/slot cleanup and input/error frames guarded. **5186/full main and draft**,49 new source scenarios;all3654 inherited contracts unchanged. Registry415;erlang265/351,86 missing,**75.5% API presence**,not semantic completion. [Tests](validation/part-191/tests.json),[audit](validation/part-191/reference-audit.json). Original4607 pending192;latest190 evidence is separate. Connected transport/remote execution/handshakes/logger warning parity/resources/upstream/performance and remaining APIs continue.

Part190:source-built original **4558/4558** and **5130/full same-head CI** at565aa8b. All selected comparisons match;continue remaining APIs. [Proof](validation/part-190/differential.json),[guard](validation/part-190/strict-guard.json). All3654 SDK contracts/3648 comparable modules,778 expressions,132 diagnoses,six exclusions and68 independent byte expectations preserved. Registry409;erlang259/351,92 missing,73.8% API presence,not semantic completion. Preserve1884488/4525 and explicit37 output migrations;networking/dynamic naming/nativeGC/host imports/platform/resources/grammar/upstream/performance and remaining APIs continue.

Part189:owned nodes0/1/2/is_alive0 query actual local/named identity and weakly retained foreign PID/port/reference containers decoded into this runtime. Native printf output inserts CR before every LF,repairing188 byte discrepancies;raw display_string/delimiter logic unchanged. **5130/full main and draft**,33 new source cases;3621 inherited sources/outcomes/hashes/contexts/policies unchanged,37 explicit output migrations. Registry409;erlang259/351,92 missing,**73.8% API presence**,not semantic completion. [Tests](validation/part-189/tests.json),[migrations](validation/part-189/output-migrations.json). Original4558 pending190;retain1884488/4525 and1864485/4486. Networking/dynamic naming/nativeGC/host imports/platform/resources/grammar/upstream/performance unfinished. Close0027 after188;open0028.

Part188:original **4488/4525** complete and **5092/full same-head CI** atc1702e7. 37 byte discrepancies retained;repair before promotion. All33 suspension/timer scenarios pass,including corrected public-reference lifetime and wrapped delivery;37 display payloads differ by added CR before LF. [Proof](validation/part-188/differential.json),[mismatches](validation/part-188/mismatches.json),[guard](validation/part-188/strict-guard.json). All3621 source/contracts and68 byte expectations preserved. Registry405;erlang255/351,96 missing,72.6% API presence,not semantic completion. Trace native printf newline layer,repair in189 and continue remaining APIs.

Part187:real erlang display1 uses iterative native term formatting/raw stdout and qualified literal fun references lower through make_fun. Paused timers now invalidate old public references and resume preserved messages/deadlines with fresh private identity,repairing original186 discrepancy. **5092/full main and draft**,39 new modules and one explicit disproved fixture migration;3581 other contracts unchanged. Registry405;erlang255/351,96 missing,**72.6% API presence**,not semantic completion. [Tests](validation/part-187/tests.json),[migration](validation/part-187/fixture-migration.json). Original4525 pending188;retain1864485/4486 and latest full success1844455/4455. Native platform/metadata/HAMT/grammar/scheduler/resources/upstream/performance scope and remaining APIs continue.

Part186:source-built original **4485/4486** and **5051/full same-head CI** at4c0b4a5. 1 native discrepancies retained;repair before promotion.31 process suspension scenarios and31 inherited independent raw-output fixtures executed. [Proof](validation/part-186/differential.json),[guard](validation/part-186/strict-guard.json). Preserve3582 SDK/3576 comparable modules,778 expressions,132 diagnoses and six exclusions. Registry404;erlang254/351,97 missing,72.4% API presence,not semantic completion. Native scheduler/preemption/signal races/cycles/resources/upstream/performance and remaining APIs continue.

Part185:erlang suspend_process1/2 and resume_process1 use real execution pauses,per-owner counts/unless/asynchronous acknowledgments and owner cleanup. Paused receives/PID BIF timers freeze,name timers continue,CPC/kill controls remain admitted. **5051/full main and draft**,31 new source scenarios;all3551 prior contracts preserved. Registry404;erlang254/351,97 missing,**72.4% API presence**,not semantic completion. [Tests](validation/part-185/tests.json),[audit](validation/part-185/reference-audit.json). Original4486 pending186;latest1844455/4455. Native scheduler/preemption/signal races/cycles/resources/upstream suites/performance and remaining APIs continue.

Part184:source-built OTP-29.1.1 original **4455/4455** and **5016/full same-head CI** at13374f5. All31 standard-stream fixtures match independent raw stdout/stderr byte expectations in both runtimes. [Proof](validation/part-184/differential.json),[guard](validation/part-184/strict-guard.json). Preserve3551 SDK/3545 comparable modules,778 expressions,132 diagnoses and six exclusions. Registry401;erlang251/351,100 missing,71.5% API presence,not semantic completion. Native errno/TTY/resources/schedulers/upstream suites/performance and remaining APIs continue.

Part183:erlang display_string1/2 writes real raw standard streams;one-argument form defaults to stderr,flat scalar lists become UTF8,binaries remain byte-exact. **5016/full main and draft**,31 independent output/error fixtures added;all3520 inherited corpus contracts preserved. Registry401;erlang251/351,100 missing,**71.5% API presence**,not semantic completion. [Tests](validation/part-183/tests.json),[audit](validation/part-183/reference-audit.json). Original4455/output-byte comparisons pending184;latest1824424/4424. Native errno cause/resource/scheduler/partialwrite/real Unix TTY coverage and remaining APIs continue. No terminal input injected by checks.

Part182:source-built OTP-29.1.1 original **4424/4424** and **4981/full same-head CI** at2513736. All selected comparisons match;continue remaining APIs. [Proof](validation/part-182/differential.json),[guard](validation/part-182/strict-guard.json). All3520 SDK fixture contracts/3514 comparable modules,778 expressions,132 diagnoses and six exclusions preserved. Twenty purge scenarios match original outcomes;host concurrent admission/current retention/owner type checks remain distinct from native hot-load tests. Registry399;erlang249/351,102 missing,70.9% API presence,not semantic completion. Native resources/global system actor/capacity/autoload/full suites/performance and remaining APIs continue. Close0026 after181;open0027.

Part181:real owned erlang:purge_module/1 prepares the old image,blocks new old-function entries,checks actual executing images,kills old users and waits for monitor/managed unwind before retiring only the old slot. **4981/full main and draft**,twenty native fixtures added;all3500 prior corpus contracts preserved. Registry399;erlang249/351,102 missing,**70.9% API presence**,not semantic completion. [Tests](validation/part-181/final-owner-guard/tests.json),[audit](validation/part-181/reference-audit.json). Original4424 pending182;latest1804404/4404. Current matching functions remain usable;incompatible retired functions fail. Native system actor/process capacity/autoload/physical resources/full suites/performance and remaining APIs continue.

Part180:source-built OTP-29.1.1 original **4404/4404** and **4959/full same-head CI** at0198891. All selected comparisons match;continue remaining APIs. [Proof](validation/part-180/differential.json),[guard](validation/part-180/strict-guard.json). All3500 SDK fixture contracts/3494 comparable modules,778 expressions,132 diagnoses and six exclusions preserved. Nine anonymous static-tail cases added in179 match native outcomes;host matching-code reload checks remain distinct. Registry398;erlang248/351,103 missing,70.7% API presence,not semantic completion. Actual purge admission/old-user termination and remaining APIs continue;native resources/full suites/performance unfinished.

Part179: saved compiler-owned functions select the current image when canonical code matches; different code keeps the captured old image. Anonymous static tail transfers unwind their frames. **4959/full local**, all3491 previous corpus contracts preserved; nine native fixtures added,4404 comparisons pending180. Registry398;erlang248/351,103 missing,**70.7% API presence**,not semantic completion. [Tests](validation/part-179/tests.json),[audit](validation/part-179/reference-audit.json). Latest original1784395/4395 remains historical. Atomic purge admission,old-code-user termination,retired fun errors,native resources/full suites/performance remain unfinished.

Part178: complete source-built pinned original **4395/4395** atfd06982 and **4949/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-178/differential.json),[guard](validation/part-178/strict-guard.json).3485 comparable modules/132 diagnoses/778 expressions/six exclusions preserve177 contracts,including25 new process-code scenarios and inherited static tail cases. Historical158 incomplete4004/4167 remains immutable. Registry398;erlang248/351,103 missing,**70.7% API presence**,not semantic completion. Twenty-five owned process-code scenarios match original OTP;purge admission/matching-code fun retarget remains under development. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part177:erlang check_process_code2/3 uses actual old-image execution and queued process requests;**4949/full local**,all3466 prior corpus contracts preserved,25 native scenarios added. Registry398;erlang248/351,103missing,**70.7% API presence**,not semantic completion. [Audit](validation/part-177/reference-audit.json),[tests](validation/part-177/tests.json). Original4395 pending178;latest1764370/4370. Self/async/other/dead/option-cause/request-identity boundaries and owned callback lifetimes guarded;native priority/dirty/physical stacks/resources/distribution/full suites,purge admission and matching-code fun retarget remain unfinished. Continue whole erlang goal.

Part176: complete source-built pinned original **4370/4370** at49b9792 and **4921/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-176/differential.json),[guard](validation/part-176/strict-guard.json).3460 comparable modules/132 diagnoses/778 expressions/six exclusions preserve175 contracts,includingeight inherited static runtime callback scenarios. Historical158 incomplete4004/4167 remains immutable. Registry396;erlang246/351,105 missing,**70.1% API presence**,not semantic completion. All inherited callback/source/fun scenarios match original OTP;CPC/purge admission remains under development. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part175:real current/old source images and continuation references pass **4921/full main**;draft combined semantic/package proof preserves37 DLL hashes after copying missing unchanged README. Registry396;erlang246/351,105missing,**70.1% API presence**,not semantic completion. All3466 native fixture contracts unchanged;4370 original pending176,latest1744370/4370. [Audit](validation/part-175/reference-audit.json),[tests](validation/part-175/tests.json). Generic fun calls retain caller continuation;heap-held values do not count. CPC/purge APIs,atomic purge admission/matching-code fun retarget/physical resources/full suites/performance remain unfinished. Close0025/open0026;continue whole erlang goal.

Part174: complete source-built pinned original **4370/4370** at5173169 and **4920/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-174/differential.json),[guard](validation/part-174/strict-guard.json).3460 comparable modules/132 diagnoses/778 expressions/six exclusions preserve173 contracts,includingeight new static runtime callback scenarios. Historical158 incomplete4004/4167 remains immutable. Registry396;erlang246/351,105 missing,**70.1% API presence**,not semantic completion. Eight runtime callback scenarios match original OTP;general dynamic fun continuation/code-version admission remains under audit. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part173:static callback tail frame release pass **4920/full local**;all3458 old corpus contracts unchanged,eight original-comparison fixtures added. Registry396;erlang246/351,105missing,**70.1% API presence**,not semantic completion. Original4370 pending174;latest complete1724362/4362. [Audit](validation/part-173/reference-audit.json),[tests](validation/part-173/tests.json). Generic fun continuation/code-image ownership audit,code-version admission/CPC/purge,NIF/full suites/resources/performance unfinished.

Part172: complete source-built pinned original **4362/4362** at8065c3b and **4911/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-172/differential.json),[guard](validation/part-172/strict-guard.json).3452 comparable modules/132 diagnoses/778 expressions/six exclusions preserve171 contracts,includingten new owned source-tail scenarios. Historical158 incomplete4004/4167 remains immutable. Registry396;erlang246/351,105 missing,**70.1% API presence**,not semantic completion. Ten owned source-tail scenarios match original OTP;general dynamic fun continuation/code-version admission remains under audit. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part171:owned source tail dispatch/current-entry owners pass **4911/full local**;all3448 old corpus contracts unchanged,ten original-comparison fixtures added. Registry396;erlang246/351,105missing,**70.1% API presence**,not semantic completion. Original4362 pending172;latest complete1704352/4352. [Audit](validation/part-171/reference-audit.json),[tests](validation/part-171/tests.json). General local/anonymous and non-source tail handling,code-version admission/CPC/purge,NIF/full suites/resources/performance unfinished.

Part170: complete source-built pinned original **4352/4352** at23bbf47 and **4900/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-170/differential.json),[guard](validation/part-170/strict-guard.json).3442 comparable modules/132 diagnoses/778 expressions/six exclusions preserve169 contracts,including13 current-to-old module deletion scenarios. Historical158 incomplete4004/4167 remains immutable. Registry396;erlang246/351,105 missing,**70.1% API presence**,not semantic completion. Selected get_module_info1/2 and predefined module_info0/1 queries now match original OTP;backend digests/compiler inventories remain distinct. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part169:actual delete_module1/check_old_code1 and explicit current-export dispatch pass **4900/full local**;all3435 previous corpus contracts unchanged,13 native fixtures added. Registry396;erlang246/351,105missing,**70.1% API presence**,not semantic completion. Original4352 pending170;latest complete1684339/4339. [Audit](validation/part-169/reference-audit.json),[tests](validation/part-169/tests.json). Old callbacks/IR/descriptors remain owned;purge/process-code admission/tail-frame tracking/hot code/native images/NIF/full suites/resources/performance unfinished.

Part168: complete source-built pinned original **4339/4339** atf9703a3 and **4884/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-168/differential.json),[guard](validation/part-168/strict-guard.json).3429 comparable modules/132 diagnoses/778 expressions/six exclusions preserve167 contracts,including28 literal-attribute scenarios. Historical158 incomplete4004/4167 remains immutable. Registry394;erlang244/351,107 missing,**69.5% API presence**,not semantic completion. Selected get_module_info1/2 and predefined module_info0/1 queries now match original OTP;backend digests/compiler inventories remain distinct. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part167:improper literal attributes now preserve Cons/Nil directly, matching v3_core.erl is_list/1. **4884/4884/full local**,four new boundary fixtures;registry394,erlang244/351,107missing,69.5% API presence,not semantic completion. Prior native166 **4334/4335** discrepancy retained;corrected one wrong published assertion with explicit ledger,3430 other prior fixtures unchanged. Next exact-head4339 original/4884 CI verification and actual current/old module lifecycle. [Tests](validation/part-167/tests.json),[correction](validation/part-167/corrected-fixture-contract.json).

Part166: complete source-built pinned original **4334/4335** atb153f03 and **4880/full same-head CI**. 1 native discrepancies retained;repair next. [Proof](validation/part-166/differential.json),[guard](validation/part-166/strict-guard.json).3425 comparable modules/132 diagnoses/778 expressions/six exclusions preserve165 contracts,including24 new literal-attribute scenarios. Historical158 incomplete4004/4167 remains immutable. Registry394;erlang244/351,107 missing,**69.5% API presence**,not semantic completion. Selected get_module_info1/2 and predefined module_info0/1 queries now match original OTP;backend digests/compiler inventories remain distinct. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part165:literal source attributes/explicit vsn and metadata-free code/fun fingerprints pass **4880/full local**. All3407 prior sources/expectations/generated hashes/contexts/policies,132 diagnoses,778 expressions/six exclusions preserved. [Audit](validation/part-165/reference-audit.json),[tests](validation/part-165/tests.json). Registry394;erlang244/351,107missing,**69.5% API presence**,not completion. Actual C# declaration/assembly metadata,not copied BEAM checksums/compiler settings. Original4335/same-head CI4880 pending166;latest complete native1644311/4311. Remote fun attributes/docs/type/compiler directives/optimizer inventories/hot code/NIF/distribution/resources/full suites/performance unfinished;continue whole goal.

Part164: complete source-built pinned original **4311/4311** atf64c951 and **4855/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-164/differential.json),[guard](validation/part-164/strict-guard.json).3401 comparable modules/132 diagnoses/778 expressions/six exclusions preserve163 contracts,including18 new owned module-information scenarios. Historical158 incomplete4004/4167 remains immutable. Registry394;erlang244/351,107 missing,**69.5% API presence**,not semantic completion. Selected get_module_info1/2 and predefined module_info0/1 queries now match original OTP;backend digests/compiler inventories remain distinct. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part163:owned current-code get_module_info1/2 and generated module_info0/1 pass **4855/full local**. All3389 prior sources/expectations/generated hashes/contexts/policies,132 diagnoses,778 expressions/six exclusions preserved. [Audit](validation/part-163/reference-audit.json),[tests](validation/part-163/tests.json). Registry394;erlang244/351,107missing,**69.5% API presence**,not completion. Actual C# declaration/assembly metadata,not copied BEAM checksums/compiler settings. Original4311/same-head CI4855 pending164;latest complete native1624293/4293. User attributes/optimizer inventories/hot code/NIF/distribution/resources/full suites/performance unfinished;continue whole goal.

Part162: complete source-built pinned original **4293/4293** at4dcc7c6 and **4834/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-162/differential.json),[guard](validation/part-162/strict-guard.json).3383 comparable modules/132 diagnoses/778 expressions/six exclusions preserve161 contracts,including five whitespace-only form-boundary migrations. Historical158 incomplete4004/4167 remains immutable. Registry392;erlang242/351,109 missing,**68.9% API presence**,not semantic completion. Selected bootstrap pre_loaded, named BIF/private references and scanner form boundaries now match original OTP. Native schedulers/magic resources/distribution/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part161:actual pre_loaded boot catalogue,named BIF/private references and form-boundary repair pass **4834/full local**. Five whitespace-only source migrations retain all3354 generated hashes/expectations/policies;other3349 sources/127 old diagnostic commands/778 expressions/six exclusions unchanged. [Ledger](validation/part-161/fixture-migration.json),[audit](validation/part-161/reference-audit.json). Registry392;erlang242/351,109 missing,**68.9% API presence**,not completion. Original4293/same-head CI pending162;historical1604119/4253 incomplete,all18 loading/28 process-table/71 reference-text cases actually matched;latest complete1564121. Native images/resources/hot code/remote captures/import attributes/full suites/performance unfinished;continue whole goal.

Part160:incomplete source-built original **4119/4253 passed,134 unexecuted**,zero executed mismatches. All18 loading queries,28 process-table and71 reference-text modules match;erl_parse rejects the next private-function fixture because done.loaded lacks form-separating whitespace. **4792/full same-head CI** at1dc4be2. [Raw failure](validation/part-160/differential.json),[guard](validation/part-160/strict-guard.json). Sources/expectations/hashes/policies/exclusions unchanged;latest complete success1564121. Registry391;erlang241/351,110 missing,68.7% API presence. Retain exact rejected source,repair scanner form-dot boundaries and ledger whitespace-only fixture corrections. Isolated pre_loaded/named-reference draft passes4823/full but remains unpromoted;whole goal continues.

Part159:local reference text/allocator carry and exact183-signature function resolution pass **4792/full local**. Three loaded sources qualified with [migration ledger](validation/part-159/fixture-migration.json);other3272 modules/all old expectations/policies,120 diagnoses,778 expressions/six exclusions preserved. Registry391;erlang241/351,110 missing,**68.7% API presence**,not completion. New-head native4253/same-head CI pending160;latest complete native1564121;158 incomplete4004/4167 retained. pre_loaded0 is auto-imported. Connected channels/magic resources/schedulers/import attributes/full suites/performance unfinished;continue whole erlang goal.

Part158:incomplete source-built original **4004/4167 passed,163 unexecuted**,zero executed mismatches;erl_lint rejects unqualified loaded/0 before comparison. **4702/full same-head CI** at5128765. [Raw failure](validation/part-158/differential.json),[guard](validation/part-158/strict-guard.json). Sources/expectations/hashes/policies/exclusions unchanged;latest complete success1564121. Registry389;erlang239/351,112 missing,68.1% API presence. Preserve rejected source as a permanent diagnosis,audit compiler auto-import/call resolution and explicitly qualify only invalid fixtures before rerun. Reference text remains isolated;whole goal continues.

Part157:actual current-code module_loaded1/loaded0 and bounded process-table processes_iterator0/processes_next1 pass **4702/full local**.46 new modules/two lifecycle host checks/four exports. [Audit](validation/part-157/reference-audit.json),[preservation](validation/part-157/corpus-audit.json). All3229 old modules/120 diagnoses/778 expressions/six exclusions preserved. Registry389;erlang239/351,112 missing,**68.1% API presence**,not module completion. Original4167/same-head CI pending158;latest complete native1564121. Hot-code/on_load/NIF/lock-free/reduction/distribution/resource prerequisites unfinished;continue whole goal.

Part156: complete pinned original **4121/4121** at b4db97e and **4650/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-156/differential.json), [strict guard](validation/part-156/strict-guard.json). All3223 sources/independent expectations/hashes/contexts/policies,120 diagnoses,778 expression inputs and six exclusions preserved from155, including320 packet sources. Registry385; erlang235/351,116 missing,67.0% API presence,not whole-module completion. Module-loading queries pass4671 local tests in an isolated draft; their native proof remains pending. Continue the whole goal.

Part155: source-directed decode_packet/3 implements all packet selectors, options, framing, HTTP and TLS; **4650/full local**, 320 new independent module contracts. [Audit](validation/part-155/reference-audit.json), [preservation](validation/part-155/corpus-audit.json). All2909 old modules/120 diagnoses/778 expressions/six exclusions preserved. Registry385; erlang235/351, 116 missing, **67.0% API presence**. New-head4121 original and4650 CI pending156; latest fully successful original1543801. Managed binary copies/resources/error-stack metadata remain separate scope. Continue the whole goal.

Part154: complete pinned original **3801/3801** at1122925 and **4329/full same-head CI**. all selected comparisons match;continue remaining APIs. [Proof](validation/part-154/differential.json),[strict guard](validation/part-154/strict-guard.json). All2903 sources/independent expectations/hashes/contexts/policies,120 diagnoses,778 expression inputs and six exclusions preserved from153. Registry384;erlang234/351,117 missing,66.7% API presence,not whole-module completion. Packet289/289 isolated draft remains unverified natively;whole goal continues.

Part153: record expansion/compiled tuple-test repair plus four identifier-text exports and character literals pass **4329/full local**. [Three-premise correction ledger](validation/part-153/record-premise-corrections.json),[audit](validation/part-153/reference-audit.json). All2782 prior sources unchanged;three explicit expected corrections/two generated hash changes only;all103 old diagnoses/six exclusions/policies preserved.77 identifier/41 character/9 record modules,17 scanner diagnoses,two host checks. Registry384;erlang234/351,117 missing,66.7% API presence. Original3801/same-head4329 CI pending154;152 failures retained. Packet75/75 is isolated;whole goal continues.

Part152: complete original **3654/3657**,three record-predicate discrepancies preserved;**4179/full same-head CI** at5dae8cf. All16 startup/18 inspection/28 clock modules and103 diagnoses match;literal guard repair verified. [Failures](validation/part-152/mismatches.json),[guard](validation/part-152/strict-guard.json). Signed negative literals evaluate arguments natively;one compiled big-size apply differs from weak-BIF premise. Sources/expectations/hashes/policies/exclusions unchanged. Registry380;erlang230/351,121 missing;latest complete success140. Audit then repair;whole goal continues.

Part151: repair is_record3 guard literal-name/literal-integer-or-atom-size restrictions;**4179/full local**. Preserve exact150 aborted source as a rejection diagnosis;new valid literal guard slot,four positives minusone invalid andsix diagnoses. [Migration](validation/part-151/guard-fixture-migration.json),[audit](validation/part-151/reference-audit.json). All other2778 modules/all97 old diagnoses/six exclusions/policies unchanged. Registry380;erlang230/351,121 missing. Original3657/same-head4179 CI pending152;whole goal continues.

Part150: incomplete original run **3517/3648 passed,131 unexecuted**,zero executed mismatches;native erl_lint rejects dynamic is_record3 guard before comparison. **4170/full same-head CI** at f42149b. [Raw failure](validation/part-150/differential.json),[guard](validation/part-150/strict-guard.json). No source/expected/policy/exclusion changes;latest complete native success140. Registry380;erlang230/351,121 missing,65.5% API presence. Repair guard restrictions and rerun full pinned corpus;whole goal continues.

Part149: actual startup link/monitor/handshake,atomic named registration,four-key process_info2,owned clock monitors and tuple-record predicates pass **4170/full local**.107 new modules/four compiler diagnoses/three exports;[audit](validation/part-149/reference-audit.json). All2672 prior source/expectation/generated hashes and six exclusions preserved. Explicit36 historical trapped caller contexts and exactly two no_ssa_opt spawn policies retain failed default-native evidence. Original3648/same-head CI pending150. Registry380;erlang230/351,121 missing,65.5% API presence;native records/time-warp/full inspection/ports/distribution/resources unfinished. Continue whole goal.

Part148: **90 native diagnoses completed**,zero compatibility-corpus coverage;**4054/full same-head CI** at3d9a71c. SSA optimization is isolated as the cause of missing continuation in two unchanged spawn cases;no_copt/no_postopt do not repair it. [Matrix](validation/part-148/outcome-matrix.json),[guard](validation/part-148/strict-guard.json). Four startup errors retain trap-context dependency. Preserve failed144 and default compiler outcomes. Next actual startup/state/clock/record implementation with explicit context and narrowly documented no_ssa_opt policy. Registry377;erlang227/351,124 missing;whole goal continues.

Part147: isolated native compiler-pass tooling passes **4054/full local**,one new permanent protocol check;90 native diagnoses planned148,zero local native coverage. Pinned spawn/1 type inference conflicts with accepted fun/MFA wrappers;actual pass remains unverified. [Audit](validation/part-147/reference-audit.json). Runtime/MFAs/fixtures/expectations unchanged;144 failures retained. Registry377;erlang227/351,124 missing,64.7% API presence. Continue startup repair and whole goal.

Part146: **36/36 native diagnostic evaluations completed**,zero compatibility-corpus coverage;**4053/full same-head CI** at11f8b8e. Four startup discrepancies depend on trap_exit. Two spawn sources lose monitor/receive/done continuation in default native compiled run/0;disabled optimizations retain it and return done. [Matrix](validation/part-146/outcome-matrix.json),[guard](validation/part-146/strict-guard.json). No source/expectation/exclusion rewrite or resolved144 claim. Registry377;erlang227/351,124 missing,64.7% API presence. Continue startup repair and isolate compiler pass;whole goal remains unfinished.

Part145: native investigation tooling passes **4053/full local**;36 targeted native compiler/context evaluations planned146,zero run locally. Source confirms adapters defer startup links incorrectly;repair follows actual native diagnosis. All production sources,2672 fixture sources/expectations/hashes and six exclusions unchanged. [Audit](validation/part-145/reference-audit.json). Failed1443531/3537 retained;latest successful original140. Registry377;erlang227/351,124 missing,64.7% API presence. Whole goal continues.

Part144: complete **3531/3537 original**,six discrepancies preserved;**4052/full same-head CI** at e8a5cc9. All79 new exit/link contracts match. Fresh caller repairs two trap_exit premises;four historical linked-init outcomes change and two PID results persist. All sources,independent expectations,generated hashes and six exclusions preserved. [Failures](validation/part-144/mismatches.json),[proof](validation/part-144/remote-checkpoint.json). Registry377;erlang227/351,124 missing,64.7% API presence. Latest fully successful original140. Audit native linked-init signals and compiled PID outcomes before promoting clock/record drafts. Whole goal continues.

Part143: four priority link/exit exports,pending alias/link signal resolution and safe terminal cleanup;repair monitored-spawn group-leader inheritance. **4052/full local**,79 new modules and128-child host check. [Audit](validation/part-143/reference-audit.json). Registry377;erlang227/351,124 missing,64.7% API presence. All141 fixtures/six exclusions preserved;original3537 and same-head4052 CI pending144. Whole erlang goal continues;real ports/distribution/native scheduler/full metadata and resources unfinished.

Part142: complete **3454/3458 original**,four new spawn discrepancies preserved;**3968/full same-head CI** at59992ef. [Failures](validation/part-142/mismatches.json), [proof](validation/part-142/remote-checkpoint.json). All old successful native results/all141 sources/six exclusions preserved. Registry373;erlang223/351,128 missing,63.5% API presence. Latest successful original140. Next: align native fresh-child execution context without altering fixtures,resolve PID outcomes,then priority signals/links and monitored-spawn inheritance. Whole goal continues.

Part141: group-leader inheritance, five group_leader/MFA spawn exports, spawn/1 child-apply repair and monitored io:format/2 protocol; **3968/full local**,60 new module contracts and128-writer host check. [Audit](validation/part-141/reference-audit.json). Registry373; erlang223/351,128 missing,63.5% API presence. All139 fixtures and six exclusions preserved. Original3458 and same-head3968 CI pending142; latest verified140. Whole erlang goal active; connected distribution/native scheduler/full I/O prerequisites unfinished.

All current compatibility entries are implemented or partially compatible, not globally verified compatible. Source-driven regressions do not replace running OTP 29.1.1. Latest selected proof:1380/1380 at4992a98 (778 expressions,523 compiled modules,79 diagnostics), with1574 same-head CI tests; see [part098](validation/part-098/remote-checkpoint.json). The historical exact-version 183-case corpus passed at 3990623 in run 37999487360, including float/UTF/numeric-coercion and literal-string additions; only these value/error cases are verified, not full modules, stacks, signal effects or reference suites. Earlier failed-run diagnoses remain in CHANGELOG.

Anonymous fun matching now shadows captured values separately per clause, preserving a capture in fallback clauses whose own head does not bind that name. Three regressions cover tuple-head mismatch, guard failure and bit-pattern fallback. Named/external fun forms and full scope combinations remain pending.



- Scheduling uses CLR continuation execution with expression reductions; arbitrary C# callbacks cannot be preempted. Local process completion denotes logical death and signal publication, not guaranteed completion of arbitrary host callback cleanup. No BEAM scheduler fairness guarantee.
- Local links/monitors and mailbox delivery are lock-serialized. Atomic local spawn_monitor and iterative link-failure propagation are implemented. Full Erlang signal queues, priority messages, aliases, spawn_request, distributed identity and monitor option variants are pending.
- PID/port/reference identities currently have 64-bit IDs. Wider reference ID vectors, exact distributed identity ordering and external fun terms are incomplete.
- Signed zeros are distinct under exact equality for OTP 29.1.1. Numeric equality ignores the sign. Map key ordering puts integer types before float types. Atom ordering compares Unicode codepoints. Float nonfinite values are rejected. Atom interning/table limits and complete Unicode literal escapes are pending.
- Map source construction/updates/patterns now use exact keys and support the existing guard-expression subset. Map comprehensions, the full map BIF/guard set and complete oracle verification are pending. Bitstring source construction/patterns support integer/binary/float/UTF segments, sizes/units and byte order, signed integer extraction, guard sizes and prior-segment bindings. Float construction uses 16/32/64 bits with direct binary16 rounding and explicit nearest-even integer conversion; narrowing may retain infinity bits, but decoding infinity/NaN fails matching. Zero-width float patterns bind positive zero. Local tests pass; 183 selected cases, including 31 UTF and 23 new literal-string cases, match OTP at 3990623. UTF8/16/32 use strict scalar decoding, including noncharacters and unaligned offsets. UTF literal strings expand into scalar segments. All explicit UTF sizes/units, including literal undefined, are rejected. The earlier explicit-size abort and correction remain historical evidence in part 016; the corrected current run is complete. Integer/float literal-string construction now supports per-codepoint sizes/units/endian, one size evaluation and empty-string validation. Non-default non-UTF strings remain forbidden in patterns by the pinned lint contract. Static all sizes are rejected for non-binary segments during parsing; a variable evaluating to all remains a runtime size check. Complete scopes, error ordering/resource boundaries and compiled-reference comparison remain pending. Remaining source gaps include records, includes/macros, comprehensions, try/catch/after, if, types/specs, external/named fun references and dynamic module calls. Unsupported syntax produces diagnostics rather than a language rewrite approximation.
- Local module tail calls through sequences/case/receive are trampolined. Anonymous/named fun tail calls and all other compiled continuation forms are not complete; deeply nested non-tail calls may exhaust CLR stack.
- Error stack frames are currently placeholder empty lists. Complete Erlang exception shapes, stacktrace capture, badfun/badarity/undef argument details and complete arithmetic error contracts need differential hardening. Shared nearest-even integer conversion and per-operand finite checks now cover mixed arithmetic and integer /; six selected arithmetic oracle cases match in the complete 183-case corpus; broader inputs/errors remain unverified.
- Map guards is_map/map_size/map_get/is_map_key use the existing exact map-key contract. Nonmaps raise {badmap,Value}; map_get missing keys raise {badkey,Key}; guard errors reject the guard alternative. Arbitrary maps module calls remain illegal in guards. Differential outcomes now compare value or exception class/reason; stack traces, signals and side effects require separate future comparison tracks.
- is_bitstring accepts binary and non-octet BitString values; bit_size returns bits and byte_size rounds up for partial bytes. Non-bitstrings produce badarg for size BIFs. Current representations have int-sized bit lengths; larger BEAM/resource boundaries and error stack fidelity are unverified.
- gen_server has call/cast/info/stop, C# callbacks and reference-monitor replies. It lacks alias-based late-reply suppression, full OTP exception context, callback module adaptation, sys protocol, hibernation, continue/timeouts, name variants and hot upgrades. Late replies after timed-out calls can remain in the caller mailbox.
- Supervisor strategies/policies/intensity and ordered shutdown exist. Dynamic child APIs, auto_shutdown/significant children, complete childspec validation, restart retries, complete startup-failure contracts and nested-supervisor shutdown contracts are pending. Child factories must return a live, long-running process.
- io:format supports only ~s, ~p, ~w, ~n and ~~; many formatting directives, devices and Unicode/iodata variants are absent. BIF/MFA error compatibility is only partial.
- Hybrid blocks are recognized at selected C# boundaries and require async context with `erlangProcess`. There is no implicit C# local conversion. Each block has a fresh Erlang binding scope. Synchronous receive, arbitrary inline tuples/calls/operators in C#, cross-block bindings, diagnostics column maps and debugger stepping are pending.
- Compiler output currently constructs an AST executed by the C# evaluator. Direct operation lowering/optimized IR is pending. Module AST collections are trusted compiler structures and not a hostile-input sandbox.
- The package supports the pinned SDK/net10.0 prototype. Other SDKs/TFMs, design-time IDE builds and publish/trimming/AOT compatibility are unverified.
- Inventory exports are extracted before conditional/macro expansion. Source modules, explicit exports and BIF declarations do not establish complete effective public-contract coverage.
- Distributed Erlang, ETS/DETS, code loading/upgrades, NIF/ports execution, applications, gen_statem/gen_event and the remaining OTP libraries are Not started.

Reference comparison currently evaluates expressions with erl_eval. Compiled-reference-module/optimizer equivalence and full reference compiler suites are separate unfinished tracks.

Parts 018–019 are code-organization refactors. Domain constants and compiler diagnostic builders preserve the existing literal values, diagnostic texts/codes/offsets and grammar. Local validation was rerun; reference results remain attributed to their historical tested heads. These parts add no semantic compatibility claim or new boundary.

Part 020 changes source-file organization only: namespace-level types now each have a matching file, with nested declarations preserved. Source/C# debug file and line locations change; no grammar, term, API or runtime algorithm changes. The local full pipeline and type-token/layout audit pass; no new reference-suite coverage is claimed.

Part 021 is a style/constant/journal refactor, with a development-only SDK Roslyn checker. Existing code tokens and literal values match after domain-constant/message-builder expansion; no grammar/runtime/MFA change is claimed. C# source/debug line positions and journal locations change. Historical reference results remain attached to their actual head. The style utility's SDK dependency is not a production BEAM or runtime dependency.

Part 022 only names existing ETF numbers. Nesting depth 256, default byte limit and support for at most two reference ID words remain implementation bounds. Numeric tags, field/header sizes, thresholds and compression buffer behavior are unchanged; no ETF compatibility expansion or new pinned-oracle case is claimed.

## Part 023 — Readable switch expressions

Switch expressions place the opening brace, each arm and the closing brace on separate lines. The SDK-backed style tool enforces this throughout ordinary C# sources and full validation checks it. TermOrder.Rank, Parser.Precedence and Semantics.Variables preserve their exact non-trivia token streams, values and pattern order. The independent guarded-pattern probe rejects compact layout, repairs it and passes a second check while preserving a string containing switch-like text. No new Erlang feature, MFA, compatibility promotion or dependency. Current 299-test/full integration reports are saved in validation/part-023; the 160-case oracle evidence remains historical at 666c4b5 and was not rerun.

## Part 027 — List sequence resource boundary

lists:nth/2 and nthtail/2 use iterative Cons traversal, including valid improper prefixes. Sequence values/count calculations use BigInteger. Materialized seq/2,3 results exceeding int.MaxValue elements raise system_limit before allocation; this is an implementation bound, not claimed OTP behavior. Smaller allocations may still exhaust host resources. Selected function_clause/badarg/value contracts have permanent local tests and 36 pending oracle cases; complete stacks/resources/applicable inputs remain unverified. Readiness declaration percentages do not quantify semantic compatibility.

## Part 028 — Evidence update

All 36 selected lists values/class/reason cases now match within a complete **219/219** exact-version result at 6f34dc9. This supersedes part-027's pending reference status only for those selected cases. The sequence count resource bound and full stack/input/side-effect limitations remain. No new runtime/compiler semantics or dependency in this part.

## Part 029 — Key-search architecture scope

Key-search position and small-key fast path model the pinned 64-bit reference small integer representation. 32-bit BEAM position boundaries are not verified. The small integer/float element rounded-double comparison is deliberately local to key search; global numeric equality, exact member/2 and map keys are unchanged. Reverse/1 now distinguishes short-clause function_clause from reverse/2 badarg on longer improper lists. Value/class/reason regressions pass locally; full stacks/resources/reductions remain unverified.

## Part 030 — Selected reference confirmation

All 30 added key-search/reverse cases match within complete 249/249 at 85bd19f, superseding the part-029 pending status for those cases only. Position architecture scope, full stacks/resources/reductions and compiled-reference-module boundary remain. No runtime/compiler semantics changed in this evidence checkpoint.

## Part 031 — Module comparison scope

The new reference track compiles full fixture modules with normal OTP compiler optimizations and invokes run/0; .NET emits actual generated C# Release assemblies and runs their AST/evaluator definitions. This checks selected compiled-module behavior and generation integrity, not full optimizer equivalence/native lowering or stack/debug mappings. Existing expression reports remain erl_eval evidence. No language/runtime semantics changed; compile/load infrastructure failure is kept separate from a compared value/class/reason mismatch. The initial host SDK memory failure and bounded-process retry are preserved separately.

## Part 032 — Compiled-module evidence boundary

Selected 14 generated C# Release assembly/default-optimized BEAM module outcomes now match within complete 263/263 at b13b56a, alongside the preserved 249 expression cases. Earlier pending module status is superseded only for those fixtures. Generated code remains AST/evaluator-based; full optimizer equivalence/native lowering/compile warning diagnostics/stack mappings/signals/resources/reference suites remain unverified. No semantic implementation changed in this evidence-only checkpoint.

## Part 033 — Atom representation boundary

A fixed ten-name immutable object cache reduces repeated factory allocations; arbitrary names remain uncached. Name-based equality/hash/order is preserved, including freshly constructed Atom objects. CLR reference identity is not a semantic test for Erlang equality. This is not the BEAM global atom table and does not establish its atom-count/length/resource limits. Existing oracle evidence remains at b13b56a; no new oracle/performance measurement here. Independent test fixture atoms are intentionally kept with their source examples; only protocol wrappers share domain constants.

## Part 034 — Compiled bit-order and closure regressions

Added twelve original compiled module fixtures: observable value/size order via process dictionary; value-before-size and size-before-next-value exceptions; delayed invalid integer/size/UTF validation versus a later throw; size binding used by the next segment; captured binary size; failed bit-clause binding rollback; guarded shadow/fallback; captured map key/shadowed value; nested body-local capture. The permanent fixture loop now executes **26** actual generated C# Release assemblies, with independent expected values. Local test count is **381**; no grammar/runtime MFA change.

The existing **249 expression cases** and earlier **14 module sources/expected values/generated hashes** remain unchanged. The current runner plans **275 cases:249 expressions +26 modules**. New optimized-reference outcomes await the exact-version published-head workflow; historical263/263 at b13b56a remains scoped part-032 evidence. No optimizer/full stack/resource/signal compatibility promotion. Readiness compares immutable part-033 tests; **56 MFAs**, delta0, lists13/91 unchanged. Full assignment approximately5%.

## Part 035 — Bit construction scope correction and explicit compiler rejection track

Initial published-head oracle38014541956 atc9ca96a was incomplete:249 expressions and19 modules matched (268 executed), then OTP rejected <<1:(S=4),2:S>> with unbound_var S. The implementation had incorrectly accepted a binding from one construction subexpression in a sibling. The raw aborted report and same-head381-test CI are preserved in validation/part-035; they are not275/275 proof.

Corrected Semantics: check each field value and size against independent copies of the binary's incoming scope, then merge/export bindings after the complete binary. Runtime value/size evaluation order and pattern segment binding rules are unchanged. The invalid fixture moved into a dedicated compiler-diagnostic corpus; its positive replacement reads S after the binary. Added independent-binding/prebound positives. Current runner plans **249 expressions +28 compiled modules +5 compiler-diagnostic cases =282**; diagnostics compare specific normalized OTP reasons and independent ERL006/message expectations.

Full local pipeline passes **389/389** plus warning-free build, generated/hybrid/incremental/negative/clean/local package/CLI/readiness checks. Current28 module fixtures execute generated C# Release assemblies. All249 expression sources and earlier14 reference-confirmed module sources/expectations/generated hashes are preserved. New corrected-head reference comparison remains pending. Registry56/delta0 versus immutable part034; lists13/91 and approximately5% overall unchanged. [Local tests](validation/part-035/tests.json), [initial failure](validation/part-035/initial-aborted-differential.json). Historical complete263/263 remains part032; no full grammar/optimizer/stack/resource promotion.

## Part 036 — Verified construction scope and three comparison tracks

Corrected-head f0ff362 passes **249/249 expressions +28/28 compiled modules +5/5 compiler-diagnostic cases =282/282**, complete/version verified, zero mismatches/aborts. The reference compiler now confirms all five expected unbound_var rejections; C# independently returns ERL006 and the expected variable message. Positive modules confirm selected value/size order, delayed-validation error priority, exported-after-binary bindings, prebound/independent bindings and closure scope outcomes.

Same-head Windows CI passes **389/389** and full build/generated/hybrid/incremental/disabled-preprocessing/clean/local PackageReference/CLI/readiness integration. [Raw proof/provenance](validation/part-036/remote-checkpoint.json), [source/expected/hash audit](validation/part-036/corpus-audit.json). The initial incomplete268-case run at c9ca96a remains preserved in part 035; it is superseded only for the corrected fixture corpus, not reclassified as successful. Registry 56/delta 0, lists 13/91 and approximately 5% overall remain unchanged. Readiness compares immutable part 035 local tests.

All249 expression sources and current 28 module sources/independent outcomes/generated hashes and 5 diagnostic sources/reasons/C# code/messages match. Default-optimized selected compiled outcomes and normalized unbound-variable reasons are verified; full grammar/scoping/optimizer/native lowering/warnings/annotations/debug stacks/resources/signals/reference suites remain unfinished. No runtime MFA or whole-module status promotion.

## Part 037 — Iterative lists:last/1 and lists:split/2

Implemented and registered last/1 and split/2 from audited OTP-29.1.1 contracts. last requires a nonempty proper list; empty/nonlist/improper inputs raise function_clause. split validates integer/nonnegative count and initial list shape; zero/exact prefix succeeds even with an arbitrary improper tail, proper overrun raises badarg, improper overrun raises function_clause. BigInteger counts are not narrowed. Returned elements/suffix retain identity; traversal is iterative with no artificial length cap.

Local full pipeline passes **414/414**, including 58 direct MFA tests, 22 new value/error cases and a 100001-element traversal/identity regression. Build, style, generated/hybrid/incremental/negative/clean/local PackageReference/CLI/readiness pass. [Immutable local evidence](validation/part-037/tests.json), [integration](validation/part-037/integration-results.json), [corpus preservation](validation/part-037/corpus-audit.json). Registry **58 (+2)**; lists **15/91 (16.5% declaration presence)**; erlang40/351, maps2/34, io1/53 unchanged. Readiness delta uses immutable part036 CI tests. Whole modules remain Partially compatible; approximately5% overall is a coarse estimate, not semantic coverage.

The exact-version runner now plans **271 expressions +28 modules +5 diagnostics =304**. All earlier249 expression inputs/dynamic initializer and 28 module source/expected/generated hashes are preserved. New-head reference and CI checks are pending publication/dispatch. Historical282/282 at f0ff362 remains previous-head proof only. No stack/resource/full-suite equivalence or whole-module promotion.

## Part 038 — Verified last/split reference boundaries

Exact implementation head **f20113cbda21d1335ef00a71b1fdffa226679bb4** passes **271/271 expressions +28/28 compiled modules +5/5 diagnostics =304/304**, complete/version verified, no failures/aborts. Reference OTP-29.1.1 was built from pinned source. The22 new last/split cases confirm proper/improper/empty/nonlist/count boundaries, including arbitrary returned tails and badarg versus function_clause. Earlier249 expression sources and28 module sources/independent outcomes/generated hashes plus5 diagnostic reasons/code/messages match preserved fixtures.

Same-head Windows CI passes **414/414** and full build/generated/hybrid/incremental/disabled-preprocessing/clean/local packages/consumer/CLI/readiness. [Raw proof/provenance](validation/part-038/remote-checkpoint.json). Oracle run [38017470376](https://github.com/develmax/Erlang.Net/actions/runs/38017470376); CI run [38017461106](https://github.com/develmax/Erlang.Net/actions/runs/38017461106). Readiness uses immutable part037 local tests:58 MFAs/delta0 in this evidence part; implementation part037 added2, lists15/91 (16.5% declaration presence), erlang40/351, maps2/34, io1/53. No semantic percentage or whole-module promotion; approximately5% overall remains a coarse estimate.

Current type inventory136, zero filename/multiple-type violations; no executable source changes from f20113c. Resource exhaustion, complete error annotations/stacks, full module contracts/reference suites and broader compiler/OTP services remain unfinished. Next audited member/2 exact equality and append/1 improper-tail/error contracts, then grammar and Erlang callback adapters/signals. Historical282/282 at f0ff362 and prior aborted268-case attempt retain their original scope.

## Part 039 — append/1 and existing member/2 boundaries

Implemented lists:append/1 with iterative outer-spine collection and right-to-left concatenation. Empty outer list returns []; singleton returns its arbitrary element unchanged; final elements may be improper lists or any term. Nonlist/improper outer spines raise function_clause before validating earlier prefixes; invalid/improper nonfinal prefixes raise badarg. Reused existing append/2 primitives and retained existing member/2 exact-equality/lazy early-match implementation, with stronger nested/map/bit/signed-zero/improper-tail regressions. Added list-domain names for both existing exports.

Full local pipeline passes **442/442**, including59 direct MFA cases,26 new expression contracts and a100001-element outer traversal/suffix-identity test. Initial441/442 failure was an incorrect new test expectation for signed-zero exact membership, corrected to false using historical pinned proof; runtime code was already correct. [Tests](validation/part-039/tests.json), [integration](validation/part-039/integration-results.json), [initial failure](validation/part-039/initial-tests.json). Registry **59 (+1)**, lists **16/91 (17.6% declaration presence)**, erlang40/351/maps2/34/io1/53 unchanged. Readiness delta uses immutable part038 CI414/58. member/2 is not a newly added MFA; earlier next-step wording is corrected here.

Differential plan **297 expressions +28 modules +5 diagnostics =330**, all271 prior expression sources/dynamic input and28 module sources/independent outcomes/generated hashes preserved. New-head reference/CI comparison awaits publication/dispatch; historical304/304 at f20113c remains scoped prior-head proof. Resource/reduction/stack/full module/reference suites remain incomplete; approximately5% overall is an engineering estimate, not semantic coverage.

## Part 040 — Verified append and exact membership contracts

Exact implementation head **605ef3d3f7d9b6813a0e4d823c7002b2236894a2** passes **297/297 expressions +28/28 compiled modules +5/5 diagnostics =330/330**, complete/version verified, zero failures/aborts. Pinned OTP-29.1.1 source build succeeded. The 26 new append/member cases confirm arbitrary final tails, outer function_clause precedence, malformed-prefix badarg, nested exact equality, signed-zero distinction and early success before improper termination. All 271 prior expression sources and28 module sources/independent outcomes/generated hashes plus5 specific diagnostic reasons/code/messages match preserved fixtures.

Same-head Windows CI passes **442/442** and full build/generated/hybrid/incremental/disabled-preprocessing/clean/local packages/consumer/CLI/readiness. [Raw proof/provenance](validation/part-040/remote-checkpoint.json). Oracle [38018926748](https://github.com/develmax/Erlang.Net/actions/runs/38018926748); CI [38018908551](https://github.com/develmax/Erlang.Net/actions/runs/38018908551). Readiness compares immutable part039 local tests:59 MFAs/delta0 in this evidence part. Implementation part039 added append/1 only; member/2 already existed. lists16/91 (17.6% declaration presence), erlang40/351/maps2/34/io1/53. No whole-module promotion or semantic percentage; approximately5% overall is a coarse estimate.

Type inventory136, no filename/multiple-type violations; no executable source changes from 605ef3d. Initial signed-zero test expectation failure remains preserved in part039; runtime did not require correction. Historical304/304 at f20113c retains its original scope. Resource/reduction/stack/error annotation/full module/reference suites and broad compiler/OTP remain unfinished. Next audited duplicate/2 and flatten/1 nested/improper/resource boundaries, then grammar/Erlang callback adapters/signals.

## Part 041 — Iterative duplicate and nested flatten

Implemented lists:duplicate/2 and flatten/1,2. Duplicate validates nonnegative Integer count, creates cells sharing the immutable value, and has a separately owned local int.MaxValue length cap: larger positive counts raise system_limit before narrowing/allocation. This cap is not verified OTP resource equivalence; huge positive allocations are deliberately excluded from the oracle. Invalid count types/negative counts raise function_clause.

Flatten uses explicit tail-first list-spine frames rather than CLR recursion, preserving leaf order and opaque terms. Only Cons/Nil heads flatten; improper input spines (including nested ones) raise function_clause. flatten/2 accepts Cons/Nil tails, including improper Cons, and preserves their identity without flattening or traversing them. Full local pipeline passes **472/472**, including 62 direct MFA tests,25 new value/error contracts, local-only huge-count guard and 100000-depth/width/shared-value/suffix regressions. [Tests](validation/part-041/tests.json), [integration](validation/part-041/integration-results.json), [corpus audit](validation/part-041/corpus-audit.json).

Registry **62 (+3)**; lists **19/91 (20.9% declaration presence)**, erlang40/351/maps2/34/io1/53 unchanged. Readiness compares immutable part040 CI442/59. New differential plan **322 expressions +28 modules +5 diagnostics =355**, preserving all297 old expression sources/dynamic input,28 compiled sources/independent outcomes/generated hashes and5 diagnostics. Published-head exact oracle and CI are pending; historical330/330 at605ef3d is scoped old-head evidence. Whole modules remain Partially compatible; approximately5% overall is a coarse estimate. Resource/reduction/fairness/stack/annotation/full suite contracts remain unfinished.

## Part 042 — Verified duplicate and nested flatten boundaries

Exact implementation head **3c138b22b7eea5d3a2dbc5b0572aa9b5bf1b6e40** passes **322/322 expressions +28/28 compiled modules +5/5 diagnostics =355/355**, complete/version verified, zero mismatches/aborts. Pinned OTP-29.1.1 source build succeeded. All 25 new duplicate/flatten cases confirm ordinary count/type errors, nested opaque leaves/Unicode/order, malformed spines and the unflattened improper suffix. Huge positive duplicate allocations are excluded; its int.MaxValue local cap and system_limit are local-only policy, not reference resource proof. All 297 prior expressions and28 compiled sources/independent outcomes/generated hashes plus5 specific diagnostic reason/code/message contracts match preserved fixtures.

Same-head Windows CI passes **472/472**, including deep/wide100000 and identity regressions, and full build/generated/hybrid/incremental/disabled-preprocessing/clean/local packages/consumer/CLI/readiness. [Raw proof/provenance](validation/part-042/remote-checkpoint.json). Oracle [38021132556](https://github.com/develmax/Erlang.Net/actions/runs/38021132556); CI [38021119097](https://github.com/develmax/Erlang.Net/actions/runs/38021119097). Readiness compares immutable part041 tests:62 MFAs/delta0 here; part041 added3. lists19/91 (20.9% declaration presence), erlang40/351/maps2/34/io1/53. No semantic percentage or whole-module promotion; approximately5% overall is an engineering estimate.

Current type inventory137, no filename/multiple-type violations; no executable source changes from 3c138b2. Resource allocation/reduction/fairness/stack/annotations/full reference suites and broad compiler/OTP remain unfinished. Historical330/330 at 605ef3d keeps its original scope. Next compiler if guards/alternatives, if_clause and branch binding/export rules through interpreted/compiled/hybrid paths, then Erlang OTP callbacks/signals.

## Part 043 — Domain-owned compiler syntax and runtime export names

Replaced319 string literals across Lexer, Parser, Semantics, Execution and CoreModules with semantic owner constants. Shared operators and erlang function identities live in Erlang.Terms; compiler keywords, punctuation, attributes, bit separators, numeric separators, unsafe-variable markers and receive timeout atoms have separate files. Runtime list/map/io function names and process flags have their own owners; monitor process kind reuses its existing catalog. Division, export arity and bit-specifier slash are distinct constants; minus/attribute/specifier and module/bit-size/unit colon contracts remain separate. No atom cache or runtime behavior change.

Current local **472/472 tests and full integration passed**. [Source-token/value audit](validation/part-043/source-token-audit.json) confirms all319 definition values and all five original implementation token streams after inlining constants. [Corpus audit](validation/part-043/corpus-audit.json) preserves322 expression inputs,28 compiled sources/independent outcomes/generated hashes and5 diagnostic inputs. [Layout](validation/part-043/layout-inventory.json):149 namespace-level types, zero filename/multiple-type violations. Readiness compares immutable part042 CI:62 MFAs/delta0, erlang40/351, lists19/91, maps2/34, io1/53. Declaration presence is not semantic readiness; approximately5% overall remains unchanged.

No new language/API feature or whole-module compatibility promotion. Pinned355/355 at3c138b2 remains historical part042 evidence; no live OTP rerun in this constants-only part. Full grammar, resource/reduction/fairness/stack/reference-suite/OTP scope remains unfinished. Generated C# source templates and independent Erlang fixtures retain their appropriate literal contents. Next substantive feature remains compiler if guards/alternatives, if_clause and branch binding/export rules across interpreted/compiled/hybrid paths.

## Part 044 — If expressions in interpreted, compiled and hybrid execution

Added Expr.If and parser guard clauses using existing ordered zero-pattern Clause selection. Comma conjunctions and semicolon alternatives share the existing guard parser; errors/non-true guards fail, first successful body executes, no selected clause raises error:if_clause. Body errors propagate. Common branch bindings export; partial bindings remain unsafe; guards/bodies do not see other branch bindings. Generated C# emits the AST; module-local tail calls through if use the existing trampoline. Hybrid native if supports nested blocks, quoted atoms and parenthesized guards while preserving ordinary C# if/else via candidate parsing. Valid native expressions still require a terminating dot. Separate error/diagnostic constants follow existing catalogs.

Full local pipeline passes **516/516 tests (+44)**, including24 expression outcomes,8 compiled modules (50000 tail calls),5 compiled diagnostic cases and7 parser/guard/scope/hybrid checks. Generated .erl and native hybrid examples execute if checks in direct and real local-package/installed-CLI paths. Initial509/516 attempt is preserved: seven newly written expression fixtures incorrectly used root sequences; wrap them in case bodies, without changing parser semantics. [Local proof](validation/part-044/tests.json), [integration](validation/part-044/integration-results.json), [pinned source audit](validation/part-044/reference-audit.json).

New oracle plan **346 expressions +36 compiled modules +10 diagnostics =392**, preserving322 previous inputs,28 independent compiled sources/outcomes/generated hashes and5 old diagnostic cases. New unsafe-var fixtures retain construct/line information in normalized reasons; full diagnostic text/annotations/warnings equivalence is not claimed. New-head live oracle and same-head CI are pending;355/355 at3c138b2 remains historical part042 evidence. Source layout151 types/no violations. Registry62/delta0, lists19/91, erlang40/351, maps2/34, io1/53; readiness compares immutable part043 tests. No new MFA or whole-module promotion; overall approximately5% coarse estimate. Full grammar/optimizer/native lowering/resources/reductions/signals/OTP/reference suites remain unfinished.

## Part 045 — Verified if guards, errors and variable export

Exact implementation head **c7e575b54ea04ffa6b58cbe8a4510a20aa5b9797** passes **346/346 expressions +36/36 compiled modules +10/10 diagnostics =392/392**, complete/version verified, zero failures/aborts. Pinned OTP-29.1.1 source build succeeded. All24 new expression results match independent expected outcomes;8 compiled modules confirm selected guards/if_clause/body exceptions/side effects/common export/closure capture/50000 tail calls;5 new compiler rejections confirm unbound variables and unsafe branch exports with construct/line reason fields. Original322 expressions,28 compiled sources/outcomes/generated hashes and5 diagnostic contracts remain unchanged.

Same-head Windows CI passes **516/516** and full generated .erl/native hybrid/incremental/negative/clean/local packages/consumer/CLI/readiness. [Raw proof/provenance](validation/part-045/remote-checkpoint.json), [strict source/hash expectations](validation/part-045/corpus-audit.json), [CI tests](validation/part-045/ci-tests.json). Readiness compares immutable part044 tests:62 MFAs/delta0, erlang40/351, lists19/91, maps2/34, io1/53. No new MFA, whole-module or semantic-percentage promotion; overall approximately5% coarse estimate.

Local full pipeline remains part044 evidence; this part verifies remote same-head full pipeline. Source layout151 types/no violations remains unchanged. Full grammar/optimizer/native lowering/annotations/warnings/source stacks/signals/resources/reductions/OTP/reference suites remain unfinished. Next grammar begin blocks and missing operators with binding/error contracts, then Erlang OTP callback adapters/signals. Historical355/355 at3c138b2 keeps its original scope.

## Part 046 — Begin and all ordinary expression operator spellings

Implemented begin sequences with binding export/order/tail position; bnot,band,bor,bxor,bsl,bsr,and,or,xor and catch. Signed BigInteger operations handle negative/huge counts, arithmetic right shifts and zero; reject nonintegers with badarith. Strict boolean operands both execute before badarg checks. Catch returns normal values/throw payload/EXIT reason or EXIT error+stack, rolls back bindings on failure and marks new bindings unsafe. Logical stack frames retain actual operation/call arguments; full OTP stack annotations/call frames are not equivalent.

Corrected existing match/send equal precedence, right-associative andalso/orelse and non-associative comparison syntax. Strict operator operands use independent incoming scopes and merge bindings; short-circuit RHS bindings are not exported. [Operator matrix](operator-support.json) enumerates33 ordinary unary/binary forms (31 spellings). Record syntax/generators/maybe ?= belong to separate unfinished grammar constructs, not this ordinary expression operator inventory.

Full local pipeline passes **614/614 (+98)**:73 independent value/error expressions,12 generated modules (including50000 begin tail calls),7 diagnostic scope cases,6 parser/hybrid/stack checks. Native begin/operators/catch run in real hybrid and local package consumer; generated compiled modules cover the new constructs. [Tests](validation/part-046/tests.json), [integration](validation/part-046/integration-results.json), [pinned audit](validation/part-046/reference-audit.json). Initial build stopped at a duplicate helper method name; corrected BinaryValue naming, preserved initial-build.log, final full pipeline passed with zero test failures.

Oracle plan **419 expressions +48 modules +17 diagnostics =484**; previous346/36/10 inputs and generated hashes preserved. New-head live comparison/CI pending;392/392 atc7e575b remains historical part045.156 namespace-level types/no violations. Registry62/delta0, lists19/91, erlang40/351, maps2/34, io1/53; readiness compares immutable part045 CI. No new MFA/whole-module promotion; approximately5% overall coarse estimate. CLR left-shift result bit index bound int.MaxValue is a local resource limit, not full allocation/reduction/fairness equivalence; no near-bound huge positive allocations ran. Next grammar/OTP callback adapters and complete source/debug/stack contracts.

## Part 047 — Verified begin and ordinary operator subset

Exact implementation head **b7b8c72fe98cebc877b2695bb6189dcd3a31c517** passes **419/419 expressions +48/48 compiled modules +17/17 diagnostics =484/484**, complete/version verified, zero failures/aborts. Pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 source build succeeded. All73 independent new expression outcomes match,12 new compiled modules confirm begin/tail calls/bit/strict boolean/precedence/scopes/catch reasons and stack structure,7 diagnostics confirm operator operand isolation/short-circuit/catch unsafe bindings and begin unbound variables. Historical346/36/10 source/expected/generated/hash contracts preserved.

Same-head Windows CI passes **614/614** and full generated/hybrid/incremental/negative/clean/local packages/consumer/CLI/readiness. [Raw proof](validation/part-047/remote-checkpoint.json), [strict provenance](validation/part-047/corpus-audit.json), [CI tests](validation/part-047/ci-tests.json). Readiness compares immutable part046 tests:62 MFAs/delta0; lists19/91, erlang40/351, maps2/34, io1/53. These are declaration ratios, not semantic completion.156 namespace types/layout unchanged. Local full pipeline remains part046 evidence, not rerun in this documentation part.

All ordinary operator spellings and begin are implemented, with selected reference evidence; [matrix](operator-support.json) remains Partially compatible because full operands/resources/annotations/reference suites are not exhaustively verified. Catch logical stack frames are not complete OTP stacks/source annotations; int.MaxValue CLR left-shift result-bit indexing is a local bound, no near-bound allocations were compared. Record/generator/maybe/try grammar and OTP callbacks/signals remain unfinished; approximately5% coarse overall estimate. Historical392/392 atc7e575b retains its scope. Next remaining grammar/Erlang callback adapters, full debugging/stacks/resources.

## Part 048 — Source-directed port policy and expression binding repair

The accepted implementation policy is now close source ports with explicit routine provenance and CLR deviations; see [OTP-PORTS](OTP-PORTS.md). First audit found sibling scope drift. Ported erl_eval expr_list/cons/ordered-dictionary merge and the erl_lint independent-expression walk skeleton for tuples/lists/static and dynamic call arguments. Added20 expression outcomes/6 compiled modules/8 diagnostics, preserving419/48/17 previous contracts. Local **648/648/full integration** passes; [proof](validation/part-048/checkpoint.json). Planned pinned corpus518 (439/54/25) and same-head CI648 await publication. Historical484/484 and CI614 remain scoped to b7b8c72.

Map binding scopes, bit evaluation callbacks, typed variable tables, generated parser/full grammar, optimized execution, source stacks/resources/scheduler/OTP remain incomplete. New Apache-2.0 adapted file retains Ericsson notices; local packages include the port register/full license.158 source types/no layout violations,62 MFAs/delta0; approximately5% overall, no whole-module promotion or public package release.

## Part 049 — Compiled binding mismatch preserved

Same-head648/full CI at9ae76d7 passes, but complete/version-verified pinned518 comparison returns517 passed/one failure:439 expressions,53/54 compiled modules,25 diagnostics. Compiled tuple conflict returns badmatch2 in OTP; shared evaluator/fixture returns badmatch1, which is correct for erl_eval. Preserve [raw evidence](validation/part-049/checkpoint.json); no518/518 claim. Next separate compiled policy with source-guided nonconstant/order/closure checks. Dated map/bit audit correction is in OTP-PORTS.md; runtime sequential evaluation must not be confused with independent static scope checks. Registry62/delta0, approximately5%; full lowering/grammar/traces/resources incomplete.

## Part 050 — Compiled binding correction

Separate ModuleDefinition binding subset policy corrects the preserved compiled badmatch2 versus interpreter badmatch1 mismatch. Independent child/function capture scopes retained; four additional compiled nonconstant/call/cons-order/function-local cases pass. The single old compiled FixtureExpected correction follows official retained part049 output and keeps source/generated hashes. Local **652/652/full integration** passes; [proof](validation/part-050/checkpoint.json). Corpus439/58/25=522 awaits new-head reference/CI after publication; do not claim517/518 failure resolved against OTP until compared. Historical484/484 remains separate.

The adapter is not full Core lowering: internal child-body constraint timing, known-variable states, IR/optimizer/source stacks/resources remain incomplete. Current native hybrid standalone lowering retains interpreter semantics.159 types/no violations; registry62/delta0, approximately5% overall. Source notices/full license/updated register remain in local packages. Next verify522 then targeted map base/static scopes and deeper Core lowering.

## Part 051 — Verified distinct compiled/interpreted binding paths

Implementation head **2bf65a001186e19555b21ca1f44985e4ab830bf3** passes **439/439 expressions +58/58 compiled modules +25/25 diagnostics =522/522**, complete/version verified against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. Same-head Windows CI passes **652/652/full integration**. The original compiled tuple conflict now matches official badmatch2 while erl_eval remains badmatch1; added nonconstant/call/cons-side-effect/function-local checks pass. [Raw proof](validation/part-051/remote-checkpoint.json), [strict provenance](validation/part-051/corpus-audit.json). Historical439 expressions/25 diagnostics and54 module sources/generated hashes remain unchanged. The sole prior FixtureExpected correction matches the retained part049 official reference outcome; its517/518 failure is preserved.

159 namespace-level types/no violations, registry62/delta0 against immutable part050 tests. erlang40/351,lists19/91,maps2/34,io1/53 are declaration presence, not semantic completion. Approximately5% coarse overall estimate. Local full pipeline stays part050 evidence; no executable change or rerun in this evidence part. Source-directed port register/notices remain separate from a claim of full compiler port.

Full Core known-variable/IR/internal child-body constraint timing/optimizer/stacks/resources/grammar/lint remain incomplete. Native hybrid standalone expressions retain the interpreter route. Next targeted map base/static scopes and deeper Core lowering; sequential map/bit runtime order must remain distinct from static isolation. No whole-module promotion/new dependency/production BEAM/public NuGet or original-code public license selection.

## Part 052 — Map scopes and indexed exact-key lookup

Local **676/676/full integration** passes; [reports](validation/part-052/checkpoint.json). Map base and fields have independent interpreter input scopes; fields remain sequential, type/key checks precede the final merge. Static base/key/value scopes are independent; compiled modules use the distinct Core subset adapter. New corpus **449 expressions/63 modules/31 diagnostics=543** awaits new-head oracle/CI. Historical522/522 remains part051 at2bf65a0. Prior439/58/25 sources/outcomes/generated hashes unchanged;62 MFAs/delta0,161 namespace types/no violations; approximately5% coarse overall estimate.

MapTerm retains its privately owned exact-key dictionary for Get/TryGet, preserving sorted read-only entries, distinct numeric/signed-zero keys and input immutability. [Release microbenchmark](validation/part-052/map-lookup-benchmark.json) compares the old C# scan with current indexed lookup on identical integer-key queries. Construction/retained memory/BEAM/end-to-end performance are outside this measurement. Full Core/lint/grammar/resources/stacks remain incomplete. Use C# optimizations that preserve observable contracts; cross-runtime superiority requires matched benchmarks. Next verify543/same-head676 CI, then deeper Core match timing and deferred binary errors.

## Part 053 — Verified map scopes and exact-key index

Implementation head **0fe8a7265f827e7c5e9e5010b762ceb2d75162e2** passes **449/449 expressions +63/63 compiled modules +31/31 compiler diagnostics =543/543** against exact source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. Same-head Windows CI passes **676/676/full integration**. [Raw provenance](validation/part-053/remote-checkpoint.json), [strict contract/hash audit](validation/part-053/corpus-audit.json). All prior 439/58/25 expression/module/diagnostic contracts and generated hashes remain unchanged; ten independent map expectations, five compiled outcomes and six rejections match. Distinct interpreted base/field conflict and compiled conflict outcomes are verified for these inputs.

161 namespace-level types/no violations,62 MFAs / delta 0 against immutable part052 tests. API declarations erlang40/351,lists19/91,maps2/34,io1/53 are presence, not semantic completion; approximately 5% coarse overall estimate. Local full pipeline and old/new C# lookup measurements remain part052 evidence; no executable change or benchmark rerun here. [Performance policy](PERFORMANCE.md) records the measured workload, retained-memory tradeoff and requirements for a BEAM comparison. No cross-runtime speed claim.

Full Core lowering/internal child-body constraints/optimizer, complete lint/grammar/stacks/resources/runtime/OTP/reference suites remain unfinished. Native hybrid standalone expressions retain interpreter semantics. Next deeper Core match timing and deferred binary error ordering, then missing grammar/Erlang OTP callback adapters. Preserve failed historical evidence; no whole-module promotion/dependency/production BEAM/public NuGet/license change.

## Part 054 — Binary evaluation phases and compiled capture isolation

Local **698/698/full integration** passes; [checkpoint](validation/part-054/checkpoint.json). New BitExpressionBindings.cs adapts eval_bits evaluation-before-materialization, sequential interpreter bindings and post-construction export. Interpreter float conversion now precedes later field validation; compiled modules retain their size-before-float subset behavior and use independent child environments to prevent sibling exports leaking into function captures. [Pinned audit](validation/part-054/reference-audit.json), [corpus](validation/part-054/corpus-audit.json). All historical 449/63/31 source/outcome/generated hash contracts retained. New corpus **461 expressions/69 modules/35 diagnostics =565** awaits new-head OTP/CI; historical543/543 remains part053 at0fe8a72.

Hybrid/PackageReference consumer exercises the corrected interpreter error order. Initial fixture build used the wrong context identifier; corrected to configured erlangProcess and original failure preserved. Source-derived Ericsson AB1999-2025 Apache-2.0 notice and updated register/full license are retained in both local archives.163 namespace types/no violations;62 MFAs/delta0, API erlang40/351,lists19/91,maps2/34,io1/53; approximately5% coarse overall estimate.

Full Core/FUVs/empty-string compiler special lowering/JIT/error_info/resources/grammar/runtime/OTP equivalence remains incomplete. Native standalone hybrid uses interpreter semantics. No benchmark or speed claim in this semantic increment. Next verify565/same-head698 CI, then explicit compiler empty-string checks and more Core match timing before missing grammar/OTP callbacks.

## Part 055 — Pinned binary scope mismatch preserved

Published cd15a42 passes same-head698/full CI but exact-version, complete comparison returns **561/565**, with four compiled capture mismatches. All461 expressions and35 diagnostics pass; compiled track65/69. [Original proof](validation/part-055/checkpoint.json) preserves raw reports/head/run/job/archive hashes. My proposed independent compiled child policy was incorrect for binary pre-expressions: v3_core expr_bin_1 concatenates Eps sequentially, unlike safe_list's sibling groups. Official compiled closures observe earlier bit-segment bindings and fail with badmatch99/4/2/99. Four newly added fixture expectations are also incorrect and must be corrected to this retained reference output; no prior63 compiled fixture changes.

The interpreter float-phase fix and compiled size-before-float probe pass. Do not claim565/565 or promote full scopes from local698 tests. Historical543/543 remains part053. Next restore sequential bit values/sizes for both modes, retain their distinct float materialization order, correct exactly the four new expectations and verify a fresh implementation head. Full Core/FUVs/empty-string special checks/JIT/error metadata/resources remain incomplete; approximately5% coarse overall estimate,62 MFAs/delta0.

## Part 056 — Sequential binary and compiled map pre-expressions

Local **702/702 tests and full integration passed**; immutable [reports](validation/part-056/tests.json), [integration](validation/part-056/integration-results.json), [pinned source audit](validation/part-056/reference-audit.json) and [corpus audit](validation/part-056/corpus-audit.json). Both binary evaluation modes now evaluate value/size pre-expressions sequentially. Compiled map base/key/value pre-expressions are sequential as v3_core expr_map/map_build_pairs_1 specify; interpreter map base/fields retain separate incoming scopes and final merge. Static erl_lint name checks remain independent. This corrects the mistaken generalization of safe_list child scopes to binaries/maps in earlier parts.

Exactly four new part054 binary fixture expectations were corrected to the official outcomes retained in part055. All69 historical compiled sources/generated hashes, the earlier63 expectations,461 expression inputs and35 diagnostic inputs remain unchanged. Four new compiled map capture cases increase the next reference plan to **461/73/35 =569**. Fresh same-head OTP/CI proof is pending; previous failed561/565 and latest fully passing543/543 are preserved. No runtime MFA added:62 total (erlang40/351,lists19/91,maps2/34,io1/53). Overall remains approximately5%, a coarse estimate. No full Core/FUVs/empty-string lowering/JIT/resource/error-metadata/grammar/runtime/OTP or BEAM speed claim. Next verify569 on the published implementation head, then audit compiler empty-string checks and Core match timing.

## Part 057 — Exact-version correction proof

Published implementation **2435ce9** now passes **569/569** complete, version-verified comparisons against source-built OTP-29.1.1: **461 expressions,73 compiled modules,35 compiler diagnostics**, zero mismatches/aborts/infrastructure errors. Same-head Windows CI passes **702/702 tests and full integration**. [Reference provenance](validation/part-057/remote-checkpoint.json), [raw comparison](validation/part-057/differential.json), [CI](validation/part-057/ci-tests.json), [contract audit](validation/part-057/corpus-audit.json). All461 prior expression outcomes, all69 compiled sources/generated hashes and all35 diagnostic contracts are retained; the earlier63 compiled expectations remain unchanged. Exactly four new part054 binary expectations are corrected to the official values preserved in failed part055, and the four new compiled map capture cases independently match. The failed561/565 checkpoint is retained, never overwritten.

This verifies the selected sequential binary/map pre-expression capture correction and distinct interpreter/compiled float phases. It does not establish full Core/FUV/lint/optimizer/JIT/resource/error_info/stack/grammar/module compatibility. Generated C# still uses the AST evaluator. No new MFA:62 (erlang40/351,lists19/91,maps2/34,io1/53), approximately5% coarse overall estimate; no BEAM performance claim. Next audited implementation: compiled empty-string size prechecks and further Core match timing, followed by remaining grammar and Erlang OTP callback adapters.

## Part 058 — Compiled empty-string segment prechecks

Local **716/716 tests and full integration pass**; [tests](validation/part-058/tests.json), [integration](validation/part-058/integration-results.json), [source](validation/part-058/reference-audit.json), [corpus](validation/part-058/corpus-audit.json). Source-directed v3_core bitstr empty integer/float string handling now checks dynamic sizes for integer/nonnegative values before later callbacks and removes valid empty segments without allocating storage. Direct literal failures retain deferred construction; interpreted erl_eval phases remain distinct. Six independent expression cases and eight compiled fixtures test failure/side-effect timing, unused float width/huge size, zero and exported bindings. Native hybrid and PackageReference consumer exercise interpreter timing.

All461 previous expression inputs,73 compiled sources/expectations/generated hashes and35 diagnostics are preserved. Next oracle plan **467/81/35 =583**; latest actual passing reference proof remains569/569 at2435ce9, part057, pending fresh head. Initial715/716 fixture syntax failure and an audit-build/clean overlap are retained. No new dependency or MFA:62 total; approximately5% overall remains a coarse estimate. Full Core/constant folding, invalid binary literal lowering, warnings/error_info/JIT/resources/grammar/runtime/OTP suites and BEAM performance superiority remain unverified. Next publish and verify583/reference plus same-head716 CI, then further Core match timing/remaining grammar and OTP adapters.

## Part 059 — Empty-string exact-version proof

Published implementation **77c4bf7** passes **583/583** complete, version-verified comparisons against source-built OTP-29.1.1: **467 expressions,81 compiled modules,35 compiler diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **716/716 tests and full integration**. [Provenance](validation/part-059/remote-checkpoint.json), [raw comparison](validation/part-059/differential.json), [CI tests](validation/part-059/ci-tests.json), [contract audit](validation/part-059/corpus-audit.json). Previous461 expression contracts,73 compiled sources/expected/actual/generated hashes and35 diagnostics are preserved; six new expression expectations and eight new compiled expectations independently match, with zero expectation corrections.

Selected empty integer/float string cases confirm dynamic size prechecks before following compiled callbacks, omission without storage for huge nonnegative sizes/unused float widths, zero size and binding export; interpreter error/effect timing stays distinct. This is not full Core/constant folding/optimizer/JIT/lint/error_info/resource/grammar/runtime/OTP equivalence.62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53; approximately5% coarse overall estimate and no BEAM performance superiority claim. Next continue audited Core match timing, remaining grammar and Erlang OTP callback adapters. Initial local fixture/audit failures remain preserved in part058.

## Part 060 — Explicit compiled match timing and failure values

Local **725/725 tests and full integration pass**; [tests](validation/part-060/tests.json), [integration](validation/part-060/integration-results.json), [source audit](validation/part-060/reference-audit.json), [corpus](validation/part-060/corpus-audit.json). CompiledBindingScope separates prior sibling match constraints from lexical child environments. Explicit structural matches check those constraints at the match point, retain the whole RHS as badmatch reason and stop subsequent effects. Scope copies preserve constraints; anonymous function captures copy lexical bindings only. Existing tuple/list/call capture contracts stay intact. Full known-variable group stacks/FUV/case-receive pattern constraints and optimizer remain unported.

Exact previous implementation51b5a4b, with only new fixtures copied in, fails six compiled regressions:719/725. All source implementation blobs match the archived commit; [old/new proof](validation/part-060/baseline-regression-proof.json). New cases cover tuple/list/call whole-value failures, block effect suppression, nested tuple constraints and map RHS failures; three interpreted controls preserve distinct outcomes. Hybrid/PackageReference consumer exercises interpreter control. Initial fixture MapTerm constructor compile error is retained and corrected. Previous467 expression inputs,81 compiled contracts/hashes and35 diagnostics are unchanged. Fresh plan **470/87/35 =592** awaits published-head OTP/725 CI; latest actual reference583/583 remains part059.62 MFAs/delta0, approximately5% coarse overall; no full language/module/performance equivalence claim. Next publish and verify592, then further Core match/grammar/OTP adapter work.

## Part 061 — Structural match exact-version proof

Published implementation **df42a94** passes **592/592** complete, version-verified comparisons against source-built OTP-29.1.1: **470 expressions,87 compiled modules,35 compiler diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **725/725 tests and full integration**. [Provenance](validation/part-061/remote-checkpoint.json), [raw comparison](validation/part-061/differential.json), [CI tests](validation/part-061/ci-tests.json), [contract audit](validation/part-061/corpus-audit.json). Previous467 expression contracts,81 compiled sources/expected/actual/generated hashes and35 diagnostics remain unchanged. Three new interpreted controls and six new compiled structural match fixtures independently match, zero expectation corrections.

Selected explicit compiled sibling matches now fail at the pattern check with the whole RHS and suppress following effects, while lexical environments/function captures remain independent. The exact old implementation still demonstrates six failures under new fixtures, retained in part060. Full Core known-group stacks/FUV/case-receive pattern constraints/optimizer/lint/JIT/resource/error_info/grammar/runtime/OTP remain incomplete; no whole-component promotion.62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53; approximately5% coarse overall estimate, no BEAM speed claim. Next substantive language/OTP work: audit and implement remaining try grammar/error paths or Erlang callback adapters, retaining compiler scope regression coverage.

## Part 062 — Source-directed try/of/catch/after

Local **794/794 tests and full integration pass**; [tests](validation/part-062/tests.json), [integration](validation/part-062/integration-results.json), [pinned source](validation/part-062/reference-audit.json), [corpus integrity](validation/part-062/corpus-audit.json). Try AST/parser/code generation and hybrid blocks now support optional of, catch class/reason/stack patterns and guards, and after. Catch protects only the body; of/handler exceptions pass outward, after always runs using original bindings and its failure supersedes prior outcomes. Body bindings reach of only; new variables remain unsafe outside. Stack variables must be fresh and are forbidden in catch guards. Protected local calls complete inside the region; full exception-aware tail-call lowering remains unported.

26 expression cases,29 compiled modules and six unsafe-variable diagnostics expand the fresh plan to **496/116/41 =653**. All470 historical expression inputs,87 compiled sources/expectations/generated hashes and35 diagnostics remain unchanged. Eight local parser/stack/hybrid tests bring69 added tests total. Stack-specific negative diagnostics are local-only, not yet a normalized reference diagnostic track. Initial full build failed because hybrid lexical depth did not recognize try; retained [failure](validation/part-062/initial-validation-failure.log), corrected and full pipeline rerun. Ericsson Apache notices/modification labels, dependency decision and OTP-PORTS register retained in both local packages. No new dependency/MFA;62 registered exports remain partial. Overall approximately5% coarse estimate; no full grammar/Core/lint/stacks/resources/runtime/OTP or performance superiority claim. Historical actual reference remains592/592 atdf42a94; next publish this implementation and verify653 plus same-head794 CI, then remaining grammar/Erlang callback adapters.

## Part 063 — Try exact-version reference proof

Published implementation **f202bca** passes **653/653** complete, version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **496 expressions,116 compiled modules,41 diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI **794/794 and full integration** passes. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38045723169), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38045713583), [immutable provenance](validation/part-063/remote-checkpoint.json), [raw outcomes](validation/part-063/differential.json), [corpus audit](validation/part-063/corpus-audit.json). All470 previous expression contracts,87 compiled sources/expected/actual/source-generated hashes and35 diagnostic contracts remain unchanged;26 new try expressions,29 modules and six unsafe-variable diagnostics independently match. No expectation correction.

Try catch protects only the body, not of/handler bodies; after always runs and may override prior outcomes. Successful body bindings reach of; incoming bindings reach handlers/after. New variables stay unsafe outside. Compiled protected local calls and hybrid/PackageReference paths are covered. Source-built proof does not establish full grammar/Core/lint/warnings/source stacks/exception-tail-call lowering/protected recursion/resources/runtime/OTP or speed superiority. Three local stack-negative diagnostics remain outside the normalized exact-reference diagnostic track. Original trycatch_SUITE/erl_eval_SUITE contracts were inspected read-only; full upstream suites were not executed. Initial hybrid depth failure stays preserved in part062.169 namespace types/no layout violations,62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Overall approximately5%, coarse without weighted denominator; whole components remain partially compatible. A post-corpus local probe found a signed catch reason followed by :Stack is misparsed as a module qualifier; retained signed-reason-probe.erl/log. Next fix that parser edge with new fixtures and fresh-head proof, then maybe/?= grammar, preserving all try/scope regressions.

## Part 064 — Signed catch patterns before stacktrace

Local **800/800 and full pipeline** passes; [tests](validation/part-064/tests.json), [integration](validation/part-064/integration-results.json), [source](validation/part-064/reference-audit.json), [corpus](validation/part-064/corpus-audit.json). Parser now propagates catch-pattern qualifier stop through unary operands: error:-1:S, error:-1.5:S and error:-(1):S parse as class/reason/stack instead of a module call. Three independent expression fixtures and three compiled modules, plus hybrid/PackageReference consumer, cover the defect. Original ERL002 source/log remains immutable in part063. No precedence/module-call/bit syntax change.

Fresh plan **499/119/41 =659** awaits published-head reference and800 CI. All496 historical expression inputs,116 module sources/expectations/generated hashes and41 diagnostics preserved.170 namespace types/no violations,62 MFAs/delta0, approximately5% coarse overall. Existing source notices/register retained in local packages, no new dependency/public NuGet/BEAM requirement. Actual historical proof653/653 remains part063/f202bca. Full pattern/grammar/lint/stacks/Core/resources/OTP remain partial, no speed claim. Next publish and verify659/same-head800, then audited maybe/?= grammar.

## Part 065 — Signed catch patterns exact-version proof

Published implementation **5cbf0e8** passes **659/659** complete, version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **499 expressions,119 compiled modules,41 diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **800/800 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38046545340), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38046537141), [immutable head/artifact provenance](validation/part-065/remote-checkpoint.json), [raw outcomes](validation/part-065/differential.json), [strict contracts](validation/part-065/corpus-audit.json). All496 previous expression contracts,116 compiled source/expected/actual/source-generated hashes and41 diagnostics remain unchanged. Three new independent signed integer/float/parenthesized catch expression cases and three modules match, zero expectation corrections.

The valid negative reason followed by :Stack now parses and executes correctly; original ERL002 probe stays immutable in part063. Same-head hybrid/PackageReference consumer also tests the fix. Original try grammar/error/scoping cases remain verified.170 namespace types/no layout violations,62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Whole components partial, overall approximately5% coarse without weighted denominator. Full grammar/patterns/typed lint/warnings/source stacks/Core/optimizer/protected recursion/resources/signals/OTP remain unfinished; stack-specific negative diagnostics are local-only, no cross-runtime speed claim. Local full pipeline remains part064 evidence; proof part changes no executable. Next extend stack-variable guard scope checks (nested guards/function shadowing), then audited maybe/?= grammar, comprehensions and Erlang callback adapters.

## Part 066 — Catch stack guard taint boundary

Local **815/815 and full integration** passes; [tests](validation/part-066/tests.json), [integration](validation/part-066/integration-results.json), [pinned sources/tests](validation/part-066/reference-audit.json), [corpus](validation/part-066/corpus-audit.json). erl_lint catch_clause taints only GuardVt; handler body uses untainted Vt2. C# now uses a temporary catch guard scope, preventing the marker from leaking into body if/case/receive guards, nested catches or captured/shadowed fun parameters. Original valid-source ERL007 is retained in [probe](validation/part-066/old-probe.erl)/[failure](validation/part-066/old-probe.log); fixed CLI accepts that same source. Freshness and direct catch guard restrictions remain.

Six independent expressions/six compiled modules and three normalized stacktrace_guard/stacktrace_bound rejection cases expand the plan to **505/125/44 =674**. DiagnosticCaseKind/independent expected code/message/reason catalog removes the harness's ERL006-only assumption without changing historical41 contracts. All499 historical expression inputs,119 module sources/expectations/generated hashes remain unchanged. Hybrid/PackageReference consumer exercises shadowed fun guard.172 namespace types/no violations,62 MFAs/delta0; compiler447 related tests. Historical actual reference659/659 belongs to part065/5cbf0e8. Fresh674 and815 CI await publication; source notices/register retained in both local archives, no dependency/public NuGet/production BEAM changes. Approximately5% coarse overall; full typed lint/warnings/spans/stack frames/Core/resources/grammar/OTP remain incomplete and no BEAM speed claim. Next publish/verify674, then audited maybe/?= grammar.

## Part 067 — Catch stack-variable scope exact-version proof

Published implementation **c2c516b** passes **674/674** complete, version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **505 expressions,125 compiled modules,44 diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **815/815 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38048118767), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38048109596), [immutable provenance](validation/part-067/remote-checkpoint.json), [raw outcomes](validation/part-067/differential.json), [strict contracts](validation/part-067/corpus-audit.json). All499 previous expression contracts,119 compiled sources/expectations/outcomes/generated hashes and41 diagnostics remain unchanged; zero expectation corrections.

Six new expressions and six modules verify stack-variable use in handler if/case/receive guards, captured and shadowed fun guards and a nested catch guard. Three normalized reference rejections now verify direct catch-guard stack access, a previously bound stack variable and reason-variable reuse as the stack variable. These selected diagnostic contracts are reference-backed; complete stack frames, typed lint state, warnings and source annotations remain unfinished. The original local ERL007 probe and its corrected CLI execution remain immutable in part066. Full same-head integration includes the native hybrid and local PackageReference consumer.

172 namespace-level types/no layout violations;62 registered MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Whole components remain partial; overall approximately5% is a coarse estimate without a weighted denominator. No full grammar/Core/optimizer/protected recursion/resources/signals/OTP suite or BEAM performance proof. No executable changes in this evidence part; actual local815 pipeline remains part066. [Read-only next-source audit](validation/part-067/next-maybe-source-audit.json) records pinned grammar/evaluator/lint/Core blobs and candidate contracts; maybe is not implemented. Next implement source-audited maybe/?= mismatch/else/scope contracts across interpreted, generated and hybrid paths, preserving674 cases.

## Part 068 — Source-directed maybe and ?= implementation

Local **892/892 tests and full pipeline** pass: [tests](validation/part-068/tests.json), [integration](validation/part-068/integration-results.json), [sources](validation/part-068/reference-audit.json), [independent corpus](validation/part-068/corpus-audit.json). Parser/AST/evaluator/generated C#/hybrid now support maybe and top-level ?= sequence items. On mismatch return the RHS without else, otherwise select ordered guarded else clauses; no match raises {else_clause,Value}. Ordinary badmatch/error/throw/exit propagate. Matching uses a private candidate scope; incoming bindings are available while body/else bindings never export. Static lint marks body-only variables unsafe in else and all new variables unsafe after the block.

Thirty new independent expressions and thirty compiled modules plus eight normalized unsafe-variable diagnostics expand the plan to **535/155/52 = 742**. Six invalid-grammar cases, one guard rejection and two hybrid boundary checks are permanent regressions. Native hybrid and local PackageReference consumer execute successful nested matches and mismatch else selection. All505 historical expression inputs,125 module sources/expectations/generated hashes and44 diagnostics retained.175 namespace types/no layout violations,62 MFAs/delta0. Actual latest reference proof remains674/674 at c2c516b, part067; fresh742/892 CI pending publication. Source notices/register and exact upstream license retained in both local packages; no new dependency or public NuGet publication.

Existing alias/record patterns, full typed lint/warnings/spans, Core/optimizer/tail-recursion lowering and stack/reduction/resource contracts remain incomplete. Overall approximately5% coarse without a weighted denominator; no whole-component or BEAM performance promotion. Next publish and verify this exact implementation head against pinned OTP, then audited comprehensions and Erlang OTP callback adapters.

## Part 069 — maybe/?= exact-version reference proof

Published implementation **2b99ef0** passes **742/742** complete, version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **535 expressions,155 compiled modules,52 diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **892/892 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38049433602), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38049411127), [immutable provenance](validation/part-069/remote-checkpoint.json), [raw outcomes](validation/part-069/differential.json), [strict contracts](validation/part-069/corpus-audit.json). All505 previous expression contracts,125 compiled sources/expectations/outcomes/generated hashes and44 diagnostics remain unchanged; zero expectation corrections.

Thirty new expression and thirty generated/reference module fixtures verify maybe/?= sequence order, first/later mismatch, returned RHS, ordered guarded else selection, else_clause failures, propagation of error/throw/exit and ordinary badmatch, incoming variable constraints, tuple/list/map/bit patterns, nested blocks, RHS bindings and side effects. Eight normalized unsafe-variable rejection contracts verify non-export of body/match/RHS/else bindings and body variables unavailable in else guards/bodies. Same-head full pipeline also verifies native hybrid and local PackageReference consumer. Part068 stores892 local tests/full pipeline, source/reuse/license/layout audits; this part changes no executable code.

175 namespace types/no layout violations;62 registered MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Compiler492 related passed tests; Hybrid19. Whole components remain partial; approximately5% overall is coarse without a weighted denominator. Existing alias/record patterns, typed lint/warnings/spans, full Core/optimizer/tail-recursion lowering, stack/reduction/resource/signal contracts, full upstream suites and remaining OTP services are unfinished. [Read-only upstream maybe_SUITE review](validation/part-069/upstream-suite-audit.json) confirms sequence/mismatch/nesting contracts and existing unsupported record/alias patterns; full suite not run. No BEAM performance claim. Next harden alias/list-prefix patterns, then source-audited comprehensions and Erlang OTP callback adapters, preserving742 reference cases.

## Part 070 — Alias and literal list-prefix pattern implementation

Local **949/949 tests and full pipeline** pass: [tests](validation/part-070/tests.json), [integration](validation/part-070/integration-results.json), [pinned source audit](validation/part-070/reference-audit.json), [corpus](validation/part-070/corpus-audit.json). AliasPattern matches both sides against the same term with transactional bindings and original key/size scope. Parser supports aliases in maybe, case, function/fun arguments and catch reasons; static aliases retain independent incoming key/size checks. Literal strings/proper integer lists before ++ normalize into existing list/tail patterns; variable/noninteger/improper prefixes are rejected. Generated C# and native hybrid/PackageReference consumer cover whole/suffix aliases and catch stack boundaries.

24 independent expression fixtures,25 compiled modules and six diagnostics expand the plan to **559/180/58 = 797**; two direct runtime tests cover whole-term identity and mismatch rollback. All535 historical expression inputs,155 module sources/expectations/generated hashes and52 diagnostic contracts retained.178 namespace types/no layout violations,62 MFAs/delta0. Initial946/949 run exposed two malformed new '=<<' sources (three failures); corrected only to '= <<' while preserving expected semantics; [failures](validation/part-070/initial-failures.json), [log](validation/part-070/initial-tests.log). Latest actual reference remains742/742 at2b99ef0, part069; fresh797/949 CI pending publication. Upstream notices/register and exact license retained in both local packages, no new dependency/public NuGet/original-code license selection.

Full record/constant-expression pattern grammar, typed lint/warnings/spans, Core alias consolidation/optimizer/tail-recursion lowering, stack/reduction/resource/signals and full OTP suites remain incomplete. Overall approximately5% coarse without a weighted denominator; no whole-component or BEAM performance promotion. Next verify this published head against pinned OTP, then source-audited comprehensions and Erlang OTP callback adapters.

## Part 071 — Alias and literal-prefix exact-version proof

Published implementation **64579d4** passes **797/797** complete, version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **559 expressions,180 compiled modules,58 diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **949/949 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38051072215), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38051025327), [immutable provenance](validation/part-071/remote-checkpoint.json), [raw outcomes](validation/part-071/differential.json), [strict corpus](validation/part-071/corpus-audit.json). All535 previous expression contracts,155 compiled sources/expectations/outcomes/generated hashes and52 diagnostics retained; zero expectation corrections.

24 independent expression cases and25 compiled modules verify alias whole/parts/reversed/nested patterns, repeated exact matches, fallback, fun shadowing/function parameters, maybe matches/else, catch reasons before stack variables, literal string/integer-list/empty/chained/unicode prefixes and incoming map keys/bit sizes. Six normalized rejections verify independent alias map-key/bit-size scopes and reject variable/noninteger/improper prefixes. Two direct runtime rollback/identity regressions and hybrid/local PackageReference integration also pass CI. Initial malformed '=<<' new sources/failures remain immutable in part070; only their source spelling was corrected before publication, not semantic expectations. Actual local949/full pipeline and source/reuse/layout/package audits remain part070. This evidence part changes no executable code.

178 namespace types/no layout violations;62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Compiler524 related tests; Hybrid19, Runtime57, Core library162. Whole components remain partial; overall approximately5% coarse without a weighted denominator. Full record/constant-expression pattern grammar, typed lint/warnings/spans, Core alias consolidation/optimizer/tail-recursion lowering, stack/reduction/resource/signals, complete OTP services and upstream suites remain unfinished; no BEAM speed claim. Next audited comprehensions and Erlang OTP callback adapters. Development-oracle cache may be evaluated separately with exact commit/config/build provenance verification; no cache change in this part.

## Part 072 — Source-directed list comprehensions

Local **1026/1026 tests and full pipeline** pass: [tests](validation/part-072/tests.json), [integration](validation/part-072/integration-results.json), [source audit](validation/part-072/reference-audit.json), [corpus](validation/part-072/corpus-audit.json). List results support multiple templates, relaxed <-/strict <:- list generators, dependent/nested generators and guard/ordinary filters. Generator source bindings are discarded; each element matches freshly against the original key/size scope; private generator variables shadow incoming bindings. Relaxed mismatch skips; strict mismatch raises badmatch; improper tails raise bad_generator after preceding effects. Guard errors/nontrue values skip; ordinary nonboolean values raise bad_filter. Existing independent template-expression scopes and immutable Cons/Pattern matching are reused. Native hybrid and external PackageReference consumer cover filtering/strict patterns/outer bindings/shadowing.

36 independent expressions and 36 compiled modules plus five normalized scope rejections expand the plan to **595/216/63 =874**. All 559 historical expression inputs,180 compiled sources/expectations/generated hashes and58 diagnostics retained. Initial1022/1022 preceded two additional operator cases; the first full attempt stopped on SDK-generated incremental timestamp during overlapping audit builds. Isolated full run1022/1026 exposed four remote-operator filter failures; guarded remote operator calls now use existing Unary/Binary rather than an unregistered MFA lookup, with expectations unchanged. Final sequential1026/full validation ran in the isolated lc-validation Git worktree. At the owner's request source license banners are removed; upstream attribution/source modification map and the existing exact packaged OTP license are retained. LICENSE.local.txt is a deliberately uncommitted local draft, no original public license selected.

184 namespace types/no layout violations;62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Whole components remain partial, approximately5% coarse overall. Latest actual exact-source evidence remains797/797 at64579d4 with949 CI, part071; fresh874 and same-head1026 CI await publication. Binary/map comprehensions/generators, zip, assignment qualifiers, records/macros/full grammar, typed lint/warnings/spans, full Core lowering/optimization, stacks/resources/signals/services/upstream suites/BEAM speed remain unfinished. Next verify the published increment, then extend comprehensions or Erlang OTP callback adapters.

## Part 073 — List comprehension exact-source proof

Published implementation **e2cee56** passes **874/874** complete/version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **595 expressions,216 compiled modules,63 normalized compiler diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **1026/1026 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38053103504), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38053093380), [immutable provenance](validation/part-073/remote-checkpoint.json), [raw outcomes](validation/part-073/differential.json), [strict corpus](validation/part-073/corpus-audit.json). All559 earlier expression source/expected/actual contracts,180 compiled sources/fixture/reference/actual/generated hashes and 58 normalized diagnostic contracts retained; zero expectation corrections.

36 independent expression cases and 36 compiled modules verify relaxed/strict generators, exact repeated patterns, filters/errors, private generator/source/template bindings, dependent/nested order, multiple templates, alias/map/bit patterns, captured closures, side effects/improper-tail timing and explicit remote operator guard filters. Five rejections verify unbound source variables, no generator/filter export, discarded source bindings and template/filter boundaries. Initial part 0721022/1026 remote-operator failures and incremental-build interruption remain immutable; implementation fixed without changing expectations. Actual isolated-worktree1026/full local pipeline and byte-identical mirror audit remain part 072. The main-repository first build hit Roslyn AnalyzerDriver OutOfMemoryException; [initial log](validation/part-073/primary-initial-memory.log) is retained. The first processor-limited repeat still had 17 Roslyn metadata OOM test failures (1009/1026); [failed test snapshot](validation/part-073/primary-initial-tests-memory.json) and [log](validation/part-073/primary-initial-tests-memory.log) retained. A managed-heap-limited attempt ended without a complete report; [interrupted log](validation/part-073/primary-interrupted-gc.log) retained and no passing result attributed to it. The successful final run executes outside the constrained sandbox using DOTNET_PROCESSOR_COUNT=2, MSBUILDDISABLENODEREUSE=1 and DOTNET_GCConserveMemory=7 only within that invocation, without disabling analyzers/tests or changing repository configuration. [Official GC configuration](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector). This part changes no executable code. The main repository also passes a fresh same-head 1026/full pipeline after mirroring: [tests](validation/part-073/primary-tests.json), [integration](validation/part-073/primary-integration-results.json), [log](validation/part-073/primary-validation.log).

Compiler 565 related tests (+41 in implementation), Differential 285 (+41), Hybrid 19, Runtime 57, Core library 162; counts overlap and are not summed as coverage. 184 namespace types/no layout violations; 62 MFAs/delta0:erlang 40/351,lists 19/91,maps 2/34,io 1/53. Whole components remain partial; overall approximately 5% coarse without a weighted denominator. Binary/map comprehensions/generators, zip/assignment qualifiers, records/macros/full grammar, typed lint/warnings/spans, complete Core lowering/optimization, stacks/resources/signals/OTP services/full upstream suites and BEAM performance remain unfinished. Next source-audited remaining generator forms or Erlang OTP callback adapters. The owner requires no C# license banners; source/modification attribution remains in the existing port register with the existing exact packaged OTP license. LICENSE.local.txt remains uncommitted/unpublished; no original-code public license selected.

## Part 074 — Source-directed binary comprehensions and generators

Local **1106/1106 tests and full pipeline** pass: [tests](validation/part-074/tests.json), [integration](validation/part-074/integration-results.json), [source audit](validation/part-074/reference-audit.json), [corpus](validation/part-074/corpus-audit.json). Binary bitstring templates support empty/unaligned chunks, nested/list/binary sources and existing filters. Relaxed <= consumes complete mismatches and ignores incomplete tails; strict <:= raises badmatch with the original remaining bitstring. Dynamic sequential sizes, signed/little-endian fields, UTF and invalid float encodings reuse the scanner shared with ordinary exact BitPattern matching. All comprehension bindings remain private. Input bytes are copied once per generator; result chunks are collected and materialized once, without a BEAM speed/resource-equivalence claim.

36 independent expressions/36 modules/four normalized scope diagnostics expand the plan to **631/252/67=950**. Historical595 expression inputs,216 module sources/expectations/generated hashes and63 diagnostics retained. Four additional local tests cover malformed/unsized/empty patterns, illegal guards, hybrid AST emission and the explicit zero-progress policy. Native hybrid/local PackageReference consumer execute unaligned output and strict decoding. Initial CS0136 build-name conflict was fixed; initial1102/1102 tests precede four boundary checks; no expectation correction.186 namespace types/no layout violations;62 MFAs/delta0. Historical reference proof remains874/874 at e2cee56 with1026 CI, part073; fresh950/same-head1106 CI await publication.

Empty generator patterns remain unsupported; zero-progress dynamic patterns raise system_limit to avoid nontermination. These are local policies, not live OTP-equivalence claims. Full typed string patterns, map/zip/assignment comprehensions/generators, records/macros/full grammar, typed lint/spans/Core/optimizer/resources/stacks/signals/OTP suites remain unfinished. Components remain partial; approximately5% coarse overall, no measured compatibility percentage. No new dependency/backend; copyright/modification attribution retained in existing OTP-PORTS.md/exact OTP-LICENSE.txt. LICENSE.local.txt remains uncommitted/unpublished/unpackaged. Next verify the published head, then source-audited map generators/comprehensions or Erlang callback adapters.

## Part 075 — Binary comprehension exact-source proof

Published implementation **6273efc** passes **950/950** complete/version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **631 expressions,252 compiled modules,67 normalized diagnostics**, zero mismatch/abort/infrastructure failure. Same-head Windows CI passes **1106/1106 and full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38056284823), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38056271327), [immutable provenance](validation/part-075/remote-checkpoint.json), [raw outcomes](validation/part-075/differential.json), [strict contracts](validation/part-075/corpus-audit.json). All595 earlier expression source/expected/actual contracts,216 module sources/expectations/generated hashes and63 diagnostic contracts remain unchanged; zero expectation corrections.

36 independent expressions/36 compiled modules verify binary templates/empty/unaligned/nested results, list/binary/mixed/dependent generators, consuming mismatch, strict remaining-tail errors, sequential/incoming sizes, signed/endian/UTF/invalid-float fields, private shadow/source/body scopes and selected filter/effect timing. Four normalized rejections verify private/unbound variables. Empty/zero-progress resource policies are local-only and excluded from oracle. Initial CS0136 build and the interrupted incremental repeat remain in part074; final sequential1106/full local pipeline passed with all gates enabled. This evidence part changes no executable code. Current readiness milestones are condensed; historical detail remains in the English journal and immutable reports.

Compiler608 related tests (+43 in implementation), Differential325 (+40), Hybrid20 (+1), Runtime57 and Core library162; overlapping counts are not summed as coverage.186 namespace types/no violations;62 MFAs/delta0:erlang40/351,lists19/91,maps2/34,io1/53. Whole components remain partial; approximately5% coarse overall without a weighted denominator. Full typed string patterns, map/zip/assignment comprehensions/generators, records/macros/full grammar, typed lint/spans/Core/optimizer/resources/stacks/signals/OTP services/upstream suites and BEAM performance remain unfinished. Next source-audited map generators/comprehensions or Erlang callback adapters. No new dependency/backend/public package release; source/modification/copyright attribution remains in the existing register/license without source banners. LICENSE.local.txt remains uncommitted/unpublished/unpackaged.

## Part 076 — Map comprehensions and key/value generators

Local **1231/1231 tests and full pipeline** pass: [tests](validation/part-076/tests.json), [integration](validation/part-076/integration-results.json), [audit](validation/part-076/corpus-audit.json). Added #{K=>V || ...}, multiple output fields, relaxed K := V <- Map and strict <:- generators across map/list/binary result forms. Last repeated exact key wins; key/value patterns match together in a fresh private environment. Invalid sources/iterators raise bad_generator; strict mismatch raises {badmatch,{Key,Value}}. Template pair binding/effect timing uses separate interpreted/compiled adapters. Generator/body/source bindings remain private. maps:iterator/1, iterator/2 named undefined/ordered/reversed and next/1 are registered as partial APIs; valid tuple/none/explicit-key/partially consumed states are supported and validated before body effects. Native hybrid and isolated PackageReference consumers exercise multiple fields and strict/reversed generators.

56 independent expression/module fixtures plus six scope rejections expand plan to **687/308/73=1068**. Historical631 expressions/252 module source/expectations/generated hashes and67 diagnostics retained, no correction. Four extra local syntax/guard/hybrid checks and three direct MFA smoke cases added. Initial CS0136 local-name conflict was fixed; initial1211 tests precede the final boundary additions and remain retained.190 namespace types/no layout violations; registry65 (+3), erlang40/351,lists19/91,maps5/34,io1/53. The API counts are presence, not full semantic completion. Fresh1068-case exact-source comparison and same-head1231/full CI await publication; historical950/950 remains part075 at6273efc.

Pinned erl_parse/erl_eval/erl_lint/v3_core/maps and erts_internal sources inspected; [reuse](dependency-decisions.md), [attribution](OTP-PORTS.md), [blobs](validation/part-076/reference-audit.json). Existing CLR terms/collections/ValueTask and transactional patterns reused; no new dependency or production BEAM. Custom comparator iterator/2, opaque nonzero BEAM HAMT path states, exact large default traversal/effect order, full Core/resources/stacks/warnings, zip/assignment forms and full upstream suites remain incomplete. OTP default map order is unspecified; explicit ordered/reversed iterators control order. No speed comparison claimed. Approximately5% coarse overall without a weighted denominator. Source banners are omitted per owner instruction; exact upstream license/register packaged, LICENSE.local.txt remains uncommitted/unpublished/unpackaged, no original public license chosen or public NuGet publication.

Next publish implementation, run exact-source1068 and same-head1231 CI, preserve proof; then comparator iterators/zip generators or Erlang callback adapters.

## Part 077 — Original OTP exposes compiled map scheduling differences

Initial implementation59768e8 passed same-head **1231/full CI** but exact-source run [38058777055](https://github.com/develmax/Erlang.Net/actions/runs/38058777055) completed **1066/1068 with two compiled-module mismatches**: [retained initial report](validation/part-077/initial-differential.json), [metadata](validation/part-077/initial-oracle-metadata.json). All687 expressions and73 diagnostics matched; compiled mc-key-value-conflict officially raises badmatch1 (our provisional expected/actual2), compiled mc-effect-order officially ends with key (our provisional value). These are observable v3_core:mc_pairs ordering rules, not an erl_eval change.

New MapComprehensionBindings adapts mc_pairs/mc_tuples/lc_tq2 safe-prefix and first fallback pre-expression scheduling: reverse eligible keys, then first noneligible value/key/reversed prefix, then remaining key/value tuples. Generator/filter-bound values disable the optimization; existing compiled constraints handle conflicts. Eight independent effect-order expressions/modules cover full prefix, first/later fallback, distinct safe values and incoming/generator/filter bindings. Exactly two provisional map module expectations now match retained original outputs: [explicit corrections](validation/part-077/official-expectation-corrections.json). Sources/generated AST hashes for all308 existing modules remain unchanged; historical631 expressions/252 modules/67 diagnostics unchanged. Added domain-owned MapIteratorLayout path/arity/offset constants with distinct meanings for equal numbers.

Corrected local **1247/1247/full pipeline** passes: [tests](validation/part-077/tests.json), [integration](validation/part-077/integration-results.json), [log](validation/part-077/validation.log), [corpus](validation/part-077/corpus-audit.json). Plan **695 expressions/316 modules/73 diagnostics=1084**;193 namespace types/no violations, registry65/delta0 against part076. Fresh exact-source/same-head1247 CI must run after publication; do not promote the two original mismatches as verified yet. Historical successful950 remains separate. Full Core canonicalization, nested filter pre-expression metadata, custom comparator/opaque HAMT iterators/resources/warnings/stacks/zip/assignment/full suites remain unfinished. No dependency/backend/license change; source attribution remains consolidated and exact notices packaged without banners, LICENSE.local.txt uncommitted/unpublished/unpackaged. Approximately5% coarse overall; no BEAM speed claim.

Next publish correction and run exact-source1084 plus same-head1247/full CI. Preserve initial failures and all prior immutable checkpoints.

## Part 078 — Map comprehension exact-source proof

Published correction **7a35cdd** passes **1084/1084** complete/version-verified comparisons against source-built OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5: **695 expressions,316 compiled modules,73 normalized diagnostics**. Same-head Windows CI passes **1247/1247/full integration**. [Reference run](https://github.com/develmax/Erlang.Net/actions/runs/38060226859), [CI run](https://github.com/develmax/Erlang.Net/actions/runs/38060215435), [raw results](validation/part-078/differential.json), [provenance](validation/part-078/remote-checkpoint.json), [strict preservation](validation/part-078/corpus-audit.json). All631 old expressions/252 module contracts/generated hashes/67 diagnostics unchanged. All308 initial map module sources/generated hashes retained. Exactly two provisional expectations were corrected in part077 to retained original outputs; no further correction. [Two resolved initial mismatches](validation/part-078/resolved-initial-mismatches.json), [original failed1066/1068](validation/part-077/initial-differential.json) remain explicit.

Verified64 map/iterator/template-order expressions/modules and six scope rejections cover multiple fields, last exact key wins, mixed/dependent generators, relaxed/strict tuple matching, private bindings, named/tuple/partial iterators, validation-before-effects and source-directed compiled safe-prefix/fallback scheduling. Original erl_eval and compiled-module order are deliberately compared separately; native hybrid/package consumer passes. All checks planned for this increment are complete; no executable change or local full pipeline rerun in this evidence part. [Local full pipeline](validation/part-077/validation.log) belongs to part077.193 namespace types/no violations;65 MFAs, maps5/34 (+3 in part076), erlang40/351,lists19/91,io1/53; current readiness evidence-part delta0. Related test counts overlap, API presence is not semantic completion; whole components remain partial, approximately5% coarse overall without a weighted denominator.

Full Core canonicalization/nested filter pre-expression metadata, custom comparison iterator/2/opaque nonzero BEAM HAMT states, exact large default traversal/effect order/resources/stacks/warnings, zip/assignment/full grammar/OTP suites and BEAM performance remain incomplete. No new dependency/backend/public package release. Consolidated copyright/modification register and exact upstream license remain without source banners; LICENSE.local.txt uncommitted/unpublished/unpackaged. Next source-audited comparator iterators/zip generators or Erlang callback adapters; preserve all evidence and independently expected fixtures.

## Part 087 — Dynamic supervisor child management (2026-10-11)

Four registered Erlang APIs implement start_child/2, terminate_child/2, restart_child/2 and delete_child/2 for ordinary one_for_one/one_for_all/rest_for_one supervisors. All management runs in the owning mailbox. Preserve inactive permanent/transient specs, remove temporary children, keep source query/restart order, preserve Extra, source-shaped start failure child records and manual restart errors; validate before duplicate lookup. Supervisor requests now use gen_server infinity calls and call error context. BCL ordered lists and existing runtime/immutable terms/ValueTask adapt pinned lib/stdlib/src/supervisor.erl handle_call/start/save/del routines; consolidated Ericsson AB 1996-2026 Apache notices retained, no banners/new package/production BEAM, license draft excluded.

26 independently expected compiled Erlang modules cover lifecycle/missing/running/duplicate states, legacy/named specs, ignore, extra, failed/retry/throw/exit/raw starts, shutdown acknowledgement, temporary/transient exits, query order/counts and dynamic group restart schedules. Prior778 expressions/436 compiled module sources/expectations/generated hashes and79 diagnostics are unchanged. Registry85 (+4), supervisor9/23 and gen_server10/41 explicit-declaration API presence; these are partial APIs, not compatibility percentages. Local validation/original-source checkpoints are recorded in parts087/088; source comparison is pending until part088 is complete. Historical1293/1293 belongs to2fd52f8/part086.

Simple_one_for_one, significant/auto_shutdown, automatic restart retry/restarting states, returned dead/nonlinked PIDs, complete intensity/shutdown/signal races, sys/upgrades/stacks/resources and full upstream/performance suites remain unfinished. Approximately5% coarse overall. Next exact-source comparison and lifecycle/retry hardening; no full-module or BEAM speed claim.

## Part 088 — Exact-source dynamic supervisor verification (2026-10-11)

Implementation **32c827a517c7e372b0181fe08dfbde978200b16f** passes **1319/1319=778 expressions+462 compiled modules+79 diagnostics** against OTP-29.1.1 built from exact SHAad05823719d77c8faee87348ea39513d4e2f99c5. [Raw proof](validation/part-088/differential.json), [provenance](validation/part-088/remote-checkpoint.json), [preservation](validation/part-088/corpus-audit.json). Same-head CI **1512/1512 and full pipeline**, test names match local part087 exactly. Original version/build/head/completeness/tracks/artifacts and independent expectations verified. All prior778/436/79 contracts/hashes unchanged;26 new dynamic child contracts match with zero expectation corrections. Initial local failures retained part087. Local full1512 execution preceded commit with the same executable sources; no repeated full pipeline in this evidence-only part.

Ordinary-supervisor start/terminate/restart/delete transitions, errors/child-record payloads, Extra/ignore, temporary/transient exits, query order/counts, names, shutdown acknowledgement and dynamic group restart order selected contracts verified. Registry85, supervisor9/23 and gen_server10/41 partial API presence;218 namespace types/no violations. Consolidated notices packaged, draft excluded; no new dependency/BEAM/banners. Whole task approximately5% coarse, full modules/upstream suites/performance unfinished.

Source inspection confirms automatic restart failures require a restarting marker and tagged retry cast that yields to the mailbox; the current automatic engine exits on these failures. Next port this retry schedule and test shutdown/control interleaving, dead/nonlinked PIDs and intensity/time boundaries. Simple_one_for_one, significant/auto_shutdown, full sys/proc_lib/aliases/options/upgrades/distribution/hibernate/stacks/resources/races remain unfinished.

## Part 089 — Automatic supervisor restart retries (2026-10-11)

Failed automatic starts now publish restarting and append a private-reference-tagged retry cast, returning to mailbox dispatch. Query/count, restart/delete errors, terminate cancellation, replacement and shutdown can run between attempts. Each attempt consumes intensity; zero/exhausted budgets shut down. Ignored starts clear restarting. Group startup aborts at the first failure, preserves earlier active/later inactive children, removes temporary peers and retries the whole group or failed suffix according to strategy. Active count checks process liveness. CLR lists/sets/snapshots/ValueTask and a monotonic whole-second inclusive window adapt pinned supervisor routines; no timer/backoff/new dependency/production BEAM.

Local **1526/1526 and full integration**, [tests](validation/part-089/tests.json), [pipeline](validation/part-089/validation.log). **14 independently expected compiled modules** added; planned1333=778 expressions/476 modules/79 diagnostics. All prior778/462/79 sources/expectations/generated hashes preserved: [audit](validation/part-089/corpus-audit.json).219 namespace types/no violations.85 registered MFAs, delta0; supervisor9/23 and gen_server10/41 partial API presence. Source/license/reuse and package notice proof retained; draft excluded. Exact-source comparison and same-head CI are pending; historical1319/1512 proof belongs to32c827a/part088.

Full modules, upstream suites and performance remain unfinished, approximately5% coarse. Clock phase/dirty optimization/full time boundaries, dead/nonlinked PIDs, shutdown/signals/sys/proc_lib/stacks/resources, simple_one_for_one and significant/auto_shutdown remain partial. Next publish this implementation and verify exact-source1333 plus same-head1526 CI, then harden lifecycle and timing boundaries.

## Parts 090–091 — Invalid retry cast source correction (2026-10-11)

Additional pinned supervisor handle_cast inspection found no fallback clause. Part089 incorrectly ignored a wrong-tag cast and expected successful recovery in one provisional fixture. Correctly tagged stale retries are ignored; invalid shapes/private tags now raise function_clause. [Inspection](validation/part-090/inspection.json). The forged-tag fixture now traps exits and monitors the selected function_clause reason, leaving source stack contents wildcarded as an explicit existing limitation. All prior778/462/79 and13 other retry fixtures are unchanged; one provisional expectation/source corrected before the first original run completed. Initial9dec6df run remains historical and cannot serve as final proof; raw results will be retained separately in part092.

Correction passes **1526/1526 and full integration**, [tests](validation/part-091/tests.json), [log](validation/part-091/validation.log). Plan1333=778/476/79,85 MFAs/delta0,219 namespace types/no violations (layout unchanged from part089). [Audit](validation/part-091/corpus-audit.json). No new dependency/BEAM/banners; consolidated notices/draft exclusion retained. Next publish corrected implementation and inspect exact-source1333/same-head1526 CI; complete module/upstream/performance and lifecycle/time/sys/simple_one_for_one/significant/stacks/resource boundaries remain partial, approximately5% coarse.

## Part 092 — Exact-source automatic supervisor retry verification (2026-10-11)

Implementation **c20e9903f367bb4c0d1c42e0bc76cb9dff4f23de** passes **1333/1333=778 expressions+476 compiled modules+79 diagnostics** against exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. [Raw proof](validation/part-092/differential.json), [provenance](validation/part-092/remote-checkpoint.json), [preservation](validation/part-092/corpus-audit.json). Same-head CI **1526/1526 and full pipeline**, test names match local part091 exactly. All prior 778/462/79 sources/expectations/generated hashes unchanged;14 independent retry modules match with one provisional cast expectation/source corrected from pinned inspection before initial original comparison completed; final independent expectations match. Local full1526 execution preceded commit with identical executable sources; this evidence-only part does not repeat it.

Selected recovery/error/throw/exit/Extra/ignore, restarting/API/query/count, cancellation/replacement/shutdown, zero/exhausted intensity, forged tags and group abort/retry transitions are verified.85 MFAs, delta0; supervisor9/23 and gen_server10/41 partial API presence,219 namespace types/no violations. Consolidated notices package-checked in part089; license draft remains excluded, no banners/new dependency/production BEAM.

Initial 9dec6df original run completed 1332/1333 with one wrong-tag mismatch and no infrastructure failure; the 13 other retry cases matched. The source-directed correction was made before that run completed. [Initial raw history](validation/part-092/initial-9dec6df/checkpoint.json) retains the failed report and same-head1526 CI separately; it is not final compatibility proof. Current local package notices match exact consolidated files and exclude the draft: [audit](validation/part-092/package-notices.json).

Approximately5% coarse overall; full modules/upstream suites/performance remain unfinished. Next harden dead/nonlinked PID and shutdown/signal races, intensity/window/clock phase boundaries, then simple_one_for_one/significant/auto_shutdown and sys/proc_lib/aliases/options/upgrades/distribution/hibernate/stacks/resources. Group/scheduler/resource/clock equivalence is not established beyond the selected fixtures.

## Part 093 — Supervisor PID ownership and monitored shutdown (2026-10-11)

Erlang child callbacks now own their links and can return an already terminated PID, matching pinned supervisor.erl. PID identity stays in child queries and running/duplicate checks; only active counts require liveness. Shutdown monitors the child before signalling, receives the matching DOWN, escalates finite timeouts to kill, then unlinks and flushes queued EXIT. Selective shutdown preserves queued management calls. C# host startup convenience retains its live-handle/autolink contract.

Local **1541/1541 and full pipeline** pass: [tests](validation/part-093/tests.json), [integration](validation/part-093/integration-results.json). [15 independently expected modules](validation/part-093/contract-matrix.json) cover static/dynamic/manual/automatic dead PID returns, linked normal completion, detached/unlinked children, survival after supervisor death, infinite/finite/brutal shutdown, shared PID EXIT flush and queued calls. [Source audit](validation/part-093/reference-audit.json), [corpus preservation](validation/part-093/corpus-audit.json). All prior778/476/79 source/expectation/generated hashes unchanged. Planned original comparison **1348=778/491/79**; pending until part094. Latest completed original proof remains1333 atc20e990/part092.

85 registered MFAs unchanged, supervisor9/23 and gen_server10/41 remain partial API presence.220 namespace types/no layout violations. Consolidated notices checked in both packages; draft excluded/no banners/new dependency. Full shutdown logging/reason classification, all signal/timing races, sys/proc_lib/significant/simple_one_for_one/upgrades/stacks/resources/upstream suites/performance unfinished; approximately5% coarse overall.

## Part 094 — Exact-source supervisor lifecycle verification (2026-10-11)

Implementation **9ef47eda2043529304b0e0af9f8ffb164f3c177f** passes **1348/1348=778 expressions+491 compiled modules+79 diagnostics** against exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. [Raw proof](validation/part-094/differential.json), [provenance](validation/part-094/remote-checkpoint.json), [preservation](validation/part-094/corpus-audit.json). Same-head CI **1541/1541 and full pipeline**, test names match local part093 exactly. All prior778/476/79 sources/expectations/generated hashes unchanged;15 independently expected lifecycle modules match with zero expectation corrections. Original build/version/completeness/tracks and workflow/job/artifact head guards verified; no mismatch, abort or infrastructure failure. This evidence-only part changes no executable code and reuses the completed local1541/full pipeline.

Selected dead PID start/return/query/count/running contracts, callback-owned links, detached/unlinked children, child survival after supervisor kill, infinite/timeout/brutal shutdown, queued EXIT flush with shared PID and selective request preservation are verified.85 MFAs/delta0, supervisor9/23 and gen_server10/41 remain partial API presence. Supervisor89 related tests (+15), gen_server32; these are overlapping contract counts, not semantic percentages.220 namespace types/no violations. Consolidated notices package-checked, draft excluded; no banners/new dependency/production BEAM.

Full shutdown logging/reason classification, signal/priority/distribution/timing races, intensity clocks/sys/proc_lib/simple_one_for_one/significant/auto_shutdown/options/aliases/upgrades/hibernate/stacks/resources/upstream suites/performance remain unfinished. Approximately5% coarse overall. Next extend supervisor strategies/flags, keeping lifecycle/timing hardening separate from full compatibility claims.

## Part 095 — Significant children and automatic shutdown (2026-10-11)

Support significant transient/temporary children, never/any_significant/all_significant and supervisor:check_childspecs/2. Standalone check_childspecs/1 uses undefined policy; startup and dynamic calls validate against their configured policy. Preserve source validation/error precedence, significant=true in failed-start child records, last remaining significant PID/restarting bookkeeping, manual termination/ignore versus unrestarted natural exits, and ordinary group restart behavior. Public positional record constructors stay unchanged via init properties. Sources: pinned supervisor.erl and selected supervisor_SUITE significant routines; reuse existing C# monitor/mailbox/immutable terms, no new dependency.

Local **1572/1572 and full pipeline**,86 MFAs (+1), supervisor10/23 and gen_server10/41 partial API presence.222 namespace types/no violations. [30 independent modules](validation/part-095/contract-matrix.json), [source/reuse audit](validation/part-095/reference-audit.json), [preservation](validation/part-095/corpus-audit.json), [tests](validation/part-095/tests.json), [integration](validation/part-095/integration-results.json). All prior778 expressions/491 modules/79 diagnostics unchanged; plan **1378=778/521/79**, new original comparison pending. Initial local21/30 probe had9 fixture-only undef failures; helper/module/predicate inputs corrected before original dispatch with unchanged expectations, logs retained. Final30/30 passes. Consolidated notices verified in both packages; license draft excluded; no banners/production BEAM.

Full simple_one_for_one/sys/upgrades/logging/clocks/races/distribution/stacks/resources/upstream suites/performance unfinished. [Early platform milestone](TEN_PERCENT_MILESTONE.md) records the requested target10%; earlier approximately5% remains a coarse estimate until broader capabilities are delivered. No percentage promotion from test counts. Publish implementation, complete exact-source/same-head CI and preserve part096 proof, then continue the target milestone.

Part096: check_childspecs/2 currently validates proper-list tail too early; original is_list accepts improper cons cells and invalid policy takes precedence. Native1377/1378 retained; correction pending097. [Checkpoint](validation/part-096/checkpoint.json).


## Part 097 — Improper childspec list validation correction (2026-10-11)

Pinned check_childspecs/2 is_list accepts cons cells with improper tails, then validates policy. C# previously required a proper list first. Correct this guard/order and preserve check_startspec/4: invalid head returns its error, valid improper prefix reaches a missing clause and raises function_clause, which must escape the public checker. [Source audit](validation/part-097/reference-audit.json), [explicit provisional source assertion correction](validation/part-097/source-correction.json). One new invalid-policy fixture assertion changes from badarg improper-list to badarg wrong, following retained original096 and source inspection; external FixtureExpected done remains unchanged. All prior778/491/79 contracts and29 other new significant sources/expectations/generated hashes unchanged. Initial native1377/1378 stays immutable096; no claim it passed.

Local **1574/1574 and full pipeline**;32 significant modules, two additional improper-head/prefix regressions. [Tests](validation/part-097/tests.json), [integration](validation/part-097/integration-results.json), [matrix](validation/part-097/contract-matrix.json), [preservation](validation/part-097/corpus-audit.json). First build temporarily denied writing an MSBuild cache; retry with build-server reuse disabled passed, first log retained. Correction probe30/30 precedes the two added regressions, both pass in the full1574 harness.86 MFAs/delta0, supervisor10/23 and gen_server10/41 partial;222 namespace types/no violations. Consolidated package notices verified, draft excluded/no banners/new dependency.

Plan **1380=778/523/79** against original/head CI; pending until098. Full startup malformed-tail stacks/init error frames, simple_one_for_one/sys/upgrades/logging/clocks/races/distribution/resources/upstream suites/performance unfinished. Requested10% milestone remains active; coarse5% is not promoted. Publish this correction, complete098 proof, then apply prepared SimpleSupervisor/public query/stop implementation as099 and continue wider platform work.

## Part 098 — Significant supervision verified against original OTP (2026-10-11)

**Status:** selected increment and reference checks complete. Implementation **4992a985f692c45315205a76ad44ef1c65e2a01f** passes **1380/1380=778 expressions+523 compiled modules+79 diagnostics** against exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. [Raw proof](validation/part-098/differential.json), [provenance](validation/part-098/remote-checkpoint.json), [preservation](validation/part-098/corpus-audit.json). Same-head **1574/1574 and full CI**, local part097 test names identical. Exact-source build/version/completeness/track counts/workflow/job/artifact/head verified; zero final mismatch, abort or infrastructure failure; one provisional source assertion corrected from retained096 and pinned source. All prior778/491/79 sources/expectations/generated hashes unchanged;32 new independent significant contracts match. Evidence-only part; no local full-pipeline repeat or executable delta.

Verified never/any_significant/all_significant, standalone undefined versus startup policy, significant transient/temporary validation/error order, failed-start records, normal/shutdown/abnormal outcomes, last significant child, inactive ignore, manual/dynamic control and group restart boundaries.86 MFAs (+1 in part095), supervisor10/23 and gen_server10/41 partial API presence; supervisor122 related tests (+33), gen_server32.222 namespace types/no violations. [Source/reuse audit](validation/part-098/reference-audit.json), [contracts](validation/part-098/contract-matrix.json). Initial local9 fixture-only undef failures retained in part095; input helpers corrected before reference dispatch, expectations unchanged. Consolidated notices package-checked; draft uncommitted/unpublished/unpackaged, no banners/new dependency/production BEAM.

Full simple_one_for_one/sys/upgrades/logging/clocks/races/distribution/stacks/resources/upstream suites/performance unfinished. [Requested early platform milestone](TEN_PERCENT_MILESTONE.md) remains in progress toward10%; the coarse5% estimate is not promoted by test/API counts. Continue simple_one_for_one and wider collections/timers/source/application capabilities. Commit proof, then continue implementation; active0014 remains bounded and previous entries unchanged.

## Part 099 — Simple supervisor strategies and public queries (2026-10-11)

Implement `simple_one_for_one`: one validated template starts no initial process; `start_child` appends arguments, PID/restarting identities retain arguments across retry, and permanent/transient/temporary policies preserve source outcomes. Dynamic simple shutdown monitors/signals all children before waiting, with one shared timeout; ordinary ordered shutdown is preserved. Add `which_child/2`, `get_childspec/2`, `stop/1,3`; temporary ordinary dynamic specs erase stored start arguments as source `save_child` does. Shared callback normalization extracted from existing ErlangSupervisor. Source/reuse/limits are recorded in [audit](validation/part-099/reference-audit.json) and [dependency decisions](dependency-decisions.md). No new dependency or production BEAM; consolidated notices packaged and draft license excluded.

Local **1614/1614 and full pipeline**, **90 MFAs (+4)**, supervisor **14/23**, gen_server **10/41**, all partial API presence. **224 namespace types/no violations**. [35 independent modules](validation/part-099/contract-matrix.json), [preservation](validation/part-099/corpus-audit.json), [tests](validation/part-099/tests.json), [integration](validation/part-099/integration-results.json). All prior **778/523/79** sources/expectations/generated hashes unchanged; next exact-source corpus **1415=778/558/79**. New original comparison and same-head CI pending. Historical1380/1574 proof belongs to4992a98/part098. Isolated draft35/35 and124/124 probes are preparation evidence. Initial full run1613/1614 failed because enum enumeration reused the three-child ordinary host test for the new single-template strategy; preserve that failure and restrict the old test matrix to its three intended strategies, adding explicit host invalid-template rejection. Final run includes that new host contract,35 modules and4 direct-MFA contracts.

Full supervisor/sys/upgrades/logging/clocks/races/distribution/stacks/resources/upstream suites/performance remain unfinished. C# host simple configuration requires an Erlang MFA template; generic CLR argument factories are outside this increment. PID-map query order is unspecified and no BEAM ordering claim is made. Target10% remains active; continue collections/timers/source/application delivery after original verification, without percentage promotion from test counts.

## Part 100 — Simple supervision verified against original OTP (2026-10-11)

**Status:** selected increment and reference checks complete. Implementation **0d6a2334c17b918a2edb7bbcc39acfb93a44a418** passes **1415/1415=778 expressions+558 compiled modules+79 diagnostics** against exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. [Raw comparison](validation/part-100/differential.json), [provenance](validation/part-100/remote-checkpoint.json), [preservation](validation/part-100/corpus-audit.json). Same-head **1614/1614 and full CI**, all local/CI names identical. Exact-source build/version/completeness/track counts/workflow/job/artifact/head verified; zero mismatch, abort, infrastructure failure or expectation correction. All prior778/523/79 source/expected/generated hashes preserved,35 independent simple modules match. Evidence-only part; no repeat local full pipeline or executable delta.

Selected ordinary/simple/significant supervision contracts now cover four strategies, appended arguments and retry state, PID/dead/unknown control distinctions, normalized child specs, public query/stop and concurrent simple shutdown versus ordinary ordered cleanup. **90 MFAs**, supervisor **14/23**, gen_server **10/41**, all partial API presence; **162/32 related tests**, **224 namespace types/no violations**. [Source/reuse audit](validation/part-100/reference-audit.json), [contracts](validation/part-100/contract-matrix.json). Initial local enum test-matrix failure remains099 history; no source fixture expectations changed. Consolidated notices verified in packages; draft license uncommitted/unpublished/unpackaged, no banners/new dependencies/production BEAM.

Full sys/proc_lib/options/upgrades/logging/distribution/stack/resource/timing/race/upstream-suite/performance contracts remain unfinished. Target10% remains pending until collections/timers/source/application packages satisfy [milestone](TEN_PERCENT_MILESTONE.md). Continue prepared101 maps/common-list functional APIs and runtime timers, then source/application state and runnable sample. Commit proof and continue implementation.

## Part 101 — Functional collections, timers, records and platform example (2026-10-11)

**Local increment complete; independent original verification pending.** Add 24 maps exports, 11 lists exports and four Erlang timer exports. Implement tuple record definitions, construction/access/update/index, wildcard and partial patterns, guard checks and record_info. The generated `platform_demo.erl` application combines supervisor, gen_server state in records, timer delivery and functional collections. Both the hybrid example and the installed local PackageReference consumer verify its `{platform_ready,100,[2,3]}` result without production BEAM.

Full local pipeline passes **1774/1774**, including **129 direct-MFA contracts (+39)**, style, incremental/clean builds, disabled-preprocessing failure, local CLI, package readiness and package consumer. **248 namespace types**, no layout violations. [Tests](validation/part-101/tests.json), [integration](validation/part-101/integration-results.json), [116 new module contracts](validation/part-101/contract-matrix.json), [source/reuse audit](validation/part-101/reference-audit.json), [preservation](validation/part-101/corpus-audit.json), [package notices](validation/part-101/package-notices.json).

All prior **778 expressions / 558 modules / 79 diagnostics** preserve sources, independent expectations and generated hashes. The next pinned corpus is **1536 = 778 expressions + 674 modules + 84 diagnostics**. New original comparison and same-head CI are pending. Historical **1415/1415 and 1614/full CI** belong to implementation0d6a233/part100. Initial isolated map registration omission and record guard `orelse` failure are retained; implementation/input setup corrected before promotion, independent expectations unchanged. All 558 prior modules also passed the isolated combined compiler/runtime probe.

Map callbacks preserve error precedence, exact keys and ordered iterator behavior; default traversal remains unspecified. Lists preserve initial versus recursive errors, left/right evaluation order and short circuit. Timers survive creator death, cancel for dead PID recipients, resolve names at delivery and do not flush delivered messages. Record update values precede base evaluation; strict record guard checks respect boolean operand boundaries. These are selected partial contracts, not full-module completion or a performance comparison. Typed/native/imported records, macros/includes, full lint/spans/stacks/resources, timer options/absolute epochs/ranges/races, sys/upgrades/distribution and full upstream suites remain unfinished.

The requested approximately 10% early platform milestone has all planned capability packages locally delivered. Keep that target pending until the new original and same-head checks are complete; do not derive the percentage from test/API counts. Continue exact-source verification and preserve part102, fixing any mismatch against pinned source without weakening independent expectations.

## Part 103 — 2026-10-11 — Correct strict record guards and isolate pinned map optimizer limitation

The complete failed original comparison from part 102 is retained unchanged. Source audit: OTP-29.1.1 erl_expand_records bool_operand/strict_record_access/conj injects strict guard checks that fail the entire alternative on a wrong record, including a left operand before orelse. Internal C# RecordTest now raises badarg on wrong tag/arity; Guard catches it and rejects that alternative. A true short-circuit still avoids unevaluated accesses. Exactly one newly introduced provisional fixture expectation is corrected to error/badmatch/no; its source is unchanged. This is a transparent expectation correction, not a zero-correction claim.

Pinned beam_call_types describes maps:map arguments as map-only although maps.erl accepts iterators. In part 102, optimized native compilation returns the first map result and drops the remaining run body for two statically non-map iterator sources. Two new fixtures explicitly include -compile(no_ssa_opt); their independent done outcomes remain unchanged. Parser accepts only that compile atom as a backend-neutral declaration; other compile options remain unsupported. Original optimized failures are preserved, not rewritten. Full optimized compiler parity is not claimed for these cases; repeat original verification must confirm the explicit directive. No maps runtime behaviour is changed to reproduce the native optimizer artifact.

Validation: 1774/1774 and full local pipeline; 129 direct MFA contracts; prior 778 expressions/558 module sources, independent expectations and generated hashes/79 diagnostics preserved; current674 modules/84 diagnostics. 249 namespace types, zero filename/multiple-type violations. Both packages contain byte-exact consolidated notices; draft license excluded. [Local report](validation/part-103/tests.json), [audit](validation/part-103/reference-audit.json), [corpus](validation/part-103/corpus-audit.json). No new dependency or production BEAM. Closed0014 and uncommitted LICENSE.local.txt untouched. Target approximately 10% remains pending until exact-source and same-head CI checkpoint104.

## Part 104 — Early functional platform milestone verified (2026-10-11)

**Selected milestone complete.** Published implementation **d713491b52da2bcdd0827f02133157730e917059** passes **1536/1536 = 778 expressions + 674 compiled modules + 84 compiler diagnostics** against exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. [Raw comparison](validation/part-104/differential.json), [provenance](validation/part-104/remote-checkpoint.json), [preservation](validation/part-104/corpus-audit.json). Same implementation head passes **1774/1774 and full CI**, including hybrid/preprocessing/incremental/clean/package consumer/local CLI/readiness. Local and CI test names are identical. Source build, version, complete/planned/executed counts, all tracks, jobs, artifacts and SHA256 provenance checked. Zero mismatch, infrastructure failure or abort. One provisional record expectation was corrected from source; the initial three-difference report is retained in part 102. Two new map iterator cases explicitly disable native SSA optimization due to the pinned compiler map-only type assumption. Prior 778/558/79 sources/expectations/generated hashes unchanged; 116 new independently expected modules and five diagnostics match.

The five planned capability packages are delivered and independently checked: ordinary/simple/significant supervision and lifecycle; functional map/list APIs; relative Erlang timers and recipient lifecycle; tuple records and selected compiler diagnostics; runnable supervised source application through generated hybrid and installed local package. Overall completion is reassessed at **approximately 10%**, a coarse engineering milestone estimate, not measured OTP semantic compatibility, API coverage or performance. The earlier approximately 5% was similarly an estimate; there is no reliable weighted whole-assignment denominator. [Milestone criteria and evidence](TEN_PERCENT_MILESTONE.md) explain the reassessment.

**129 directly tested registered MFAs**: maps 29/34, lists 31/91, erlang 44/351, supervisor 14/23, gen_server 10/41; these are partial API-presence counts, not semantic completion percentages. **249 namespace types/no violations.** [Module readiness](MODULE_READINESS.md), [source/reuse audit](validation/part-104/reference-audit.json), [new contracts](validation/part-104/contract-matrix.json). Initial draft failures remain immutable part 101 history; the complete 1533/1536 original failure report is retained in part 102. One provisional record expectation was corrected and two newly introduced map sources explicitly disable SSA optimization; earlier corpus expectations remain unchanged. Evidence-only part 104 reruns no local full pipeline and changes no executable code. Exact consolidated notices were verified in both local packages; no new dependency, production BEAM or source license banners. LICENSE.local.txt remains excluded/uncommitted/unpublished/unpackaged.

The full work.md assignment and all OTP modules remain unfinished. Next scope includes typed/native/imported records and macros/includes, full diagnostic spans/lint/warnings, timer options/absolute epochs/ranges, remaining standard library/OTP services, distribution/ETS/ports, sys/proc_lib/upgrades, optimizer/debugger/resource/signal/clock races and full upstream suites. Relative speed versus BEAM is unmeasured; no faster-than-OTP claim. Continue subsequent increments from these verified sources and preserve the independent corpus.

## Part 105 — 2026-10-11 — Complete registered maps API and iterator list conversion

**Part status:** implementation complete; independent OTP/same-head CI verification pending 106. **Objective:** implement the five remaining pinned maps exports and audit public functional contracts beyond API presence.

### Changes and decisions

- Add intersect/2, intersect_with/3, merge_with/3, groups_from_list/2,3: maps 29/34 becomes 34/34, total 129 MFAs becomes 134. Use smaller-map traversal with original left/right callback orientation, callback-arity-before-badmap validation and immutable exact-key results. Reuse dictionary builders and create/sort the final MapTerm once rather than reconstructing a map per entry; no performance superiority claim.
- Grouping validates the complete proper list before invoking callbacks, then invokes key/value callbacks right-to-left, key before value, while retaining original order within result groups. Callback throw/exit/error propagates unchanged. Existing to_list/1 now accepts iterators and none, preserves ordered/reversed/custom traversal and wraps malformed continuation errors as badmap with the original argument.
- Source audit before implementation: pinned maps.erl and maps_SUITE combiners/grouping/iterator/ordering/errors; reuse existing MapTerm, FunctionTerm, Cons, MapIteration and BCL Dictionary. No new dependency or production BEAM. Applicable consolidated Ericsson Apache notices remain exact in both packages; no source license banners; LICENSE.local.txt remains excluded/uncommitted/unpublished/unpackaged. [Source/reuse audit](validation/part-105/reference-audit.json).
- Add 85 independent compiled modules: all five API contracts, both size orientations, exact numeric/composite keys, zero calls for disjoint/empty maps, callback class/reason and side effects, proper-list validation, numeric key rank, iterator conversion/invalid continuations, 256-element iteration consistency and grouped data, 128/192-key combiners and errors of existing API. All 85 use default native optimization; the two historical no_ssa_opt sources are untouched. All prior 778/674/84 sources, expectations and generated hashes remain unchanged; no new expectation correction. [Corpus](validation/part-105/corpus-audit.json), [contracts](validation/part-105/contract-matrix.json).

### Validation

| Check | Command/report | Result |
| --- | --- | --- |
| Build/layout | dotnet build -m:1 --disable-build-servers; Erlang.Style --write and full --check | Passed;250 namespace types/no filename or multiple-type violations |
| New compiled source cases | maps105-probe; [report](validation/part-105/maps-probe.log) | 85/85 |
| Historical preservation | refactor-audit; [report](validation/part-105/corpus-audit.json) | All 778/674/84 preserved |
| Full product validation | pwsh -File tools/validate.ps1; [tests](validation/part-105/tests.json), [integration](validation/part-105/integration-results.json), [log](validation/part-105/validation.log) | 1864/1864; 134 direct-MFA contracts; hybrid, negative preprocessing/oracle, incremental/clean/package consumer/local CLI/readiness passed |
| Package notices | package-notice-audit -Part105; [report](validation/part-105/package-notices.json) | Two packages exact; draft excluded |
| Original and remote CI | Pinned comparison 1621=778 expressions/759 compiled modules/84 diagnostics | Pending new implementation head; historical 1536/1774 proof remains part104 at d713491 |

### Scope and handoff

All 34 exports are registered and directly tested; this is completed public API presence, not proof of native HAMT layout, stack/error_info/resource/reduction limits or full Common Test/performance parity. Those remain explicit runtime/compiler boundaries. Overall approximately 10% engineering estimate stays unchanged. Publish the validated implementation, compare the complete corpus and same-head 1864/full CI, then preserve independent proof in106 before declaring original validation complete. Detailed journal stays in active 0015; closed volumes and reference checkout untouched.

## Part 106 — 2026-10-11 — Original maps comparison exposes iterator batching mismatch

**Part status: completed evidence; maps semantic completion remains blocked by one mismatch.** Original OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 was built successfully and ran the complete corpus at implementation 6aa1122a38b89e4bb7696f05c61c819e2394858f: **1620/1621 passed**, no infrastructure error or abort. Same-head CI passes **1864/1864 and full integration**. All prior 778 expressions/674 compiled module sources, independent expectations/generated hashes/84 diagnostics are preserved. Of 85 new maps modules, 84 match; maps-completion-iterator-valid-first-only fails with original {error,error,{badmatch,false}}, CLR {ok,done}, provisional independent {ok,done}.

[Raw comparison](validation/part-106/differential.json), [mismatch](validation/part-106/mismatches.json), [provenance](validation/part-106/remote-checkpoint.json). Pinned maps.erl is_iterator_valid delegates to next. Inspection of erts/emulator/beam/erl_map.c:erts_internal_map_next_3 shows ordered iteration builds a tuple chain and validates keys before returning, rather than reading just the first key. The provisional scenario incorrectly required true for [[a,missing]|#{a=>1}]. Preserve this failed source and outcome; correct the source-directed contract in the next part, fix CLR iterator batching, and rerun the entire original comparison. No expectation is replaced by the implementation's observed value.

No runtime modification in this evidence part. API presence remains 34/34; verified original semantic checkpoint remains immutable part104. English journal stays bounded; closed journals/sibling checkout untouched. LICENSE.local.txt remains uncommitted/unpublished/unpackaged. No BEAM performance or complete internal/resource/error_info/stack/Common Test claim.

## Part 107 — 2026-10-11 — Port maps iterator tuple-chain validation

**Local increment complete; original verification pending.** Pinned maps.erl:next/is_iterator_valid and erts/emulator/beam/erl_map.c:erts_internal_map_next_3 resolve ordered keys into a tuple chain before returning. CLR next now validates keys/proper tails, builds that immutable chain and propagates badarg before callbacks. Existing exact-key lookup, Cons and tuple terms are reused; no external dependency. Native reduction-dependent batch boundaries and HAMT integer paths remain internal/resource limitations.

Part106 permanently retains the original 1620/1621 failure and its provisional source. Correct one new source contract: rename iterator-valid-first-only to iterator-valid-missing-later-key, change the true assertion to false based on original source/native {badmatch,false}; independent final {ok,done} remains unchanged. Add five independent cases: ordered/reversed tuple chains, missing later key, improper later tail, and foreach rejecting the malformed batch before invoking a callback. Preserve all 84 other new maps fixtures and all historical 778 expressions/674 module sources/independent expectations/generated hashes/84 diagnostics.

Full local pipeline passes **1869/1869**, **134 direct MFAs**, hybrid/negative preprocessing/negative oracle/incremental/clean builds/local PackageReference consumer/CLI/readiness. **250 namespace types**, no filename/multiple-type violations. Consolidated notices exactly match both packages; LICENSE.local.txt excluded. [Tests](validation/part-107/tests.json), [integration](validation/part-107/integration-results.json), [90 maps cases](validation/part-107/contract-matrix.json), [source/correction audit](validation/part-107/reference-audit.json), [preservation](validation/part-107/corpus-audit.json), [package notices](validation/part-107/package-notices.json).

The next original corpus is **1626 = 778 expressions + 764 compiled modules + 84 diagnostics**. Original part108 and same-head CI are pending; no semantic promotion from local tests. All 90 new maps modules use default native optimizations; two historical explicit no_ssa_opt fixtures remain unchanged. API presence stays 34/34; full maps internal/resource/stack/error_info/Common Test/performance parity remains unclaimed. Overall approximately 10% estimate unchanged. Publish the correction and then verify the entire original corpus; closed journals/sibling checkout and uncommitted license draft preserved.

## Part 108 — 2026-10-11 — Complete maps API verified against original OTP

**Part status: completed.** Implementation **6363039e77a5eb1a15c2ea06b30f77e2fb267023** delivers all **34/34 pinned maps exports**, including the five missing exports and iterator-aware to_list. Exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 comparison passes **1626/1626 = 778 expressions + 764 independently compiled modules + 84 diagnostics**; **90 new maps modules** match independent expectations. The same implementation head passes **1869/1869 and full CI**, with identical local/CI test names and **134 directly tested MFAs**. Source build, version, completeness/counts/tracks, jobs/artifacts/heads and archive SHA256 are checked. Zero mismatch, infrastructure failure or abort. Part106 retains the initial 1620/1621 mismatch; part107 corrected one provisional source assertion (true to false) from pinned map_next batching, leaving its final independent {ok,done} result unchanged. All prior 778/674/84 sources, expectations and generated hashes are preserved. All 90 new cases use default original optimization; the two historical explicit no_ssa_opt fixtures remain unchanged.

[Raw comparison](validation/part-108/differential.json), [strict provenance](validation/part-108/remote-checkpoint.json), [preservation](validation/part-108/corpus-audit.json), [maps contracts](validation/part-108/contract-matrix.json), [module scope](MAPS_COMPATIBILITY.md). Local product validation belongs to immutable part 107, the same executable sources; this evidence-only part changes no executable code and does not repeat the full local pipeline. Hybrid, negative preprocessing/oracle checks, incremental/clean builds, local package consumer/CLI/readiness are confirmed by same-head CI. 250 namespace types/no violations; consolidated package notices exact and draft license excluded. No new dependency, production BEAM, source banners or public NuGet publication. During the wait, local main/origin-main ref files were found to contain 41 zero bytes. Remote ls-remote, retained reflog and the commit object independently confirmed 6363039e77a5eb1a15c2ea06b30f77e2fb267023; the two ref files alone were restored to that SHA, corrupted bytes retained under ignored artifacts, working tree/index unchanged. Cause is unconfirmed.

Completed functional API contracts include smaller-map traversal with original callback argument orientation; exact keys and input immutability; callback arity/error precedence, propagation and no calls for absent common keys; complete-list validation before grouping, right-to-left key/value callbacks and stable group order; map/iterator/none list conversion, malformed continuation wrapping, numeric key ordering and traversal consistency. This is **complete exported API presence and verified functional scope**, not a claim that all native HAMT/opaque iterator layout/stack/error_info/resource/reduction/internal Common Test/performance contracts are reproduced. Those boundaries stay explicit and module status remains Partially compatible. Overall approximately 10% engineering estimate is unchanged; no BEAM speed claim.

### Validation and handoff

- Commands: reference-checkpoint-108 -Mode Download; preserve108 strict source/independent-outcome/hash/head/CI guard; readiness CLI with immutable part 107 tests; Git diff/closed-volume/reference guards.
- Historical 1536/1774 proof at d713491 remains immutable part104. One provisional iterator source assertion correction retained in part106/107; no new optimization workaround; prior map compiler caveat retained in part102/103/104.
- Publish verified maps proof, bounded English journal and refreshed readiness. Next work: remaining lists/OTP/source features; map internal resources/error_info/stacks require runtime/compiler support. Closed journals and sibling checkout remain untouched; LICENSE.local.txt stays uncommitted/unpublished/unpackaged.

## Part 109 — 2026-10-11 — Complete lists exported API and source-directed contracts

Implement all **91/91 lists exports**, adding **60 registered MFAs** (194 total) and **252 independent compiled-module contracts**. Before implementation, audit pinned OTP-29.1.1 lists.erl and lists_SUITE.erl, existing terms/comparison/callback infrastructure and BCL reuse; record source/reuse choices in OTP-PORTS and dependency-decisions. No new dependency or source license banners.

Port basic/key operations, concat legacy float formatting, zip/zip3/zipwith/zipwith3 fail/trim/pad modes, unzip, filter/filtermap alias, search/splitwith/flatmap/uniq, stable sort/keysort and unique/reverse/key/callback merges. Preserve exact versus numeric equality, first representatives, unchanged tails, callback directions/order, malformed arguments and fault precedence. Callback unique sorting and merging follow original state transitions; pure sort uses cached stable BCL projection. Fix existing map/sum tail and callback contracts. Separate semantic constants/types and apply repository layout/style rules.

Add direct exported-function contracts, literal callback traces, badfun/badarity/throw/exit, improper tails, numeric/composite keys, padding modes and 64 deterministic seeded sort/merge vectors. Expected values are independent literal/frequency contracts, never copied from execution. Preserve all historical 778 expressions, 764 module sources/expectations/generated hashes and 84 diagnostics. New modules use default native optimization; two historical explicit no_ssa_opt map fixtures stay unchanged.

Retain initial failures: first isolated172 probe passed169; correct two provisional source contracts (prefix remainder guard and zip3 fixed padding), plus one invalid map-pattern fixture syntax; final independent {ok,done} remains unchanged. Source audit then finds keysort first-key versus tail priority and lazy mergel/umergel nested versus outer-tail priority; retain two failing regression pairs and fix implementation. Also retain intermediate tuple projection build failure. Filtered helper Total labels count corpus size, not executed subsets: keysort/mergel probes each execute two cases. Earlier full passes2177 and2179 precede final corrections; final evidence supersedes them without erasing logs.

Final local pipeline **2181/2181**, all252 new modules and194 direct MFAs; hybrid, negative preprocessing/oracle, incremental/clean builds, package consumer, CLI and readiness pass. **263 namespace types**, no file/type violations; exact consolidated notices in both packages and uncommitted license draft excluded. [Tests](validation/part-109/tests.json), [integration](validation/part-109/integration-results.json), [contracts](validation/part-109/contract-matrix.json), [source/failure audit](validation/part-109/reference-audit.json), [corpus preservation](validation/part-109/corpus-audit.json), [notices](validation/part-109/package-notices.json).

Next pinned original corpus **1878 = 778 expressions + 1016 modules + 84 diagnostics**, with same-head full CI, pending part110. API presence is complete; functional promotion waits for original proof. Native allocation/reductions/stack/error_info, exhaustive Common Test and performance parity remain unclaimed. Latest complete original remains part108 (1626/1626); other modules remain partial and overall approximate10% engineering estimate is unchanged. Publish this increment and continue through original verification.

## Part 110 — 2026-10-11 — Complete lists API verified against original OTP

**Part status: completed.** Implementation **9aeb8f1c6943dad8bbba22689e3de95e48a6d338** delivers **91/91 pinned lists exports**, including 60 newly registered MFAs and 252 independently expected compiled-module contracts. Exact-source OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 comparison passes **1878/1878 = 778 expressions + 1016 compiled modules + 84 diagnostics**. Same-head CI passes **2181/2181 and full integration**, with identical local/CI test names and 194 direct MFAs. Source build, version/completeness/counts/tracks, all independent expected outcomes, historical hashes, workflow/job/artifact/head and archive SHA256 are checked. Zero mismatch/infrastructure failure/abort.

All prior 778 expressions/764 module sources, expected outcomes and generated hashes/84 diagnostics remain unchanged. All 252 new modules use default native optimization; two historical explicit no_ssa_opt maps cases stay unchanged. Part109 preserves initial169/172 provisional failures, two source-contract corrections plus one fixture syntax correction made before original verification, and failing keysort/mergel regression pairs before source-directed implementation fixes. Independent final {ok,done} expectations remain unchanged; no expected values are copied from native results.

[Raw original](validation/part-110/differential.json), [strict provenance](validation/part-110/remote-checkpoint.json), [preservation](validation/part-110/corpus-audit.json), [252 contracts](validation/part-110/contract-matrix.json), [source/failure audit](validation/part-110/reference-audit.json), [lists scope](LISTS_COMPATIBILITY.md). Local full validation is immutable part 109 with the same executable sources. Hybrid/negative preprocessing/negative unavailable-oracle/incremental/clean builds/package consumer/local CLI/readiness pass same-head CI. 263 namespace types/no violations; consolidated package notices match exactly and LICENSE.local.txt remains uncommitted/unpublished/unpackaged. No new dependency, production BEAM, source banners or public NuGet publication.

Verified functional scope includes exact versus numeric equality; stable first representatives and numeric/composite keys; empty/short/improper lists; unchanged early tails; fail/trim/pad zip modes; callback order/directions and error/throw/exit propagation; legacy float concat; deterministic sorting/merge vectors and nested fault precedence. All exported API presence and this functional scope are complete. Native allocations/reductions/resource ceilings, full stack/error_info, exhaustive upstream Common Test and performance parity remain separate runtime/compiler work; module status stays Partially compatible. Other modules remain partial and approximately 10% overall engineering estimate is unchanged. This evidence-only increment changes no executable sources and needs no duplicate full local run.

Commands: reference-checkpoint-110 -Mode Download; preserve110 strict original/source/hash/head/CI guard; readiness CLI with immutable part 109 tests; Git diff, closed-volume and sibling guards. Local product pipeline was pwsh -File tools/validate.ps1 in part 109; evidence-only part 110 does not rerun it.

Publish original proof, bounded English journal and 91-function report. Preserve closed journals, sibling checkout and draft license. Continue broader OTP work separately; no measured BEAM speed claim.

## Part 111 — 2026-10-11 — Erlang basic BIF and registered operator implementation

**Local increment complete; whole erlang module remains unfinished.** Pinned union has351 explicit exports/BIF declarations; register61 missing MFAs, moving erlang44 to105/351 and total194 to255. Target every remaining export with actual runtime support and independent original contracts; do not count generic badarg/undef stubs. Source/reuse plan is recorded before implementation in OTP-PORTS and dependency-decisions. Audit erlang.erl, bif.tab, erl_bif_guard.c, erl_bif_op.c, bif.c, erl_arith.c and tuple arity definitions in erl_term.h.

Expose29 operator MFAs through shared runtime/compiler value semantics, preserving compiler exception stack wrappers. Add explicit numeric rounding/conversion, min/max first ties, function/boolean/reference/port/ranged-integer predicates, size floor-byte behavior, immutable tuple construction/update/insert/delete/conversions, append/subtract, send, apply/2-/3 and dictionary enumeration/erase. Add guard admission consistently. Native positive bignum arity gives false, invalid arity gives badarg; float overflow is badarg rather than arithmetic error; round uses AwayFromZero, including negative ties. make_tuple initialization validates proper lists and indexes, with later duplicate index winning. Exact dictionary values distinguish integer/float keys. Reuse existing terms/order/list helpers/callbacks/dispatch plus SDK BigInteger/Math/temporary arrays; no package dependency, source banners or production BEAM.

Add115 independently expected compiled modules, including61 direct exports, dynamic apply operator dispatch, numeric/composite ties, signed zero/large rounding/overflow, tuple input immutability/empty/index errors, guard execution, callback throw/badfun/badarity and list-validation precedence, dictionary exactness and named/self sending. All new native cases use default optimization. Initial isolated probe114/115: one fixture used reserved bsr/bsl atoms unquoted; retain failed log and correct source syntax. Separately correct one provisional ordered assertion before original: get_keys traversal is unspecified, so test exact membership/count instead of sorting equal integer/float keys and assuming initial order. Independent final {ok,done} is unchanged; historical fixtures are untouched.

Standalone and full local pipeline **2357/2357**,255 direct MFAs, hybrid/negative preprocessing/negative missing-oracle/incremental/clean builds/package consumer/CLI/readiness pass. **270 namespace types**, zero filename or multiple-type violations; exact consolidated notices in both packages, LICENSE.local.txt excluded. Source/expected/generated-hash audit preserves all778 expressions/1016 compiled modules/84 diagnostics. [Tests](validation/part-111/tests.json), [integration](validation/part-111/integration-results.json), [115 contracts](validation/part-111/contract-matrix.json), [source/correction audit](validation/part-111/reference-audit.json), [preservation](validation/part-111/corpus-audit.json), [notices](validation/part-111/package-notices.json).

Commands: dotnet build -m:1 --disable-build-servers; isolated development probe; SDK style --write; standalone harness; pwsh -File tools/validate.ps1; development corpus/layout/package-notice audits; readiness CLI. Original **1993 = 778 expressions + 1131 modules + 84 diagnostics** and same-head2357/full CI pending part112. Latest original remains1878/1878 at9aeb8f1 in immutable110; no promotion from local success. erlang remains105/351 API presence and Partially compatible; ports/distribution/native records/code/trace/host support and many ordinary BIFs still require implementation. Overall coarse10% estimate unchanged; no native performance claim.

Close0015 after110 and begin0016 to preserve32KiB/400line journal bounds. Publish this increment, finish original proof and continue erlang conversion/serialization/clock/process/runtime increments without stopping at this partial checkpoint. Closed journals and sibling checkout remain untouched; draft license uncommitted/unpublished/unpackaged.

## Part 112 — 2026-10-11 — Preserve failed/incomplete original Erlang basic comparison

**Checkpoint published; original verification unfinished and whole erlang goal remains active.** Implementation **5f0c5597d2477bde19c0bcb77af8040d337be625** passes same-head **2357/2357/full CI**, 255 direct MFAs, erlang105/351. Exact-source OTP build/version succeed, but comparison plans1993 and executes **1863:1862 pass,1 semantic mismatch**, then aborts on a native compile failure. Expressions **778/778**, compiled modules **1084/1085** of1131 planned, diagnostics **0/84 executed**. No complete-original claim; latest successful1878/1878 remains immutable110. Workflow/job/head/artifact SHA256 and full CI names are checked. All actual prior778 expressions/1016 completed module contracts and their source/generated hashes match110; diagnostic source preservation is only the local111 audit, not native execution in112.

Native apply/2 rejects the legacy {lists,reverse} callable with {badfun,{lists,reverse}}, while C# accepts it. Audit beam_common.c apply_fun/call_fun: argument-list validation happens first and any non-fun is EXC_BADFUN. The erlang.erl deprecated documentation still describes the historical tuple syntax; actual pinned runtime is authoritative. Fix the implementation to reject tuple callables, replace the invalid provisional success assertion with a source-derived rejection contract, and retain this raw mismatch. Keep apply/3 valid MFA dispatch. No silent adoption of results.

Native compilation then aborts because insert_element/3,delete_element/2,make_tuple/3 are called unqualified in the tuple-immutable fixture; erl_internal.erl excludes them from auto-import. Qualify all such tuple helper calls (including append_element and make_tuple/2 in subsequent cases) with erlang: after checking the full auto-import table. This is fixture-source repair, not relaxed compiler flags. All changes to111 fixture sources will be explicitly audited; historical110 fixtures remain unchanged. The independent final {ok,done} stays the same for the corrected full scenario, with rejection verified explicitly.

[Failed original](validation/part-112/differential.json), [provenance and diagnosis](validation/part-112/remote-checkpoint.json), [same-head CI](validation/part-112/ci-tests.json), [full integration](validation/part-112/ci-integration-results.json), [original source/correction audit](validation/part-112/reference-audit.json). Preserve111 initial source failures and immutable reports. Clarification:111 IntentionalCorrection prose carried a stale historical-module number; actual HistoricalCompiledModules1016 and audited rows are correct and unchanged. No new executable changes in112; no repeated full local run.270 namespace types, exact notices in two packages, draft excluded, no new dependency/banners/production BEAM/public NuGet.

Next113: fix apply semantics and tuple fixture qualifications; integrate the already ignored integer/binary/iolist/float-parser/checksum drafts and real parser string-versus-operator token-kind fix, with permanent independent cases and consolidated zlib notices before validation. Initial draft data probe121/126 had four real parser failures plus unsupported local fun reference; explicit fun wrapper fixes the latter. Expanded200/204 retains real string +/- failures, and token-boundary probes add broader regressions. Publish validated113 and repeat exact-source original plus same-head CI114. Whole module remains105/351 with246 exports and underlying conversion/time/process/native-record/code/ports/distribution/tracing/host work unfinished; native resource/stack/error_info/exhaustive CT/performance boundaries remain explicit. Coarse overall10% unchanged. User requested no stopping until erlang complete; active goal persists.

Commands: reference-checkpoint-112 Download; strict failed-report/earlier-corpus/same-head CI guard; pinned beam_common.c and erl_internal.erl source audit; readiness CLI with111 local test snapshot. Publish this evidence checkpoint and continue implementation immediately. Closed journals/sibling checkout/draft license unchanged;0016 active.

## Part 113 — 2026-10-11 — Erlang data BIFs and original-driven apply/parser/identity fixes

**Part status: locally complete; original verification pending114 and whole erlang goal active.** Add28 actual MFAs, moving erlang105 to **133/351**, registry255 to **283**. Reuse/source plan is recorded before production implementation. Port integer/list/binary conversions, binary/list/bitstring slicing, iodata flatten/size/iovec, strict float parsing, CRC-32/Adler-32 seeded/combine functions and MD5. Admit binary_part/2,3 in guards. Each export has a permanent direct contract; no generic error stubs.

Runtime files: ErlangDataBifNames/DataLimits/DataRegistrations, ErlangIntegerText/IoData/FloatText, ErlangChecksumNames/Parameters/Checksums. SDK BigInteger decimal output and12-digit balanced parse groups avoid per-digit growing bignum operations; all bases2–36 use uppercase output and accept signed mixed-case input. Iterative stack traversal handles nested iodata and binary improper tails, with bounded integer-byte batches rather than one object per byte. Distinguish plain binary from partial bits: binary_part requires alignment, split_binary preserves a partial-bit suffix, bitstring_to_list returns final bits as a list element; binary_to_list/3 indexes1..N inclusively. Iovec coalesces small segments and reuses large immutable binaries with source512-byte threshold; exact native storage-offset partitions are not claimed. Float parser requires decimal digits around dot/comma, optional exponent/sign, rejects overflow, preserves signed zero/underflow and native NUL termination after byte validation. Checksums consume segments, use uint32 seed/length bounds, zero-length Adler combine first input and CRC combine XOR semantics; SDK IncrementalHash owns MD5 state. No package or production BEAM dependency, no measured speed claim.

Fix native112 apply/2 mismatch: validate proper args before callable type and reject any non-fun with {badfun,Value}, including legacy {Module,Function}; apply/3 remains MFA dispatch. Audit beam_common.c apply_fun/call_fun rather than stale deprecation prose in erlang.erl. Correct the one provisional legacy-success assertion to explicit rejection, keeping final independent {ok,done}; add malformed tuple/list precedence regression. Repair9 other111 fixture sources with explicit erlang qualifications for non-auto-import tuple APIs per erl_internal.erl. [Exact before/after10-source correction ledger](validation/part-113/fixture-corrections.json) preserves original expectations/names and failed112 raw evidence. All110 historical fixtures stay untouched.

New string '+'/'-' conversion tests exposed real parser defects. Syntax matching, prefix/infix precedence and bit unary checks now require Keyword/Symbol tokens; literal strings and quoted atoms stay data, with explicit atom consumption for no_ssa_opt compile option preserving the two historical map fixtures. Add31 operator/keyword/delimiter string scenarios. Initial draft121/126 included four token defects and unsupported local fun reference; explicit predicate fun wrapper fixes that test scaffolding (function-reference language support remains future work). Expanded200/204 and token213/235 failures are retained. The unchanged5000-depth iolist scenario then crashed both isolated and initial full harness before iodata traversal: binding merges recursively compared the very same immutable object. Port native utils.c eq/erts_cmp_compound is_same shortcut as ReferenceEquals after current rank/type validation. Keep5000 depth and add20000-level direct term identity test; distinct-object ordering/equality paths remain unchanged, and arbitrary nonidentical deep recursion is still explicit.

**Validation:355/355 isolated corrected scenarios;2626/2626 full local tests and full integration.** Add240 independent compiled modules:239 data cases plus one extra tuple-callable rejection; total1371. Planned original **2233 = 778 expressions +1371 modules +84 diagnostics** uses default native optimization for new cases. Preserve historical778/1016/84 source/expected/generated hashes. **280 namespace types**, zero matching-file/multiple-type violations; exact updated notices in both packages. Source-guided checksum adaptations are explicitly altered C# implementations; full bundled zlib1.3.2 Gailly/Adler notice and per-source Mark Adler credits are consolidated in OTP-LICENSE/OTP-PORTS. No source banners; LICENSE.local.txt uncommitted/unpublished/unpackaged; no public NuGet publication.

[Full tests](validation/part-113/tests.json), [integration](validation/part-113/integration-results.json), [240 new contracts](validation/part-113/contract-matrix.json), [source/reuse/failure audit](validation/part-113/reference-audit.json), [preservation](validation/part-113/corpus-audit.json), [package notices](validation/part-113/package-notices.json), [deep crash excerpt](validation/part-113/deep-stack-failure.txt), [initial harness stdout](validation/part-113/initial-tests-stdout.log). Commands: explicit builds -m:1 --disable-build-servers; isolated draft/final probes; SDK style --write; pwsh -File tools/validate.ps1; corpus/layout/notice audits; readiness CLI. Initial full harness produced no final JSON due stack overflow; final full pipeline is the2626 proof. No duplicate final full run after success.

Publish113, dispatch exact-source original2233 and same-head2626/full CI114; keep executable sources frozen for proof and retain any mismatch before repair. Latest complete original remains1878/1878 at9aeb8f1 in110;112 is failed/incomplete and never promoted. **218 erlang exports still need real implementations/runtime support**: atom/existing table and float formatting, ETF/native identities/original hash, clocks/options, processes/aliases/spawn/inspection, native records/code lifecycle, ports/distribution/tracing/host state. Full error_info/stacks/resources/exhaustive CT/performance parity, compiler auto-import validation and complete language remain separate boundaries; no whole-module completion claim or weighted progress inference. Overall coarse10% unchanged; active user goal persists until erlang complete.0016 journal remains bounded; closed0015/sibling checkout/draft unchanged.

Part114: erlang133/351,218 missing; exact-source original2233/2233=778/1371/84 and same-head2626/full CI at2832c78. [Immutable proof](validation/part-114/remote-checkpoint.json). Failed112 and ten explicitly audited113 source corrections retained. No whole-module completion/performance claim; active erlang goal continues with atom/float output and remaining real runtime families.

Part115: atom/existing-name and float-output increment adds13 MFAs/175 independent modules;erlang146/351,205 missing,total296,local2816/full. [Local evidence](validation/part-115/tests.json), [source boundaries](validation/part-115/reference-audit.json). Original2408/same-head2816 CI116 pending; latest complete original114 remains2233/2233 at2832c78. Active goal continues through all remaining real runtime families.

Part116: exact-source original2408/2408=778/1546/84 and same-head2816/full CI at44ca437 verify atom/float output increment. [Proof](validation/part-116/remote-checkpoint.json). All earlier114 inputs/outcomes/generated hashes preserved;175 new modules match. erlang146/351,205 missing,total296;whole goal continues with clocks/calendar/timer options and real remaining runtime families.

Part120 establishes bounded original2657/2657 and same-head3105/full CI for119 at4aa285d. Native64 MD5 opaque ABI/forged-length safety,automatic physical-source frames/error_info/native VM population/distribution/incarnations,exact reductions/resources/races/upstream suites/performance remain explicit boundaries;181/351 presence is not whole-module completion. [Provenance](validation/part-120/remote-checkpoint.json).

Part121 adds7 external-function/query/error2/3/nif MFAs with real external MFA equality/order/hash,current-registry late binding and actual argument/error_info logical stack metadata. Local3207/full;original122 pending. function_exported reflects actual CLR availability; is_builtin is factual native classification,not stub registration. Full preloaded/load/unload populations,local code/env/init/hash/fun_info/ETF,source physical locations/host stacks/resources/upstream suites/performance remain unfinished. [Source boundaries](validation/part-121/reference-audit.json).

Part122 verifies121 against original2751/2751 and3207/full same-head CI at069b560. Actual registry/native classification,local code/env/init metadata/fun_info/ETF/hashing and full physical source/host stacks/resources/upstream/performance boundaries remain explicit;188/351 API presence is not whole-module completion. Ignored lexical-capture32/32 and existing1889/1889 draft checks are local only and unregistered. [Provenance](validation/part-122/remote-checkpoint.json).

Part123 local-function metadata: source-created closures have real immutable code descriptors and only lexical free captures; local exact/numeric equality, environment term order and hashes now use code/environment rather than a creation counter. Four functional fun introspection/text MFAs are implemented. CLR canonical module MD5, AST indexes/names and free-variable traversal are implementation-specific metadata; no BEAM binary hash/index/env-layout/SSA-optimization or local ETF interoperability claim. Descriptor-less host callbacks remain callable but introspection cannot invent their source metadata. Code unloading/purging remains unfinished.

fun_info(local,pid) now returns the invoking managed VM's real initialization process, registered init, which installs core modules, handles native-shaped get_status and serializes atomic host configuration. Failed registration rolls back; queued shutdown work cancels; initialization death ends other managed processes. First user PID remains1. Full OTP init boot/kernel protocols/arguments/exit statuses/background populations/process inspection remain unfinished. New57 independent compiled contracts await original verification; local queue/immutability/cross-runtime proofs do not imply native resource or scheduler parity.

Part124: complete original at704485b executes2808 with **2805 passed/3 mismatches**,same-head3270/full CI;all122778/1889/84 unchanged. [Preserved failures](validation/part-124/mismatches.json). fun_to_list returns UTF8 bytes,not Unicode codepoints;native -eval init phase starting differs from completed managed bootstrap. Registry342,erlang192/351,159 missing;current function increment not fully native-verified. Latest successful original1222751/2751. Publish failure evidence,correct new-only fixtures/real UTF8 output,repeat whole original and continue erlang goal.

Part125: UTF8 byte-list conversion repaired from preserved124 failures;two Unicode expectations and actual init-phase observation corrected explicitly;one local Unicode regression. **3271/full local**,plan2809=778/1947/84;1943 previous modules unchanged and all122 preserved. [Ledger](validation/part-125/correction-ledger.json). Registry342,erlang192/351,159 missing;whole goal active. Publish/freeze/verify original and same-head CI126 before promoting proof;ETF/runtime work follows.

Part126: native**2724/2724 executed pass**,all57 prior function contracts now match,but**complete=false**:new non-Latin1 module compilation abort prevents1 new module/84 diagnostics. Same-head**3271/full CI**. [Preserved abort](validation/part-126/remote-checkpoint.json). Registry342,erlang192/351,159 missing. Publish failure;correct new-only module name to Latin1,add independent compiler rejection127,repeat whole oracle128;latest complete success1222751/2751.

Part127: source-directed module-name Latin1/visible/control admission;new-only local UTF8 fixture repaired from126 abort;four positive names/nine independent diagnostics. **3284/full local**,plan2822=778/1951/93. [Ledger](validation/part-127/correction-ledger.json).1946 prior modules/84 diagnostics unchanged;registry342,erlang192/351,159 missing. Publish/freeze/full original and same-head CI128;whole goal active. Compiler annotations/aggregation/attribute syntax and ETF/runtime scope remain unfinished.

Part128: **complete original2822/2822=778/1951/93 and3284/full same-head CI** at7b5029c. [Provenance](validation/part-128/remote-checkpoint.json).All122 preserved;58 function/four valid-name/nine diagnostic contracts match;124/126 failures immutable. Registry342,erlang192/351,159 missing;whole goal active. Publish proof and continue real ETF/hash/function/reference/iovec/runtime prerequisites;physical code/init/annotations/resources boundaries remain explicit.

## Part481 — context entry and no-return boundaries

Close the observed nil/atom/literal context-forwarding and finite record-helper admission refusals. Retain ordinary-only semantics for binary-preserving duplicate wrappers and require typed initialized swap sources in newly proven no-return helpers. One original frame refusal remains in crashdump_viewer;receive/native capture/full application and API-contract boundaries remain explicit. No full MFA classification is promoted from these110 finite profiles.

## Part482 — observed frame refusal closed

The observed safe comparison before an uninitialized Y destination no longer produces a false exception/root edge. All eight canonical comparison BIFs share the already implemented operator semantics. Five invalid operand/destination/root cases remain refused and agree with original compiler diagnostics. No previously observed frame refusal remains in the1321-image inventory;receive/native capture failures may conceal further paths. Full APIs,physical/native/application/performance compatibility are not promoted.

## Native flatmap ordering after key mutation

The [pinned witness and source classification](validation/integration-20261103/native-flat-order-pending/README.md) identify known numeric/order differences for supported native materialized maps with changed binary keys. ordsets:is_equal/2 and is_element/2 disagree in actual public observations; is_set/1 on reverse-ordered operands follows directly from pinned source and the observed strict order. These3 APIs are Known differences, with6 verified and12 still pending. This pre-existing main branch is retained explicitly until a separate physical-key-order fix and full validation.

The [later all21-API native observer](validation/integration-20261103/native-flat-order-all-apis/README.md) expands actual counterexamples to all15 comparison-dependent ordsets MFAs. Current classification is6 verified/15 Known differences/0 pending; the earlier narrower3-known audit remains historical evidence. The separate candidate fix has not been applied here.


Timer PR113: the user explicitly requested a full C# timer port with retained Erlang/BEAM and selectable implementation. This is the overriding authorization for this module; the general pure-OTP policy remains. See [timer backend and review evidence](timer-backends.md).
