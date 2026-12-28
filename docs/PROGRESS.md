# Project progress

[Part 2750](validation/part-2750/README.md) adds 33 C# registrations and 560 distinct exports. All 610 previously different host dictionary observations now agree. The [complete Release run](validation/part-2750/coverage.json) covers 11,408 cases.

[Part 2749](validation/part-2749/README.md) checks enforced heap limits before promotion and sizes minor destinations from the young gap and reserved margin. All 420 worker results agree with OTP 29.2.1, including the 28 workers killed unnecessarily on the previous build. The new physical checks cover 15 refusals and six accepted allocations. The Windows [catalog](validation/part-2749/catalog.json) passed 23 async controls after the child-death check was tied to the retiring row. See the [complete Release run](validation/part-2749/coverage.json) and [first attempt](validation/part-2749/initial.json).

The [post-merge tuple correction](validation/part-2748/tuple-heap/README.md) preserves guest sharing and accounts for heap fragments and live caller slots during collection. All [16,978 distinct worker observations](validation/part-2748/tuple-heap/matrix.json) agree with OTP, including 7,922 previously different rows. The [Release catalog](validation/part-2748/tuple-heap/coverage.json) covers 11,141 cases with six new tests. The [registration totals](validation/part-2748/tuple-heap/inventory.json) stay at 190 modules and 3,120 ordinary exports. See the [work queue](remaining-work/AUTONOMOUS_PROGRESS.md) for the remaining differences.

The [PR 175 correction](validation/part-2748/ci-windows/README.md) checks raw and server file positions, limits sparse binary replies before allocation and fixes slab ownership across hibernation. All [11,135 local Release cases](validation/part-2748/ci-windows/gate/coverage.json) passed after a complete replay of the partition that needed the OTP provider and Debug port probe. The [first six failures](validation/part-2748/ci-windows/gate/history.json) are retained. Registration totals are unchanged.

[Part 2748](validation/part-2748/README.md) adds 136 modules and 1,067 direct exports. C# now covers 3,120 of 43,369 public functions across 190 modules. The [catalog](validation/part-2748/full.json) passes 11,131 cases. The [module list](validation/part-2748/modules.md) distinguishes complete export sets, partial sets and strict selection. The [checkpoint](remaining-work/AUTONOMOUS_PROGRESS.md) lists the outstanding work.

[Part 2747](validation/part-2747/README.md) adds erl_tracer, scheduler and seq_trace. Direct coverage rises by 19 exports to 2,053 of 43,369 in 54 modules across five libraries. The [Release catalog](validation/part-2747/full.json) passes 10,924 cases on a single set of binaries. The [run history](validation/part-2747/development.json) retains the failed attempts. The [checkpoint](remaining-work/AUTONOMOUS_PROGRESS.md) lists remaining physical allocation, tracing and lifecycle work.

[PR 175 integration](validation/merge-pr-175/README.md) includes main through `3f59e3890b6fe0e9a06315b6a41ffa6d06175837`. The [catalog](validation/merge-pr-175/full.json) passed 10,794 tests. Registration remains at 2,034 direct exports in 51 modules.

[Part 2746](validation/part-2746/README.md) brings direct registration to 2,034 of 43,369 API entries in 51 modules. The eight additions cover 255 exports across collections, calendar and ETS graphs. The [inventory](remaining-work/OTP_RUNTIME_INVENTORY.md) tracks standalone acceptance separately. The change also corrects the measured Windows local time and ETS iteration differences and reduces allocations in BEAM source locations and two-child construction.

[Part 2745](validation/part-2745/README.md) added an enforceable managed-only VM mode and selectable C# implementations of gen and kernel_refc. The [inventory](remaining-work/OTP_RUNTIME_INVENTORY.md) now records 1,779 direct registrations across 43 modules, up by 38 signatures and two modules. Windows missing-library and call-site probes match OTP on the AST, generated C# and BEAM routes. The two [queue operations](validation/part-2745/queue/README.md) retain shared values after collection. Cumulative CLR allocation in the 1,024-item ordering fixture fell from 5.35 GB to 144 MB.

[Part 2744](validation/part-2744/README.md) fixed local publication after sender DOWN and exercised 804 interrupted transfers per engine. The [runtime inventory](remaining-work/OTP_RUNTIME_INVENTORY.md) counts 43,369 API signatures, including 1,741 direct C# registrations in 41 modules across separate profiles. The [work queue](remaining-work/AUTONOMOUS_PROGRESS.md) records the coverage and acceptance boundaries.

[Part 2743](validation/part-2743/README.md) verified shared binary retention after sender exit and retirement after both processes terminate.

[Part 2742](validation/part-2742/README.md) fixed binary staging during concurrent recipient exit and checked monitor delivery and shared storage retirement.

[Part 2741](validation/part-2741/README.md) verified external kill and shared binary retirement with 32,768 unread messages across four scenarios.

[Part 2740](validation/part-2740/README.md) checked 32,768 process lifetimes, native buffer disposal and scratch retention on 16 threads.

[Part 2739](validation/part-2739/README.md) reuses mark sets and relocation lists. Churn allocations dropped about 88 percent on 10,000 cells. Latency varied by warmup.

[Part 2738](validation/part-2738/README.md) budgets unique destinations before copying. The mixed 858-slab probe required 274,940 words instead of the previous 399,828-word upper bound.

[Part 2737](validation/part-2737/README.md) reduced 858 fragmented slabs to 429 on the unpinned workload. All 1,108 distinct selected cases passed.

[Part 2736](validation/part-2736/README.md) measures copying space under fragmentation and pinning. The complete local catalog ran with 146 unresolved cases after isolated checks.

[Part 2735](validation/part-2735/README.md) traces physical cells and record definitions across registered roots and retained old blocks. Four shared BEAM cases and 20 limit observations matched OTP.

[Part 2734](validation/part-2734/README.md) enables physical copying of movable process cells and preserves shared object identity through stable sequence handles.

[Part 2733](validation/part-2733/README.md) compares 28 generation snapshots, including promotion, mandatory full sweeps and removal of the last dictionary root.

[Part 2732](validation/part-2732/README.md) compares 15 stack and handler observations and 16 compound hibernate transfers with OTP 29.2.1. All 24 known differences remain tracked by signature.

[Part 2731](validation/part-2731/README.md) compared 15 local process creation forms and 22 BEAM allocation outcomes with OTP 29.2.1. It adds parent and label queries, pre-sweep warning snapshots and Windows NIF filename corrections.

[Sleep and wake heap sizes](validation/part-2730/README.md) matched OTP 29.2.1 for two hibernate/3 paths at minima of 233 and 610 words. All 706 focused cases passed.

[Hibernate snapshots](validation/part-2729/README.md) matched OTP 29.2.1 for erlang and proc_lib. All 198 focused cases passed.

[Full Windows regression](validation/part-2728/README.md) covered all 10,746 cases. The initial run passed 10,599. The stale orddict refusal was fixed and verified separately. All 146 port cases passed in a separate Windows run. Every original failure has a passing retest.

[Linked and nested reports](validation/part-2721/README.md) match the tested topologies and stack sizes. [Local send costs](validation/part-2724/README.md) match for 26 probes. Nested heap sizes and inner reductions match in all ten comparisons. [Outer reductions](validation/part-2727/README.md) match in all ten pinned scenarios. The measured nested allocation profile also passed the 50 envelope comparisons. [All 24 original local crash reports](validation/part-2720/README.md) match OTP, including reductions. The managed missing-export path uses measured costs. All 28 local exit reasons match, including explicit stacks and wake-up failures. Managed proc_lib matches 40 pinned malformed-option stacks across seven signatures. Managed selection covers 37 modules and 1,683 exports. The paired audit samples 906 signatures using 4,637 calls per backend. The 15 ordsets counterexamples now pass on the original layouts. Whole-domain validation remains open. [Targeted reruns](validation/part-2702/README.md) passed for DETS and Jaro. See [Part 2717](validation/part-2717/README.md).

[Six standalone C# projects](../examples/Embedding) demonstrate embedding from a source checkout. See the [verification record](validation/part-2702/README.md).

[Windows editor checks](validation/part-2701/README.md) cover the packaged Visual Studio classifier. IDE startup remains blocked on the test host.

[Inline Erlang](../examples/InlineErlang) adds opt-in typed CLR and process execution, with [focused Windows validation](validation/part-2700/README.md).

[HybridBasics](../examples/HybridBasics) introduces embedded Erlang through an expression, a single message and a greeting loop. Its [project checks](../examples/HybridBasics/Verify.targets) cover output, exit status and missing prerequisites.

The [vector mark](brand/erlang-net.svg) is shared by the handbook and README. Package builds embed a PNG export. See [verification](validation/part-2693/README.md).

[Dual-target delivery](handbook/Releases.md) builds .NET 10 and .NET 11 in separate checkouts and checks combined packages with both SDKs. See the [validation checkpoint](validation/part-2692/README.md).

[Release setup](handbook/Releases.md) now covers automated tag publication with GitHub OIDC, separate component retries and a C# distribution verifier.

[Developer handbook](handbook/Home.md) covers application builds, interop, editors and distribution. See [delivery evidence](validation/part-2680/README.md) for verification scope.

## Part 2676 - Domain names and BEAM reader compatibility

Removed work-part suffixes from the moved BEAM implementation, SDK integration points and original process monitor checks. Corrected cross-assembly BEAM readers. See [checks](validation/part-2676/README.md).

## Part 2675 - PR 165 source verification and review

PR #165 source checks now follow the split runtime and current build inputs. Split the SDK and debugger types by file and centralized analysis diagnostics. See [checks](validation/part-2675/README.md).

## Part 2674 - Debugger color controls and NuGet symbols

Visual Studio now previews Current, New and Changed values in the editor settings and explains their scope on hover. Local pack operations emit matching portable symbol packages. See [validation](validation/part-2674/README.md).

## Part 2673 - Erlang Observer and hybrid package identity

Erlang Observer samples runtime and host memory, scheduler occupancy, mailboxes and ETS metadata from local CLR and BEAM sessions. The hybrid C# and Erlang metapackage is now Erlang.Net.Hybrid. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

Visual Studio and VS Code have dedicated process views, bounded read-only mailbox queries, OTP parent trees and snapshot comparisons. Added theme-aware controls, three palettes and named personal palettes. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

CLR and BEAM now support independently stopped Erlang processes, PID conditions, mailbox and supervision views. Visual Studio populates native Autos, Locals and Watch. Both extensions default to hover and distinguish local functions, external calls and variables. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

Visual Studio and VS Code show bounded variable previews at the paused statement. The SDK supports stable frame handles, tuple and record fields, map entries, lists and byte or bitstring inspection. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

Erlang.Analysis infers integer intervals, segment lengths, atom-key map fields and tagged record tuples. Successful calls constrain callers. PLT v3 retains direct argument comparisons. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

Erlang.Analysis specializes polymorphic contracts and callback applications across source and NuGet boundaries. PLT v2 preserves type variables, function shapes, deferred applications and public parameterized aliases. Legacy public v1 tables remain readable. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

Erlang.Analysis now owns abstract-form inference, contract checking, persistent tables and restored NuGet interface discovery. The shared editor service and SDK adapt compiler forms to that engine. Packages expose only public summaries. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

The SDK and both IDEs now analyze a graph of compiler forms with bounded iteration, clause domains, flow-sensitive guards, inferred returns and contract checks. MSBuild supports warnings, CI errors, SARIF and reuse of clean input sets. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed editor analysis

Both editor clients use compiler EPP, erl_lint, bounded type analysis, callback contract checks and compiler-checked rename edits. OTP behaviour_info matched 210 required callbacks in 57 modules. [Evidence](validation/part-2665/README.md).

## Part 2664 - Shared Erlang IntelliSense

Both IDEs use the same local OTP catalog and incremental language index. Added semantic classification, signatures, workspace search, header completion, static rename and export actions. [Evidence](validation/part-2664/README.md).

## Part 2663 - Visual Studio projects and shared Erlang language service

Visual Studio 2026 loaded three .erlproj projects with dependencies, built the solution and ran both EUnit rows. The new console wizard produced a runnable hello_world project. Both editors launched the shared language server and navigated across files. [Evidence](validation/part-2663/README.md).

## Part 2662 - Compiler debug maps and Visual Studio 2026

Compiler maps use expanded Erlang forms. Both .NET engines passed the recursive header, closure and exception scenarios. Visual Studio 2026 and VS Code ran the sample via separate extensions. [Guide](ERLANG_SDK.md#visual-studio-2026) · [Evidence](validation/part-2662/README.md)

## Part 2661 - Erlang source debugging in VS Code

The local VSIX builds and launches pure Erlang applications using the SDK debug profile. Verified editor navigation, breakpoints, stack and variables on CLR and BEAM in VS Code. Direct protocol checks also exercise stepping and local library frames. [Guide](ERLANG_SDK.md#debug-erlang-applications-in-vs-code) · [Evidence](validation/part-2661/README.md)

## Part 2660 - EUnit and dotnet test for .erlproj

Pure Erlang projects can use dotnet test. The SDK includes a VSTest adapter for exported tests and generators, runs CLR and BEAM cases separately and can compare with original EUnit. The erlang-test template creates a ready-to-run project. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

ErlangOtpRelease generates a versioned tree with original OTP boot artifacts, launchers and configuration. The orders example starts on the bundled ERTS after archive extraction, with no installation on PATH. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

The language SDK supports manual application startup and automatic startup before main or in a service without main. CLR and BEAM callbacks share the local controller and can run together. Normal host completion stops remaining applications in reverse start order. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

The language SDK builds an application tree from one descriptor or an explicit application name per project. Project and package references carry resources, application dependencies and headers. A two-project example runs on CLR, BEAM on .NET and installed ERTS. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

The console template uses export-based entry discovery. Both SDKs ship the same MSBuild task library. Single, Unified and Split have explicit validation. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

The SDK reports dependency alternatives, blockers and estimated package bytes. A baseline report measures net change across two publications. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

Both SDKs now emit a [Markdown and JSON publication report](ERLANG_SDK.md#explain-a-publication) explaining startup choices, package dependencies and engine paths. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

The SDK restores exact user package variants for direct and transitive catalogs. Cold-cache tests cover Clr, Beam, Both, mixed execution and C# delivery. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Hosts now combine evaluated ProjectReference requirements and NuGet package declarations. Local, installed, mixed and local-again runs agreed on the OTP plan and application result. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

Library packages now carry OTP declarations. The application resolves transitive requirements and can override OTP and user modules individually. Installed checks cover Erlang and C# hosts and conflict handling. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

The local feed now has 34 Beam, 34 Clr, four Managed and 34 family packages. The OTP SDK resolves module dependencies at restore and starts the selected implementations. All 18 installed-package checks and 146 focused runtime cases passed on Windows. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

Windows Release builds the standalone BEAM reader and optional VM. The SDK matrix passes all 17 checks, including real OTP 29.2.1 execution and a format-only consumer. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

Pure Erlang apps and libraries build, pack and publish locally. The full regression gate remains open. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

The default reference now points to OTP 29.2.1. The [promotion record](validation/part-2643/README.md) connects the compiler, boot image, original libraries, runtime checks and generated readiness reports to the reviewed candidate.

## Part 2642 - OTP candidate checks (before promotion)

The [upgrade audit](validation/part-2642/README.md) adds provider inventory checks, 16 behavior comparisons and a full Windows harness sweep with targeted retries. All 15 jobs passed on the separate CI candidate including the 10,746-test join.

## Part 2641 - Runtime selection and target compiler differences

The [runtime audit and compiler analysis](validation/part-2641/README.md) close the four startup and export findings under the tested selections and attribute all 165 target-profile differences. OTP-29.1.1 remains active.

## Part 2640 - Full OTP upgrade rehearsal

The [upgrade rehearsal](validation/part-2640/README.md) covers release admission, boot regeneration, active workflow pins, fixtures, Managed exports, full-corpus comparisons and reversible transfer. The active release remains OTP-29.1.1.

## Part 2639 - Isolated OTP update candidate

The [OTP updater](../tools/Build/Erlang.OtpUpdate/README.md) stages a disposable target tree. The active release remains OTP-29.1.1.

## Part 2638 - Isolated package consumers

[Package consumer checks](validation/part-2638/initial-checks.json) cover catalog publication and initial library runs after copying the shared fixture.

## Part 2637 - Windows checkout

Both monitor snapshots retain their hashes with Windows line ending conversion enabled. [13 plans passed](validation/part-2637/fixed-plans.json).

## Part 2636 - Source cleanup and validation

[Internal type cleanup](validation/part-2632-types/README.md) and the [literal inventory](validation/part-2636-literals/README.md) passed 10,745 tests and preserved 744 registrations.

## Part 2634 - Unix include_lib

[Ubuntu x86-64 and macOS ARM64](validation/part-2634/README.md) passed 38/38 per mode against native OTP 29.1.1. Both matched the Windows fixture outcomes.

## Part 2631 - Multiple library roots and archives

[Windows OTP 29.1.1](validation/part-2631/README.md) matched all 38 library cases including 30 executions per mode and eight compiler rejections. Ordered roots and archive selection are shared by file compilers. P1 passed 30/30 in each mode.

## Part 2630 - Library version selection

The [Windows include_lib checks](validation/part-2630/includes.json) matched OTP 29.1.1 in all 16 cases, including 13 executed modules and three expected rejections. Each version supplies a distinct header value.

## Part 2628 - BEAM file compilation and import resolution

The [Windows P1 comparison](validation/part-2628/table.md) matched OTP 29.1.1 in all 30 cases for generated C#, BEAM on ERTS and BEAM on .NET. All 24 generated images matched byte for byte. Six cases reject at compile time.

## Part 2616 - Standard-stack C# initialization

The [standard-stack run](validation/part-2608/README.md) generated, compiled and initialized 1,366 Windows OTP modules. The C# path matched all 30 P1 observations.

## Part 2615 - Windows OTP to C#

The [Windows OTP C# run](validation/part-2607/README.md) generated and compiled all 1,366 release targets independently. Execution coverage remains partial.

## Part 2614 - Project license

The owner selected [Apache-2.0](../LICENSE) for original Erlang.Net code. See the [license audit](license-audit.md) for scope and the [notice index](../licenses/README.md) for third-party terms.

## Part 2613 - Contributing

The [contribution guide](../CONTRIBUTING.md) covers reproducible reports, patches and validation.

## Part 2612 - [Adaptive Pure joins](../examples/Interop/Pure/README.md#choosing-a-plan)

Composite exact joins and automatic selection passed local CLI and VS MSBuild checks. See [70 validation cells](validation/part-2612/results.md).

## Part 2611 - [Automatic Pure joins](../examples/Interop/Pure/README.md#automatic-equality-joins)

Pure recognizes eligible exact key equalities and indexes the inner list. [Comparison](validation/part-2611/results.md) covers scanning and LINQ Join.

## Part 2610 - [Pure invoices](../examples/Interop/Pure/README.md)

Added local functions, recursion, nested generators and typed object initializers. [Invoice measurements](validation/part-2610/results.md) include two LINQ strategies.

## Part 2609 - [Typed lists](../examples/Interop/Pure/README.md)

Replaced the fixed query recognizer with typed list lowering over the Erlang compiler AST. Checked generic and user-class lists and [measured LINQ](validation/part-2609/results.md).

## Part 2608 - [C# interop](../examples/Interop/README.md)

Added a checked Int32 list generator, a timed Erlang entry point and a host with a registered async service.

## Part 2607 - Project guide

Both quick-start paths returned 42 on Windows x64. See the [guide](project-guide.md) and [validation notes](changelog/0217.md).

## Part 2606 - CLR profile

Measured four matching CLI workloads and repeated P1. See the [profile](validation/part-2606/profile.md).

## Part 2605 - Differential file execution

The [file comparison](validation/part-2605/table.md) now executes a shared 29-input corpus through both CLI commands and the OTP oracle. See the [runtime audit](validation/part-2605/audit.md).

## Part 2604 - Managed CLI file input

The installed CLI generated six modules from files. Each compiled and returned the OTP 29.1.1 reference term. See [the checkpoint](changelog/0216.md).

## Part 2603 - Windows source admission

[Local source checks](changelog/0216.md) passed for all three Windows admission steps.

## Part 2602 - Compiler atom initialization

Local comparisons matched 781/781 RabbitMQ files without an atom snapshot and 1,366/1,366 Windows OTP files. See [Part 2602](changelog/0216.md).

## Part 2601 - Parallel Windows release comparison

[Four GitHub jobs](https://github.com/develmax/Erlang.Net/actions/runs/50217554582) rebuilt and matched 1,366 complete files on b14b01523311c57cb003c85be3197675ea455c39. See the separate [local validation record](validation/part-2601-beam-regression/project/README.md).

## Part 2600 - External Rebar3 builds

[85/85 BEAM files](validation/part-2600-rebar/README.md) matched across 76 modules and nine additional test builds. Two JSX signed-zero failures reproduced on both compilers.

## Part 2599 - PR 153 source admission

[All 5,401 bindings](validation/part-2599-onload-binding/after.json) passed locally after refreshing the on-load source digest. The current head still requires full validation.

## Part 2598 - Windows build inputs

The [recipe comparison](validation/part-2598-build-rules/README.md) preserved 1,366 profiles across 34 applications. All 91 sampled files matched OTP, including the 11 rechecked targets. The full connected gate is pending.

## Part 2597 - Compiler input checkpoint

[Five complete BEAM comparisons](validation/part-2597-compiler-inputs/README.md) passed for parameterized types, object classes, recursion, a large enumeration and its importing module. The independent focused run passed 8/8. The full project and Windows release checks are pending.

## Part 2596 — Lazy loading in the transform host

The trusted compiler code path now resolves computed module calls on first use. The runtime publishes an on_load module after successful callback termination and permits a fresh load after rejection. [Four successful compilations and two expected failures](validation/part-2596-transform-loading/cases/comparison.json) agree with OTP 29.1.1. The 1,366-file comparison below used the ordinary compiler path and preceded the host-only change.

## Part 2595 — External transforms and ASN.1

External BEAM transform providers can be selected through an explicit code path. The translated ASN.1 compiler handles the six independent BER variants, the imported type example and ELDAPv3. The target adapter derives ten explicit target overrides from pinned Makefiles. After correcting constructor recursion in translated passes, [all 51 selected third-party files](validation/part-2595-otp-inputs/libraries/third2.json) and [all 1,366 release files](validation/part-2595-otp-inputs/corpus/report.json) match whole OTP images. [Evidence and scope](validation/part-2595-otp-inputs/README.md).

## Part 2594 — Windows source admission

All 13 source checks passed locally after refreshing the nested monitor and native manifests. [Part 2594 evidence](validation/part-2594-pr152-admission/after.json) covers preflight only.

## Part 2593 — The Erlang compiler matches the Windows release

The same C# compiler passes now process ordinary source, transformed forms and the release profile. Assembly input joins the post-code-generation passes. The old direct emitter was removed. An uncached comparison matched **1,366/1,366 complete files** totaling 52,525,792 bytes. This adds 512 matches over the stored full census and 28 on the 78-file Part 2592 selection, with no losses. All seven additional source examples matched without a build profile.

[Inputs, timings and regression](validation/part-2593-compiler-passes/README.md) · [Routing audit](validation/part-2593-compiler-passes/audit/README.md) · [Remaining runtime and generator boundaries](NEXT_STEPS.md)

## Previous measurements

Part 2592 closes validation of the merged PR 150 tree. The full managed harness passed 10,718 cases and the remote Windows platform passed 7,845. The compact compiler matched 50/78 whole files, including 12/12 controls. The package checks finished after recovery from disk exhaustion. [Scopes and failures](validation/part-2592-pr150-validation/README.md).

Part 2591 integrates main f53eadd0b and repairs the ten Windows PR 150 regressions in the direct emitter. After integrating main, 11/11 targeted tests passed in 13.100 seconds, including all ten original failures and the selected parse transform. The standard boot child passed 32 file-service comparisons in 43.301 seconds. [Validation](validation/part-2591-frame-repair/README.md).

Part 2590 adds managed OTP 29.1.1 comment scanning and executes a source-built BEAM parse transform before direct emission in an explicit prepared host. The genuine merl_transform stage matched 32 annotated native forms, not the complete release image. [Scoped validation](validation/part-2590-merl-transform/README.md).

Part 2589 keeps saved results in X0 across proven live edges. The 65 selected releases retained 41 whole-file matches and 24 differences. The historical 855/1,366 combines earlier measurements. Full fresh acceptance is outstanding. [Validation](validation/part-2589-yregs/README.md).

Part 2529 matched 961/1656 normalized functions, 0/3 files plus 28/28 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2529-positioned-fields/README.md).

Part 2528 matched 924/1656 normalized functions, 0/3 files plus 165/165 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2528-tagged-prefix-calls/README.md).

Part 2527 matched 883/1656 normalized functions, 0/3 files plus 4/4 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2527-cursor-inputs/README.md).

Part 2526 matched 802/1656 normalized functions, 0/3 files plus 4/4 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2526-binary-prefix-fold/README.md).

Part 2525 matched 773/1656 normalized functions, 0/3 files plus 29/29 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2525-field-sequence/README.md).

Part 2524 matched 990/2280 normalized functions, 0/16 files plus 142/142 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2524-producer-spines/README.md).

Part 2523 matched 985/2280 normalized functions, 0/16 files plus 135/135 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2523-terminal-mapper-lines/README.md).

Part 2522 matched 976/2280 normalized functions, 0/16 files plus 142/142 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2522-generator-exits/README.md).

Part 2521 matched 615/1248 normalized functions, 0/8 files plus 32/32 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2521-nested-mapper/README.md).

Part 2520 matched 610/1248 normalized functions, 0/8 files plus 20/20 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2520-projected-list-cursors/README.md).

Part 2519 matched 593/1248 normalized functions, 0/8 files plus 18/18 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2519-mapper-calls/README.md).

Part 2518 matched 506/1377 normalized functions, 0/6 files plus 7/7 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2518-mapped-spine/README.md).

Part 2517 matched 758/1656 normalized functions, 0/3 files plus 1/1 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2517-byte-arms/README.md).

Part 2516 matched 737/1656 normalized functions, 0/3 files plus 41/41 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2516-length-arms/README.md).

Part 2515 matched 622/1656 normalized functions, 0/3 files plus 143/143 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2515-length-paths/README.md).

Part 2514 matched 478/1377 normalized functions, 0/6 files plus 269/269 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2514-cons-arms/README.md).

Part 2513 matched 463/1377 normalized functions, 0/6 files plus 117/117 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2513-projected-arms/README.md).

Part 2512 matched 352/896 normalized functions, 0/8 files plus 32/32 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2512-projection-captures/README.md).

Part 2511 matched 348/896 normalized functions, 0/8 files plus 32/32 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2511-dynamic-tail-cycles/README.md).

Part 2510 matched 418/1656 normalized functions, 0/3 files plus 20/20 controls. The Part 2507 inventory is documented in Part 2509. [Validation](validation/part-2510-pair-lifetimes/README.md).

Part 2509 matched 488/679 normalized functions, 4/24 files plus 595/595 controls. Part 2507 inventory verified 854/1366 files, with 510 differences, a rejection and a process crash. Part 2509 compiled json separately. [Validation](validation/part-2509-guard-chains/README.md).

Part 2508 matched 488/679 normalized functions, 4/24 files plus 41/41 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2508-projected-list/README.md).

Part 2507 matched 486/679 normalized functions, 4/24 files plus 230/230 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2507-discarded-protection/README.md).

Part 2506 matched 485/679 normalized functions, 4/24 files plus 25/25 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2506-call-result-join/README.md).

Part 2505 matched 484/679 normalized functions, 4/24 files plus 143/143 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2505-shared-fields/README.md).

Part 2504 matched 482/679 normalized functions, 4/24 files plus 20/20 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2504-keyed-field/README.md).

Part 2503 matched 481/679 normalized functions, 4/24 files plus 364/364 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2503-alternative-kills/README.md).

Part 2502 matched 480/679 normalized functions, 4/24 files plus 635/635 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2502-branch-reader/README.md).

Part 2501 matched 479/679 normalized functions, 4/24 files plus 273/273 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2501-lifted-bindings/README.md).

Part 2500 matched 478/679 normalized functions, 4/24 files plus 850/850 controls. The 850 controls from Part 2438 were recompiled on the same compiler as these 24 candidates. [Validation](validation/part-2500-prefix-result/README.md).

Part 2499 matched 477/679 normalized functions, 4/24 files plus 226/226 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2499-nested-predicate/README.md).

Part 2498 matched 476/679 normalized functions, 4/24 files plus 11/11 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2498-nested-reference/README.md).

Part 2497 matched 475/679 normalized functions, 4/24 files plus 66/66 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2497-projected-prefix/README.md).

Part 2496 matched 474/679 normalized functions, 4/24 files plus 12/12 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2496-caught-payload/README.md).

Part 2495 matched 473/679 normalized functions, 4/24 files plus 165/165 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2495-mapped-suffix/README.md).

Part 2494 matched 471/679 normalized functions, 4/24 files plus 109/109 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2494-checked-generator/README.md).

Part 2493 matched 470/679 normalized functions, 4/24 files plus 208/208 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2493-retained-apply/README.md).

Part 2492 matched 469/679 normalized functions, 4/24 files plus 174/174 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2492-retained-builder/README.md).

Part 2491 matched 467/679 normalized functions, 4/24 files plus 145/145 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2491-branch-effects/README.md).

Part 2490 matched 465/679 normalized functions, 4/24 files plus 10/10 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2490-guarded-conversion/README.md).

Part 2489 matched 464/679 normalized functions, 4/24 files plus 45/45 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2489-retired-messages/README.md).

Part 2488 matched 463/679 normalized functions, 4/24 files plus 81/81 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2488-length-choice/README.md).

Part 2487 matched 461/679 normalized functions, 4/24 files plus 213/213 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2487-projected-calls/README.md).

Part 2486 matched 460/679 normalized functions, 4/24 files plus 192/192 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2486-dead-spills/README.md).

Part 2485 matched 459/679 normalized functions, 4/24 files plus 152/152 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2485-branch-lists/README.md).

Part 2484 matched 458/679 normalized functions, 4/24 files plus 51/51 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2484-projected-reads/README.md).

Part 2483 matched 457/679 normalized functions, 4/24 files plus 370/370 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2483-saved-list-tests/README.md).

Part 2482 matched 456/679 normalized functions, 4/24 files plus 222/222 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2482-filtered-rows/README.md).

Part 2481 matched 455/679 normalized functions, 4/24 files plus 36/36 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2481-joined-choices/README.md).

Part 2480 matched 454/679 normalized functions, 4/24 files plus 165/165 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2480-carried-mapping/README.md).

Part 2479 matched 452/679 normalized functions, 4/24 files plus 87/87 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2479-projected-trim/README.md).

Part 2478 matched 451/679 normalized functions, 4/24 files plus 125/125 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2478-branch-results/README.md).

Part 2477 matched 450/679 normalized functions, 4/24 files plus 73/73 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2477-bif-products/README.md).

Part 2476 matched 448/679 normalized functions, 4/24 files plus 67/67 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2476-retained-list-arguments/README.md).

Part 2475 matched 445/679 normalized functions, 4/24 files plus 23/23 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2475-keyed-modules/README.md).

Part 2474 matched 444/679 normalized functions, 3/24 files plus 14/14 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2474-inherited-errors/README.md).

Part 2473 matched 435/679 normalized functions, 3/24 files plus 52/52 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2473-record-options/README.md).

Part 2472 matched 434/679 normalized functions, 2/24 files plus 6/6 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2472-binary-columns/README.md).

Part 2471 matched 433/679 normalized functions, 2/24 files plus 1/1 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2471-tagged-bits/README.md).

Part 2470 matched 432/679 normalized functions, 2/24 files plus 33/33 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2470-mode-scans/README.md).

Part 2469 matched 430/679 normalized functions, 2/24 files plus 126/126 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2469-projected-series/README.md).

Part 2468 matched 429/679 normalized functions, 2/24 files plus 61/61 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2468-shared-key-guards/README.md).

Part 2467 matched 427/679 normalized functions, 2/24 files plus 139/139 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2467-terminal-fields/README.md).

Part 2466 matched 424/679 normalized functions, 2/24 files plus 4/4 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2466-divided-ranges/README.md).

Part 2465 matched 422/679 normalized functions, 2/24 files plus 9/9 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2465-guarded-codes/README.md).

Part 2464 matched 420/679 normalized functions, 2/24 files plus 20/20 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2464-offset-argument/README.md).

Part 2463 matched 419/679 normalized functions, 2/24 files plus 19/19 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2463-outgoing-values/README.md).

Part 2462 matched 415/679 normalized functions, 2/24 files plus 12/12 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2462-branch-products/README.md).

Part 2461 matched 414/679 normalized functions, 1/24 files plus 12/12 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2461-mapped-sequences/README.md).

Part 2460 matched 414/679 normalized functions, 1/24 files plus 12/12 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2460-projected-products/README.md).

Part 2459 matched 414/679 normalized functions, 1/24 files plus 31/31 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2459-column-tails/README.md).

Part 2458 matched 413/679 normalized functions, 1/24 files plus 172/172 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2458-saved-products/README.md).

Part 2457 matched 412/679 normalized functions, 1/24 files plus 15/15 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2457-record-replacements/README.md).

Part 2456 matched 410/679 normalized functions, 1/24 files plus 108/108 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2456-predicate-scans/README.md).

Part 2455 matched 408/679 normalized functions, 1/24 files plus 165/165 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2455-mapped-captures/README.md).

Part 2454 matched 406/679 normalized functions, 1/24 files plus 131/131 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2454-projected-calls/README.md).

Part 2453 matched 404/679 normalized functions, 1/24 files plus 8/8 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2453-excluded-keys/README.md).

Part 2452 matched 403/679 normalized functions, 1/24 files plus 31/31 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2452-tuple-list-omission/README.md).

Part 2451 matched 402/679 normalized functions, 1/24 files plus 127/127 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2451-list-products/README.md).

Part 2450 matched 401/679 normalized functions, 0/24 files plus 38/38 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2450-arity-products/README.md).

Part 2449 matched 400/679 normalized functions, 0/24 files plus 6/6 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2449-tail-success/README.md).

Part 2448 matched 399/679 normalized functions, 0/24 files plus 95/95 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2448-tagged-products/README.md).

Part 2447 matched 398/679 normalized functions, 0/24 files plus 2/2 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2447-constructor-runs/README.md).

Part 2446 matched 397/679 normalized functions, 0/24 files plus 3/3 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2446-tuple-inputs/README.md).

Part 2445 matched 394/679 normalized functions, 0/24 files plus 48/48 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2445-proven-tail-guards/README.md).

Part 2444 matched 392/679 normalized functions, 0/24 files plus 29/29 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2444-arm-constants/README.md).

Part 2443 matched 391/679 normalized functions, 0/24 files plus 20/20 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2443-predicate-references/README.md).

Part 2442 matched 385/679 normalized functions, 0/24 files plus 4/4 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2442-shared-columns/README.md).

Part 2441 matched 383/679 normalized functions, 0/24 files plus 10/10 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2441-apply-frames/README.md).

Part 2440 matched 381/679 normalized functions, 0/24 files plus 5/5 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2440-rebuilt-pairs/README.md).

Part 2439 matched 380/679 normalized functions, 0/24 files plus 13/13 controls. Part 2438 measured 850/850 separately. [Validation](validation/part-2439-local-selector/README.md).

Part 2438 matched 1649/1649 normalized functions, 48/48 files plus 802/802 controls. A separate probe of 25 more found 24 different and one source rejection. The other 491 were not measured. [Validation](validation/part-2438-setup-delivery/README.md).

Part 2437 matched 1648/1649 normalized functions, 47/48 files plus 16/16 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2437-watched-exit/README.md).

Part 2436 matched 1647/1649 normalized functions, 47/48 files plus 19/19 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2436-callback-replies/README.md).

Part 2435 matched 1646/1649 normalized functions, 47/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2435-wrapped-options/README.md).

Part 2434 matched 1645/1649 normalized functions, 47/48 files plus 1/1 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2434-typed-mail/README.md).

Part 2433 matched 1644/1649 normalized functions, 47/48 files plus 1/1 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2433-pending-answers/README.md).

Part 2432 matched 1643/1649 normalized functions, 47/48 files plus 12/12 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2432-visit-counters/README.md).

Part 2431 matched 1642/1649 normalized functions, 47/48 files plus 6/6 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2431-retained-routes/README.md).

Part 2430 matched 1639/1649 normalized functions, 47/48 files plus 1/1 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2430-caught-groups/README.md).

Part 2429 matched 1636/1649 normalized functions, 47/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2429-dual-marker/README.md).

Part 2428 matched 1635/1649 normalized functions, 47/48 files plus 21/21 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2428-mail-columns/README.md).

Part 2427 matched 1632/1649 normalized functions, 47/48 files plus 9/9 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2427-fold-columns/README.md).

Part 2426 matched 1629/1649 normalized functions, 46/48 files plus 18/18 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2426-joined-columns/README.md).

Part 2425 matched 1626/1649 normalized functions, 46/48 files plus 23/23 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2425-guarded-callbacks/README.md).

Part 2424 matched 1623/1649 normalized functions, 46/48 files plus 34/34 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2424-remote-columns/README.md).

Part 2423 matched 1618/1649 normalized functions, 46/48 files plus 9/9 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2423-singleton-alternatives/README.md).

Part 2422 matched 1616/1649 normalized functions, 46/48 files plus 43/43 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2422-projected-order/README.md).

Part 2421 matched 1616/1649 normalized functions, 45/48 files plus 14/14 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2421-nested-envelopes/README.md).

Part 2420 matched 1615/1649 normalized functions, 45/48 files plus 12/12 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2420-guarded-record-forward/README.md).

Part 2419 matched 1614/1649 normalized functions, 45/48 files plus 5/5 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2419-retained-columns/README.md).

Part 2418 matched 1613/1649 normalized functions, 45/48 files plus 1/1 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2418-excluded-columns/README.md).

Part 2417 matched 1612/1649 normalized functions, 45/48 files plus 13/13 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2417-finite-projection/README.md).

Part 2416 matched 1611/1649 normalized functions, 45/48 files plus 10/10 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2416-grouped-record-fold/README.md).

Part 2415 matched 1610/1649 normalized functions, 45/48 files plus 40/40 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2415-pair-accumulator/README.md).

Part 2414 matched 1609/1649 normalized functions, 45/48 files plus 7/7 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2414-nested-lookups/README.md).

Part 2413 matched 1608/1649 normalized functions, 45/48 files plus 8/8 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2413-mapped-pairs/README.md).

Part 2412 matched 1607/1649 normalized functions, 45/48 files plus 75/75 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2412-projected-fields/README.md).

Part 2411 matched 1605/1649 normalized functions, 45/48 files plus 206/206 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2411-record-aliases/README.md).

Part 2410 matched 1603/1649 normalized functions, 45/48 files plus 183/183 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2410-captured-difference/README.md).

Part 2409 matched 1601/1649 normalized functions, 44/48 files plus 12/12 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2409-guarded-rows/README.md).

Part 2408 matched 1600/1649 normalized functions, 44/48 files plus 42/42 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2408-pair-flow/README.md).

Part 2407 matched 1599/1649 normalized functions, 44/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2407-saved-closure/README.md).

Part 2406 matched 1598/1649 normalized functions, 44/48 files plus 34/34 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2406-nested-cells/README.md).

Part 2405 matched 1597/1649 normalized functions, 44/48 files plus 68/68 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2405-membership-projection/README.md).

Part 2404 matched 1596/1649 normalized functions, 44/48 files plus 22/22 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2404-difference-dispatch/README.md).

Part 2403 matched 1595/1649 normalized functions, 44/48 files plus 7/7 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2403-key-append/README.md).

Part 2402 matched 1593/1649 normalized functions, 44/48 files plus 11/11 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2402-singleton-traversals/README.md).

Part 2401 matched 1586/1649 normalized functions, 44/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2401-timed-monitor/README.md).

Part 2400 matched 1585/1649 normalized functions, 43/48 files plus 17/17 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2400-protected-pairs/README.md).

Part 2399 matched 1584/1649 normalized functions, 43/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2399-collection-dispatch/README.md).

Part 2398 matched 1583/1649 normalized functions, 43/48 files plus 83/83 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2398-tuple-append/README.md).

Part 2397 matched 1582/1649 normalized functions, 43/48 files plus 23/23 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2397-recursive-map-fields/README.md).

Part 2396 matched 1581/1649 normalized functions, 43/48 files plus 27/27 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2396-nested-map-defaults/README.md).

Part 2395 matched 1580/1649 normalized functions, 43/48 files plus 7/7 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2395-receive-map-guards/README.md).

Part 2394 matched 1579/1649 normalized functions, 43/48 files plus 25/25 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2394-map-value-joins/README.md).

Part 2393 matched 1577/1649 normalized functions, 43/48 files plus 6/6 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2393-nested-map-paths/README.md).

Part 2392 matched 1575/1649 normalized functions, 43/48 files plus 29/29 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2392-recursive-mailbox/README.md).

Part 2391 matched 1574/1649 normalized functions, 42/48 files plus 13/13 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2391-tagged-effects/README.md).

Part 2390 matched 1573/1649 normalized functions, 42/48 files plus 17/17 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2390-monitor-joins/README.md).

Part 2389 matched 1572/1649 normalized functions, 42/48 files plus 25/25 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2389-guarded-cursor/README.md).

Part 2388 matched 1570/1649 normalized functions, 42/48 files plus 23/23 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2388-counted-queue/README.md).

Part 2387 matched 1567/1649 normalized functions, 42/48 files plus 48/48 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2387-field-proofs/README.md).

Part 2386 matched 1565/1649 normalized functions, 42/48 files plus 64/64 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2386-notified-products/README.md).

Part 2385 matched 1563/1649 normalized functions, 42/48 files plus 27/27 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2385-fallback-lifetimes/README.md).

Part 2384 matched 1560/1649 normalized functions, 41/48 files plus 22/22 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2384-projected-map/README.md).

Part 2383 matched 1559/1649 normalized functions, 41/48 files plus 30/30 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2383-finite-retry/README.md).

Part 2382 matched 1558/1649 normalized functions, 41/48 files plus 24/24 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2382-length-continuations/README.md).

Part 2381 matched 1555/1649 normalized functions, 41/48 files plus 43/43 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2381-disjoint-payloads/README.md).

Part 2380 matched 1553/1649 normalized functions, 41/48 files plus 46/46 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2380-protected-append/README.md).

Part 2379 matched 1548/1649 normalized functions, 41/48 files plus 19/19 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2379-protected-sources/README.md).

Part 2378 matched 1546/1649 normalized functions, 41/48 files plus 5/5 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2378-protected-calls/README.md).

Part 2377 matched 1544/1649 normalized functions, 41/48 files plus 10/10 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2377-projected-return/README.md).

Part 2376 matched 1543/1649 normalized functions, 41/48 files plus 56/56 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2376-nested-rows/README.md).

Part 2375 matched 1540/1649 normalized functions, 41/48 files plus 15/15 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2375-map-watch/README.md).

Part 2374 matched 1538/1649 normalized functions, 41/48 files plus 21/21 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2374-send-continuations/README.md).

Part 2373 matched 1536/1649 normalized functions, 41/48 files plus 28/28 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2373-product-sends/README.md).

Part 2372 matched 1535/1649 normalized functions, 41/48 files plus 52/52 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2372-receive-product-returns/README.md).

Part 2371 matched 1533/1649 normalized functions, 41/48 files plus 2/2 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2371-projected-replies/README.md).

Part 2370 matched 1530/1649 normalized functions, 41/48 files plus 13/13 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2370-measured-arguments/README.md).

Part 2369 matched 1529/1649 normalized functions, 41/48 files plus 7/7 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2369-dominating-literals/README.md).

Part 2368 matched 1529/1649 normalized functions, 41/48 files plus 32/32 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2368-protected-resources/README.md).

Part 2367 matched 1526/1649 normalized functions, 40/48 files plus 4/4 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2367-indexed-conversion/README.md).

Part 2366 matched 1524/1649 normalized functions, 40/48 files plus 5/5 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2366-reversed-pairs/README.md).

Part 2365 matched 1522/1649 normalized functions, 40/48 files plus 17/17 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2365-prefix-columns/README.md).

Part 2364 matched 1521/1649 normalized functions, 40/48 files plus 22/22 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2364-mailbox-paths/README.md).

Part 2363 matched 1519/1649 normalized functions, 40/48 files plus 14/14 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2363-paired-masks/README.md).

Part 2362 matched 1517/1649 normalized functions, 40/48 files plus 6/6 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2362-normalized-fields/README.md).

Part 2361 matched 1515/1649 normalized functions, 40/48 files plus 5/5 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2361-reply-retries/README.md).

Part 2360 matched 1513/1649 normalized functions, 40/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2360-bounded-requests/README.md).

Part 2359 matched 1510/1649 normalized functions, 40/48 files plus 6/6 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2359-projected-binaries/README.md).

Part 2358 matched 1508/1649 normalized functions, 40/48 files plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2358-receive-accumulator/README.md).

Part 2357 matched 1506/1649 normalized functions, 40/48 files plus 6/6 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2357-protected-values/README.md).

Part 2356 matched 1505/1649 normalized functions, 40/48 files plus 8/8 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2356-guarded-inputs/README.md).

Part 2355 matched 1503/1649 normalized functions, 40/48 files plus 104/104 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2355-column-branches/README.md).

Part 2354 matched 1502/1649 normalized functions, 40/48 files plus 104/104 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2354-record-selector/README.md).

Part 2353 matched 1500/1649 normalized functions, 40/48 files plus 142/142 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2353-tag-returns/README.md).

Part 2352 matched 1499/1649 normalized functions, 40/48 files plus 87/87 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2352-live-projections/README.md).

Part 2351 matched 1497/1649 normalized functions, 40/48 files plus 121/121 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2351-cons-branches/README.md).

Part 2350 matched 1494/1649 normalized functions, 40/48 files plus 121/121 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2350-field-destinations/README.md).

Part 2349 matched 1493/1649 normalized functions, 40/48 files plus 136/136 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2349-retained-tuple-arguments/README.md).

Part 2348 matched 1492/1649 normalized functions, 40/48 files plus 54/54 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2348-delayed-call-fields/README.md).

Part 2347 matched 1490/1649 normalized functions, 40/48 files plus 30/30 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2347-projected-closure-inputs/README.md).

Part 2346 matched 1487/1649 normalized functions, 40/48 files plus 42/42 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2346-bitwise-result-registers/README.md).

Part 2345 matched 1486/1649 normalized functions, 40/48 files plus 16/16 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2345-guard-entry-order/README.md).

Part 2344 matched 1484/1649 normalized functions, 40/48 files plus 40/40 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2344-copied-tuple-arguments/README.md).

Part 2343 matched 1483/1649 normalized functions, 40/48 files plus 51/51 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2343-list-send-effects/README.md).

Part 2342 matched 1482/1649 normalized functions, 40/48 files plus 76/76 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2342-tuple-projection-lifetimes/README.md).

Part 2341 matched 1480/1649 normalized functions, 40/48 files plus 69/69 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2341-recursive-map-inputs/README.md).

Part 2340 matched 1479/1649 normalized functions, 40/48 files plus 64/64 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2340-frameless-guard-inputs/README.md).

Part 2339 matched 1478/1649 normalized functions. Files remain 40/48 plus 3/3 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2339-independent-tail-fields/README.md).

Part 2338 matched 1477/1649 normalized functions. Files remain 40/48 plus 518/518 controls. Part 2337 measured 842/850 separately. [Validation](validation/part-2338-record-callers/README.md).

Part 2337 matched binary.beam in full, 40/48 candidates and 802/802 controls. This measures 842/850 files. The remaining 516 files await remeasurement. [Validation](validation/part-2337-selected-closures/README.md).

Part 2336 reached 45/46 matching functions in binary. Files remain 39/48 plus 162/162 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2336-signed-slice-options/README.md).

Part 2335 reached 43/46 matching functions in binary. Files remain 39/48 plus 22/22 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2335-slice-producers/README.md).

Part 2334 reached 41/46 matching functions in binary. Files remain 39/48 plus 6/6 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2334-writable-binary-folds/README.md).

Part 2333 reached 39/46 matching functions in binary. Files remain 39/48 plus 70/70 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2333-protected-arguments/README.md).

Part 2332 reached 34/46 matching functions in binary. Files remain 39/48 plus 8/8 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2332-fixed-binary-generators/README.md).

Part 2331 eliminated 16 residual calls in binary. Matching files remain 39/48 plus 29/29 controls. Part 2330 measured 841/850 separately. [Validation](validation/part-2331-inline-generators/README.md).

Part 2330 reached 1458/1649 normalized functions. Whole files reached 39/48 and 802/802 controls, 841/850. Another 516 paths were outside this measurement. Part 2319 measured 840/850 separately. [Validation](validation/part-2330-protected-zip-loops/README.md).

Part 2329 reached 1456/1649 normalized functions. Whole files remain 38/48 and 108/108 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2329-protected-cursor-joins/README.md).

Part 2328 reached 1455/1649 normalized functions. Whole files remain 38/48 and 146/146 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2328-retained-tuple-appends/README.md).

Part 2327 reached 1454/1649 normalized functions. Whole files remain 38/48 and 113/113 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2327-partitioned-cons-rows/README.md).

Part 2326 reached 1453/1649 normalized functions. Whole files remain 38/48 and 104/104 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2326-masked-list-cursors/README.md).

Part 2325 reached 1452/1649 normalized functions. Whole files remain 38/48 and 99/99 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2325-tagged-list-continuations/README.md).

Part 2324 reached 1451/1649 normalized functions. Whole files remain 38/48 and 75/75 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2324-caught-reason-selection/README.md).

Part 2323 reached 1450/1649 normalized functions. Whole files remain 38/48 and 30/30 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2323-counted-head-selection/README.md).

Part 2322 reached 1448/1649 normalized functions. Whole files remain 38/48 and 30/30 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2322-measured-call-arguments/README.md).

Part 2321 reached 1446/1649 normalized functions. Whole files remain 38/48 and 56/56 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2321-forwarded-length-bounds/README.md).

Part 2320 reached 1444/1649 normalized functions. Whole files remain 38/48 and 72/72 controls. Part 2319 measured 840/850 separately. [Validation](validation/part-2320-measured-list-offsets/README.md).

Part 2319 reached 1440/1649 normalized functions. Whole files reached 38/48 plus 802/802 controls, 840/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2319-eager-predicate-loops/README.md).

Part 2318 reached 1439/1649 normalized functions. Whole files remain 37/48 and 132/132 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2318-tuple-list-dispatch/README.md).

Part 2317 reached 1438/1649 normalized functions. Whole files remain 37/48 and 121/121 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2317-nested-maybe-results/README.md).

Part 2316 reached 1437/1649 normalized functions. Whole files remain 37/48 and 120/120 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2316-maybe-list-continuations/README.md).

Part 2315 reached 1435/1649 normalized functions. Whole files remain 37/48 and 32/32 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2315-sibling-closure-lists/README.md).

Part 2314 reached 1433/1649 normalized functions. Whole files remain 37/48 and 50/50 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2314-delayed-record-reads/README.md).

Part 2313 reached 1430/1649 normalized functions. Whole files remain 37/48 and 225/225 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2313-closed-guard-directions/README.md).

Part 2312 reached 1427/1649 normalized functions. Whole files remain 37/48 and 147/147 controls. Part 2311 measured 839/850 separately. [Validation](validation/part-2312-literal-record-fields/README.md).

Part 2311 reached 1422/1649 normalized functions. Whole files reached 37/48 plus 802/802 controls, 839/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2311-record-stack-joins/README.md).

Part 2310 reached 1421/1649 normalized functions. Whole files remain 36/48 and 19/19 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2310-record-callback-dispatch/README.md).

Part 2309 reached 1420/1649 normalized functions. Whole files remain 36/48 and 27/27 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2309-captured-receive-tails/README.md).

Part 2308 reached 1418/1649 normalized functions. Whole files remain 36/48 and 32/32 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2308-projected-record-pairs/README.md).

Part 2307 reached 1416/1649 normalized functions. Whole files remain 36/48 and 48/48 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2307-nested-tagged-alternatives/README.md).

Part 2306 reached 1414/1649 normalized functions. Whole files remain 36/48 and 158/158 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2306-tuple-result-flow/README.md).

Part 2305 reached 1411/1649 normalized functions. Whole files remain 36/48 and 173/173 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2305-trimmed-arguments/README.md).

Part 2304 reached 1408/1649 normalized functions. Whole files remain 36/48 and 23/23 controls. Part 2303 measured 838/850 separately. [Validation](validation/part-2304-tuple-field-lists/README.md).

Part 2303 reached 1404/1649 normalized functions. Whole files reached 36/48 plus 802/802 controls, 838/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2303-guarded-state-traversal/README.md).

Part 2302 reached 1403/1649 normalized functions. Whole files remain 35/48 and 24/24 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2302-reported-callbacks/README.md).

Part 2301 reached 1402/1649 normalized functions. Whole files remain 35/48 and 34/34 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2301-depth-walk/README.md).

Part 2300 reached 1401/1649 normalized functions. Whole files remain 35/48 and 65/65 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2300-nested-state-fallback/README.md).

Part 2299 reached 1400/1649 normalized functions. Whole files remain 35/48 and 22/22 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2299-recursive-record-visitors/README.md).

Part 2298 reached 1398/1649 normalized functions. Whole files remain 35/48 and 23/23 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2298-record-map-lifetimes/README.md).

Part 2297 reached 1396/1649 normalized functions. Whole files remain 35/48 and 30/30 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2297-fold-remainder/README.md).

Part 2296 reached 1395/1649 normalized functions. Whole files remain 35/48 and 16/16 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2296-map-fold-edges/README.md).

Part 2295 reached 1393/1649 normalized functions. Whole files remain 35/48 and 98/98 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2295-record-products/README.md).

Part 2294 reached 1391/1649 normalized functions. Whole files remain 35/48 and 75/75 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2294-take-edges/README.md).

Part 2293 removed 5 extra local functions. Normalized functions reached 1388/1649. Whole files remain 35/48 and 16/16 controls. Part 2292 measured 837/850 separately. [Validation](validation/part-2293-release-inlining/README.md).

Part 2292 reached 1387/1649 normalized functions. Whole files reached 35/48 plus 802/802 controls, 837/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2292-joined-projections/README.md).

Part 2291 reached 1385/1649 normalized functions. Whole files remain 34/48 and 341/341 controls. Part 2286 measured 836/850 separately. [Validation](validation/part-2291-callback-tables/README.md).

Part 2290 reached 1383/1649 normalized functions. Whole files remain 34/48 and 289/289 controls. Part 2286 measured 836/850 separately. [Validation](validation/part-2290-tagged-streams/README.md).

Part 2289 reached 1380/1649 normalized functions. Whole files remain 34/48 and 543/543 controls. Part 2286 measured 836/850 separately. [Validation](validation/part-2289-retained-call-arguments/README.md).

Part 2288 reached 1376/1649 normalized functions. Whole files remain 34/48 and 260/260 controls. Part 2286 measured 836/850 separately. [Validation](validation/part-2288-nested-character-scans/README.md).

Part 2287 reached 1374/1649 normalized functions. Whole files remain 34/48 and 260/260 controls. Part 2286 measured 836/850 separately. [Validation](validation/part-2287-guarded-character-scans/README.md).

Part 2286 reached 1371/1649 normalized functions. Whole files reached 34/48 plus 802/802 controls, 836/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2286-state-dispatch/README.md).

Part 2285 reached 1369/1649 normalized functions. Whole files remain 33/48 and 190/190 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2285-protected-record-updates/README.md).

Part 2284 reached 1368/1649 normalized functions. Whole files remain 33/48 and 429/429 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2284-guarded-replies/README.md).

Part 2283 reached 1367/1649 normalized functions. Whole files remain 33/48 and 27/27 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2283-record-exits/README.md).

Part 2282 reached 1365/1649 normalized functions. Whole files remain 33/48 and 135/135 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2282-protected-choices/README.md).

Part 2281 reached 1362/1649 normalized functions. Whole files remain 33/48 and 64/64 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2281-signal-choices/README.md).

Part 2280 reached 1358/1649 normalized functions. Whole files remain 33/48 and 342/342 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2280-monitored-return/README.md).

Part 2279 reached 1357/1649 normalized functions. Whole files remain 33/48 and 315/315 controls. Part 2278 measured 835/850 separately. [Validation](validation/part-2279-option-rows/README.md).

Part 2278 reached 1355/1649 normalized functions. Whole files reached 33/48 plus 802/802 controls, 835/850 on one compiler. Another 516 release files were outside this run. [Validation](validation/part-2278-tagged-effects/README.md).

Part 2277 reached 1353/1649 normalized functions. Whole files remain 32/48 and 195/195 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2277-counted-tails/README.md).

Part 2276 reached 1351/1649 normalized functions. Whole files remain 32/48 and 49/49 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2276-checked-carriers/README.md).

Part 2275 reached 1349/1649 normalized functions. Whole files remain 32/48 and 162/162 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2275-delayed-input-products/README.md).

Part 2274 reached 1347/1649 normalized functions. Whole files remain 32/48 and 64/64 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2274-list-apply-alternatives/README.md).

Part 2273 reached 1345/1649 normalized functions. Whole files remain 32/48 and 378/378 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2273-captured-reductions/README.md).

Part 2272 reached 1341/1649 normalized functions. Whole files reached 32/48 and 276/276 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2272-variant-continuations/README.md).

Part 2271 reached 1340/1649 normalized functions. Whole files remain 31/48 and 49/49 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2271-receive-route-columns/README.md).

Part 2270 reached 1339/1649 normalized functions. Whole files remain 31/48 and 135/135 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2270-protected-tail-entry/README.md).

Part 2269 reached 1338/1649 normalized functions. Whole files remain 31/48 and 42/42 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2269-spawn-wait-lifetimes/README.md).

Part 2268 reached 1336/1649 normalized functions. Whole files remain 31/48 and 110/110 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2268-record-use-order/README.md).

Part 2267 reached 1334/1649 normalized functions. Whole files remain 31/48 and 57/57 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2267-nested-variant-rows/README.md).

Part 2266 reached 1331/1649 normalized functions. Whole files remain 31/48 and 138/138 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2266-guarded-effect-joins/README.md).

Part 2265 reached 1330/1649 normalized functions. Whole files remain 31/48 and 55/55 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2265-receive-columns/README.md).

Part 2264 reached 1329/1649 normalized functions. Whole files remain 31/48 and 228/228 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2264-projected-pair-exits/README.md).

Part 2263 reached 1328/1649 normalized functions. Whole files remain 31/48 and 310/310 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2263-list-column-lifetimes/README.md).

Part 2262 reached 1325/1649 normalized functions. Whole files remain 31/48 and 76/76 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2262-shared-record-continuations/README.md).

Part 2261 reached 1323/1649 normalized functions. Whole files remain 31/48 and 80/80 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2261-tagged-field-updates/README.md).

Part 2260 reached 1321/1649 normalized functions. Whole files remain 31/48 and 50/50 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2260-retained-tuple-roots/README.md).

Part 2259 reached 1319/1649 normalized functions. Whole files remain 31/48 and 7/7 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2259-saved-constructor-inputs/README.md).

Part 2258 reached 1318/1649 normalized functions. Whole files remain 31/48 and 250/250 controls. Part 2257 measured 833/850 separately. [Validation](validation/part-2258-terminal-lookups/README.md).

Part 2257 measured 833/850 whole files, including 31/48 candidates and 802/802 controls. New match xmerl_eventp. Normalized functions 1315/1649. 516 files outside this run. [Validation](validation/part-2257-offset-scans/README.md).

Part 2256 reached 1311/1649 normalized functions. Whole files remain 30/48 and 309/309 controls. Part 2253 measured 832/850 independently. [Validation](validation/part-2256-callback-options/README.md).

Part 2255 reached 1309/1649 normalized functions. Whole files remain 30/48 and 296/296 controls. Part 2253 measured 832/850 independently. [Validation](validation/part-2255-continuation-rows/README.md).

Part 2254 reached 1304/1649 normalized functions. Whole files remain 30/48 and 359/359 controls. Part 2253 measured 832/850 independently. [Validation](validation/part-2254-guarded-streams/README.md).

Part 2253 measured 832/850 whole files, including 30/48 candidates and 802/802 controls. New match diameter_sync. Normalized functions 1297/1649. 516 files outside this run. [Validation](validation/part-2253-correlated-dispatch/README.md).

Part 2252 reached 1290/1649 normalized functions. Whole files remain 29/48 and 271/271 controls. Part 2249 measured 831/850 independently. [Validation](validation/part-2252-counted-transfers/README.md).

Part 2251 reached 1286/1649 normalized functions. Whole files remain 29/48 and 324/324 controls. Part 2249 measured 831/850 independently. [Validation](validation/part-2251-deferred-transfers/README.md).

Part 2250 reached 1280/1649 normalized functions. Whole files remain 29/48 and 601/601 controls. Part 2249 measured 831/850 independently. [Validation](validation/part-2250-closed-result-edges/README.md).

Part 2249 reached 1269/1649 normalized functions. Whole files reached 29/48 and 802/802 controls, 831/850 overall. The other 516 remain outside this run. [Validation](validation/part-2249-binary-state-choices/README.md).

Part 2248 reached 1268/1649 normalized functions. Whole files remain 28/48 and 56/56 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2248-shared-state-writes/README.md).

Part 2247 reached 1267/1649 normalized functions. Whole files remain 28/48 and 347/347 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2247-protected-effects/README.md).

Part 2246 reached 1266/1649 normalized functions. Whole files remain 28/48 and 44/44 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2246-variant-map-transfers/README.md).

Part 2245 reached 1265/1649 normalized functions. Whole files remain 28/48 and 47/47 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2245-nested-map-transfers/README.md).

Part 2244 reached 1264/1649 normalized functions. Whole files remain 28/48 and 311/311 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2244-private-bindings/README.md).

Part 2243 reached 1264/1649 normalized functions. Whole files remain 28/48 and 28/28 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2243-shared-prefix/README.md).

Part 2242 reached 1263/1649 normalized functions. Whole files remain 28/48 and 19/19 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2242-dynamic-suffix/README.md).

Part 2241 reached 1262/1649 normalized functions. Whole files remain 28/48 and 82/82 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2241-measured-list-folds/README.md).

Part 2240 reached 1260/1649 normalized functions. Whole files remain 28/48 and 66/66 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2240-map-continuations/README.md).

Part 2239 reached 1257/1649 normalized functions. Whole files remain 28/48 and 31/31 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2239-clamped-sizes/README.md).

Part 2238 reached 1255/1649 normalized functions. Whole files remain 28/48 and 27/27 controls. Part 2237 measured 830/850 independently. [Validation](validation/part-2238-guarded-sizes/README.md).

Part 2237 reached 1253/1649 normalized functions, 28/48 whole candidates and 802/802 controls, 830/850 distinct files. Gained megaco_messenger_misc.beam. [Validation](validation/part-2237-measured-products/README.md).

Part 2236 reached 1251/1649 normalized functions, 27/48 whole candidates and 102/102 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2236-caught-list-folds/README.md).

Part 2235 reached 1250/1649 normalized functions, 27/48 whole candidates and 234/234 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2235-guarded-record-alternatives/README.md).

Part 2234 reached 1249/1649 normalized functions, 27/48 whole candidates and 140/140 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2234-forwarded-record-updates/README.md).

Part 2233 reached 1248/1649 normalized functions, 27/48 whole candidates and 219/219 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2233-numbered-list-branches/README.md).

Part 2232 reached 1247/1649 normalized functions, 27/48 whole candidates and 229/229 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2232-caught-pairs/README.md).

Part 2231 reached 1244/1649 normalized functions, 27/48 whole candidates and 199/199 controls. The separate Part 2230 comparison reached 829/850 files. [Validation](validation/part-2231-tagged-transfers/README.md).

Part 2230 reached 1242/1649 matching normalized functions, 27/48 whole candidates and 341/341 selected controls. [Validation](validation/part-2230-record-carriers/README.md).

Part 2229 reached 1239/1649 matching normalized functions, 27/48 whole candidates and 51/51 controls. [Validation](validation/part-2229-outgoing-tuples/README.md).

Part 2228 reached 1235/1649 matching normalized functions, 27/48 whole candidates and 46/46 selected controls. [Validation](validation/part-2228-live-entry-copies/README.md).

Part 2227 added diameter_reg.beam. 1233/1649 matching normalized functions, 27/48 whole candidates and 159/159 selected controls. [Validation](validation/part-2227-partitioned-replies/README.md).

Part 2226 reached 1232/1649 matching normalized functions, 26/48 whole candidates and 101/101 selected controls. [Validation](validation/part-2226-protected-record-folds/README.md).

Part 2225 reached 1231/1649 matching normalized functions, 26/48 whole candidates and 251/251 selected controls. [Validation](validation/part-2225-projected-callbacks/README.md).

Part 2224 reached 1230/1649 matching normalized functions, 26/48 whole candidates and 75/75 selected controls. [Validation](validation/part-2224-cons-send-inputs/README.md).

Part 2223 reached 1229/1649 matching normalized functions, 26/48 whole candidates and 85/85 selected controls. [Validation](validation/part-2223-comparison-effects/README.md).

Part 2222 raises normalized function matches to 1228/1649. Whole files remain at 26/48 with 40/40 selected controls. [Validation](validation/part-2222-record-transfers/README.md).

Part 2221 raises normalized function matches to 1227/1649. Whole files remain at 26/48 with 4/4 selected controls. [Validation](validation/part-2221-short-lived-call-results/README.md).

Part 2220 raises normalized function matches to 1222/1649. Whole files remain at 26/48 with 123/123 selected controls. [Validation](validation/part-2220-captured-pair-facts/README.md).

Part 2219 raises normalized function matches to 1221/1649. Whole files remain at 26/48 with 242/242 selected controls. [Validation](validation/part-2219-stack-call-scheduling/README.md).

Part 2218 raises normalized function matches to 1217/1649. Whole files remain at 26/48 with 37/37 selected controls. [Validation](validation/part-2218-record-map-folds/README.md).

Part 2217 raises normalized function matches to 1215/1649. Whole files remain at 26/48 with 32/32 selected controls. [Validation](validation/part-2217-record-fold-branches/README.md).

Part 2216 raises normalized function matches to 1213/1649. Whole files remain at 26/48 with 802/802 selected controls. [Validation](validation/part-2216-tail-copy-cycles/README.md).

Part 2215 raises normalized function matches to 1208/1649. Whole files remain at 26/48 with 49/49 selected controls. [Validation](validation/part-2215-captured-filter-frames/README.md).

Part 2214 raises normalized function matches to 1205/1649. Whole files remain at 26/48 with 49/49 selected controls. [Validation](validation/part-2214-nested-map-generators/README.md).

Part 2213 raises normalized function matches to 1199/1649. Whole files remain at 26/48 with 164/164 selected controls. [Validation](validation/part-2213-entry-closure-arguments/README.md).

Part 2212 raises normalized function matches to 1197/1649. Whole files remain at 26/48 with 202/202 selected controls. [Validation](validation/part-2212-last-stack-argument/README.md).

Part 2211 raises normalized function matches to 1194/1649. Whole files rise to 26/48 with 802/802 controls. [Validation](validation/part-2211-pair-case-continuations/README.md).

Part 2210 raises normalized function matches to 1189/1649. Whole files remain at 25/48 and 287/287 controls. [Validation](validation/part-2210-private-state-scans/README.md).

Part 2209 raises normalized function matches to 1185/1649. Whole files remain at 25/48 and 287/287 controls. [Validation](validation/part-2209-projected-tail-calls/README.md).

Part 2208 raises normalized function matches to 1180/1649. Whole files remain at 25/48 and 287/287 controls. [Validation](validation/part-2208-ordered-scan-guards/README.md).

Part 2207 matches 827 of 856 whole files. Normalized function matches rose by 11 on 48 candidates and 14 on six additional modules. [Validation](validation/part-2207-masked-input-ranges/README.md).

Part 2206 adds diameter_types. Whole files match on 25/48 candidates and 287/287 controls. Normalized reference functions match on 1163/1649. [Validation](validation/part-2206-dynamic-segments/README.md).

Part 2205 raises normalized function matches to 1158/1649. Whole files remain at 24/48 and 287/287 controls. [Validation](validation/part-2205-closed-scalar-domains/README.md).

Part 2204 raises normalized function matches to 1147/1649. Whole files remain at 24/48 with 287/287 controls after the correction. [Validation](validation/part-2204-fixed-codec-positions/README.md).

Part 2203 raises normalized function matches to 1136/1649. Whole files reached 24/48 and 286/286 controls. [Validation](validation/part-2203-checked-product-dispatch/README.md).

Part 2202 raises normalized function matches to 1124/1649. Whole files remain at 23/48 and 286/286 controls. [Validation](validation/part-2202-guarded-type-proofs/README.md).

Part 2201 adds edoc_doclet, bringing the same candidates to 23/48. All 286 selected controls remain identical. A further 1,032 paths are outside this run. [Validation](validation/part-2201-checked-list-producers/README.md).

Part 2200 adds megaco_udp and restores asn1rt_nif. The current build matches 824/851 whole files. Another 515 paths are outside this run. [Validation](validation/part-2200-record-guard-forwarding/README.md).

Part 2199 adds ssh_fsm_userauth_server. The same build matches 306 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2199-protected-callback-selection/README.md).

Part 2198 adds dbg_wx_break_win. The same build matches 305 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2198-selected-call-lifetimes/README.md).

Part 2197 adds group_history. The same build matches 304 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2197-guarded-effect-ranges/README.md).

Part 2196 adds slave. The same build matches 303 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2196-list-entry-lifetimes/README.md).

Part 2195 adds ct_slave. The same build matches 302 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2195-filtered-call-frames/README.md).

Part 2194 adds dialyzer_plt. The same build matches 301 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2194-checked-list-producers/README.md).

Part 2193 adds ssh_system_sup. The same build matches 300 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2193-protected-receive-edges/README.md).

Part 2192 adds proplists. The same build matches 299 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2192-keyed-list-guards/README.md).

Part 2191 adds rec_env. The same build matches 298 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2191-cons-arity-dispatch/README.md).

Part 2190 matches 297 of 345 Windows files with no file changes and 23 more matching functions. Another 1,021 paths remain outside the sample. [Validation](validation/part-2190-residual-closure-names/README.md).

Part 2189 matches 297 of 345 Windows files with no file changes and 22 more matching functions. Another 1,021 paths remain outside the sample. [Validation](validation/part-2189-protected-entry-values/README.md).

Part 2188 adds application. The same build matches 297 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2188-guarded-application-calls/README.md).

Part 2187 adds snmp_generic_mnesia. The same build matches 342 of 379 checked Windows images with no loss. Another 987 paths remain outside the sample. [Validation](validation/part-2187-checked-pair-projections/README.md).

Part 2186 improves partial call setup and atom predicates in the direct emitter. The same build matches 812 of 858 checked Windows images with no loss. Another 508 paths remain outside the sample. [Validation](validation/part-2186-independent-call-inputs/README.md).

Part 2185 improves exact predicates in the direct emitter. The same build matches 295 of 341 checked Windows images with no loss. Another 1,025 paths remain outside the sample. [Validation](validation/part-2185-redundant-branches/README.md).

Part 2184 adds http_transport. The same build matches 295 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2184-tagged-call-columns/README.md).

Part 2183 adds httpd. The same build matches 294 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2183-guarded-service-calls/README.md).

Part 2182 adds zstd. The same build matches 293 of 333 checked Windows images with no loss. Another 1,033 paths remain outside the sample. [Validation](validation/part-2182-stateful-callbacks/README.md).

Part 2181 adds wx. The same build matches 521 of 562 checked Windows images with no loss. Another 804 paths remain outside the sample. [Validation](validation/part-2181-checked-continuations/README.md).

Part 2180 adds zlib. The same build matches 296 of 338 checked Windows images with no loss. Another 1,028 paths remain outside the sample. [Validation](validation/part-2180-cleanup-intervals/README.md).

Part 2179 adds snmp_ex2_manager. The same build matches 262 of 305 checked Windows images with no loss. Another 1,061 paths remain outside the sample. [Validation](validation/part-2179-guarded-arguments/README.md).

Part 2178 adds snmp_ex2_simple_standard_test and retains all earlier matches. The same build matches 806 of 850 checked Windows images. 516 more remain outside the sample. [Validation](validation/part-2178-record-closures/README.md).

Part 2177 adds ssh_agent and retains all earlier matches. The same build matches 805 of 850 checked Windows images. 516 more remain outside the sample. [Validation](validation/part-2177-length-fields/README.md).

Part 2176 adds whole-file matches for error_logger, heart. The final sample has 2 equal and 46 different. The preceding build retained 802 controls. [Validation](validation/part-2176-map-mailbox/README.md).

Part 2175 adds 3 whole-file matches across the Megaco binary transformers and retains 799 controls. All 802 checked Windows paths match. [Validation](validation/part-2175-record-transformations/README.md).

Part 2174 adds 3 whole-file matches across the Megaco BER codecs and retains 796 controls. All 799 checked Windows paths match. [Validation](validation/part-2174-ber-record-columns/README.md).

Part 2173 adds 3 whole-file matches across the Megaco binary name resolvers and retains 793 controls. All 796 checked Windows paths match. [Validation](validation/part-2173-typed-literal-cases/README.md).

Part 2172 adds 12 Windows OTP whole-file matches and retains 781 controls. All 793 checked Windows paths match. [Validation](validation/part-2172-forwarded-columns/README.md).

Part 2171 adds 3 whole-file matches across the Megaco text parsers and retains 778 controls. All 781 checked Windows paths match. [Validation](validation/part-2171-column-guards/README.md).

Part 2170 adds 5 whole-file matches and retains 773 controls. On 783 checked Windows paths, 778 match and 5 differ. [Validation](validation/part-2170-inline-reductions/README.md).

Part 2169 adds 4 whole-file matches and retains 769 controls. On 783 checked Windows paths, 773 match and 10 differ. [Validation](validation/part-2169-parser-stacks/README.md).

Part 2168 adds 2 whole-file matches and retains 767 controls. On 797 checked Windows paths, 769 match and 28 differ. [Validation](validation/part-2168-partition-folds/README.md).

Part 2167 adds 4 whole-file matches and retains 763 controls. On 797 checked Windows paths, 767 match and 30 differ. [Validation](validation/part-2167-state-columns/README.md).

Part 2166 adds 3 whole-file matches and retains 760 controls. On 793 checked Windows paths, 763 match and 30 differ. [Validation](validation/part-2166-ber-cursors/README.md).

Part 2165 adds 7 whole-file matches and retains 753 controls. On 790 checked Windows paths, 760 match and 30 differ. [Validation](validation/part-2165-guard-prefixes/README.md).

Part 2164 adds 6 whole-file matches and retains 747 controls. On 783 checked Windows paths, 753 match and 30 differ. [Validation](validation/part-2164-terminal-projections/README.md).

Part 2163 adds 4 whole-file matches and retains 743 controls. On 777 checked Windows paths, 747 match and 30 differ. [Validation](validation/part-2163-overload-guards/README.md).

Part 2162 adds 4 whole-file matches and retains 739 controls. On 773 checked Windows paths, 743 match and 30 differ. [Validation](validation/part-2162-singleton-columns/README.md).

Part 2161 adds 3 whole-file matches and retains 736 controls. On 769 checked Windows paths, 739 match and 30 differ. [Validation](validation/part-2161-guarded-scans/README.md).

Part 2160 adds 6 whole-file matches and retains 730 controls. On 769 checked Windows paths, 736 match and 33 differ. [Validation](validation/part-2160-projected-lists/README.md).

Part 2159 adds 3 whole-file matches and retains 192 controls. On 231 checked Windows paths, 195 match and 36 differ. The separate 538-path comparison adds 535 equal and 3 different, bringing the total to 730/769. [Validation](validation/part-2159-checked-servers/README.md).

Part 2158 adds 2 whole-file matches and retains 190 controls. On 231 checked Windows paths, 192 match and 39 differ. [Validation](validation/part-2158-paired-scanners/README.md).

Part 2157 adds 3 whole-file matches and retains 187 controls. On 231 checked Windows paths, 190 match and 41 differ. [Validation](validation/part-2157-guarded-map-folds/README.md).

Part 2156 adds 3 whole-file matches and retains 184 controls. On 231 checked Windows paths, 187 match and 44 differ. [Validation](validation/part-2156-map-continuations/README.md).

Part 2155 adds 4 whole-file matches and retains 180 controls. On 231 checked Windows paths, 184 match and 47 differ. [Validation](validation/part-2155-guarded-projections/README.md).

Part 2154 adds 4 whole-file matches and retains 176 controls. On 231 checked Windows paths, 180 match and 51 differ. [Validation](validation/part-2154-closure-generators/README.md).

Part 2153 adds 6 whole-file matches and retains 170 controls. On 231 checked Windows paths, 176 match and 55 differ. [Validation](validation/part-2153-record-matrices/README.md).

Part 2152 adds 7 whole-file matches and retains 163 controls. On 231 checked Windows paths, 170 match and 61 differ. [Validation](validation/part-2152-ordered-projections/README.md).

Part 2151 adds 8 whole-file matches and retains 155 controls. On 231 checked Windows paths, 163 match and 68 differ. [Validation](validation/part-2151-checked-dispatch/README.md).

Part 2150 adds eight whole-file matches and retains 147 controls. On 231 checked Windows paths, 155 match and 76 differ. [Validation](validation/part-2150-checked-receivers/README.md).

Part 2149 adds 12 matches from the 96-path sample and retains 135 controls. Of 231 checked Windows paths, 147 match and 84 differ. [Validation](validation/part-2149-prefix-guards/README.md).

Part 2148 confirms all 135 selected Windows files, including all 72 from the second scout and 127 retained controls. A separate exploratory comparison found 96 further differences. [Validation](validation/part-2148-callback-streams/README.md).

Part 2147 confirms 7 additional whole-file matches across 15 selected Windows paths. All 120 earlier controls remain equal. The combined sample is 127/135. [Validation](validation/part-2147-closure-rows/README.md).

Part 2146 confirms 7 additional whole-file matches across 22 selected Windows paths. All 113 earlier controls remain equal. The combined sample is 120/135. [Validation](validation/part-2146-guarded-cursors/README.md).

Part 2145 confirms 7 additional whole-file matches across 29 selected Windows paths. All 106 earlier controls remain equal. The combined sample is 113/135. [Validation](validation/part-2145-protected-inputs/README.md).

Part 2144 confirms 8 additional whole-file matches across 37 selected Windows paths. All 98 earlier controls remain equal. The combined sample is 106/135. [Validation](validation/part-2144-protected-folds/README.md).

Part 2143 confirms 10 additional whole-file matches across 47 selected Windows paths. All 88 earlier controls remain equal. The combined sample is 98/135. [Validation](validation/part-2143-predicate-closures/README.md).

Part 2142 confirms 12 additional whole-file matches across 59 selected Windows paths. All 76 earlier controls remain equal. The combined sample is 88/135. [Validation](validation/part-2142-guard-branches/README.md).

Part 2141 confirms 13 new whole-file matches on 72 selected Windows paths. All 63 earlier controls still match. The combined sample is 76/135. [Validation](validation/part-2141-core-guards/README.md).

Part 2140 completes the 48-path Windows scout with all 15 other controls intact. A separate sample of 72 additional paths found 72 differences. The combined 135 paths cover part of the release. [Validation](validation/part-2140-list-cursors/README.md).

Part 2139 brings the 48-path Windows scout to 43 complete matches. All 15 separate controls agree. The direct corpus count remains open. [Validation](validation/part-2139-typed-loops/README.md).

Part 2138 adds ten Windows files across compiler, EUnit, kernel, XML, HTTP and EDoc. 32 of 48 selected files and all 15 separate controls agree. [Validation](validation/part-2138-tuple-matrix/README.md).

Part 2137 adds seven complete Windows matches in callback, generator and file access paths. 22 of 48 selected files and all 15 separate controls agree. [Validation](validation/part-2137-captured-callbacks/README.md).

Part 2136 adds ftp_response, megaco_timer, erl_distribution and mnesia_late_loader. Fifteen of 48 selected Windows files and all 15 separate controls agree. [Validation](validation/part-2136-byte-matrix/README.md).

Part 2135 adds rb_format_supp and xmerl_otpsgml. Eleven of 48 selected Windows files and all 15 separate controls agree. [Validation](validation/part-2135-nested-selection/README.md).

Part 2134 adds random and dbg_debugged. Nine of the 48 selected Windows files and all 15 separate controls agree. [Validation](validation/part-2134-numeric-state/README.md).

Part 2133 adds tls_bloom_filter. Seven of the 48 selected Windows files and all fifteen separate controls agree. [Validation](validation/part-2133-binary-ranges/README.md).

Part 2132 adds ct_hooks_lock and httpd_logger. Six of the 48 selected Windows files now match and the previous fifteen controls are unchanged. [Validation](validation/part-2132-record-projections/README.md).

Part 2131 brings the small Windows selection to 4/48 whole-file matches. All previous controls remain equal. Targeted rechecks closed both local test failures. [Validation](validation/part-2131-closed-callbacks/README.md).

Two additional whole Windows files match in the 48-file selection. The previous twelve and three controls remain equal. All 298 focused tests passed. [Validation](validation/part-2130-projection-lifetimes/README.md).

Part 2129 confirms 12/12 whole BEAM files, 12/12 native comparisons and 10,718/10,718 local tests. The remaining validation steps passed after correcting Python selection. [Validation](validation/part-2129-connected-windows-gate/README.md).

Part 2128 matched all twelve requested Windows BEAM files byte for byte and retained all three independent controls. [Validation](validation/part-2128-source-range-folds/README.md).

Part 2127 reached 11/12 whole files with httpd_script_env and retained three controls. [Validation](validation/part-2127-checked-header-folds/README.md).

Part 2126 reached 10/12 whole files with diameter_etcp and retained three controls. [Validation](validation/part-2126-message-dispatch/README.md).

Part 2125 reached 9/12 whole files with os_mon and retained all three controls. [Validation](validation/part-2125-guarded-service-calls/README.md).

Part 2124 reached 8/12 whole files with net_adm and retained all three controls. [Validation](validation/part-2124-local-result-domains/README.md).

Part 2123 reached 7/12 exact Windows release images. All 17 snmp_app entries and 5,548 bytes agree. [Validation](validation/part-2123-closed-list-domains/README.md).

Part 2122 reached 6/12 exact Windows release images. All 20 scheduler entries and 9,424 bytes agree. [Validation](validation/part-2122-utilization-joins/README.md).

Part 2121 reached 5/12 exact Windows release images. All 17 log_mf_h entries and 8,592 bytes agree. [Validation](validation/part-2121-checked-call-results/README.md).

Part 2120 confirms 4/12 complete BEAM files, including xmerl_sax_old_dom. Eight still differ. [Validation](validation/part-2120-delayed-record-fields/README.md).

Part 2119 matches asn1ct_func, cprof and eunit byte for byte. Nine of the twelve files still differ. [Validation](validation/part-2119-shared-tuple-branches/README.md).

Part 2118 verifies five more functions in asn1ct_func, reaching 194/266 normalized matches and 2/12 whole files. [Validation](validation/part-2118-short-lived-operands/README.md).

Part 2117 matches cprof and eunit byte for byte in the twelve-file cohort. The other ten differ. All three controls match. [Validation](validation/part-2117-recursive-call-lifetimes/README.md).

Part 2116 reaches 185 of 266 matching normalized function listings. One of twelve release files and the three separate controls match byte for byte. [Validation](validation/part-2116-mapped-field-proofs/README.md).

Part 2115 brings two cprof helper listings into agreement. The total is 183 of 266 normalized functions and one of twelve whole files. [Validation](validation/part-2115-cons-element-proofs/README.md).

Part 2114 restores four missing cprof helpers and reduces the analyse/2 frame to three slots. Normalized matches stand at 181 of 266 functions. EUnit remains the sole complete match among twelve. [Validation](validation/part-2114-sibling-generators/README.md).

Part 2113 moves two net_adm list projections into their frames. One of twelve release files matches. [Validation](validation/part-2113-aliased-entry-lists/README.md).

Part 2112 removes the three-slot frame from a checked httpd_script_env tail call. One of twelve release files matches. [Validation](validation/part-2112-projected-tail-frames/README.md).

Part 2111 matches the normalized instructions of asn1ct_func call_gen/4 with one stack slot. EUnit remains the sole whole-file match among twelve. [Validation](validation/part-2111-safe-list-heads/README.md).

Part 2110 matches the normalized instructions of snmp_app get_env/0 and cprof analyse/1. The twelve-image comparison remains at one Equal. [Validation](validation/part-2110-closure-argument-lifetimes/README.md).

Part 2109 removes dead spill slots from owned heap frames and transient sends. Two release files changed and the twelve-file sample remains at one Equal. [Validation](validation/part-2109-owned-heap-trim/README.md).

Part 2108 matches the complete xmerl Type chunk by carrying a local atom return through tuple projection to a register comparison. The twelve-file sample remains at one Equal. [Validation](validation/part-2108-atom-through-projection/README.md).

Part 2107 lowers a keyfind result case before the joined continuation in xmerl build_dom/2. The same twelve-file sample remains at one Equal. [Validation](validation/part-2107-keyfind-continuation/README.md).

Part 2106 matches normalized log_mf_h inc/2 instructions and removes four bytes from its generated image. The same twelve-file sample remains at one Equal. [Validation](validation/part-2106-guarded-arithmetic-return/README.md).

Part 2105 removes the stack spill for computed delay-only receive timeouts. The same twelve-file sample remains at one Equal. [Validation](validation/part-2105-delay-timeout-register/README.md).

Part 2104 places the integer guards before allocation in scheduler utilization/1 and separates both calling arms. The same twelve-file sample remains at one Equal. [Validation](validation/part-2104-disjoint-guard-chain/README.md).

Part 2103 matches the normalized scheduler sched_tag/1 comparisons by deriving numeric operands on the success edge of arithmetic. The same twelve-file sample remains at one Equal. [Validation](validation/part-2103-numeric-guard-dominance/README.md).

Part 2102 matches the normalized scheduler percent/1 code using closed local float input facts. The same twelve-file sample remains at one Equal. [Validation](validation/part-2102-closed-float-input/README.md).

Part 2101 matches the normalized scheduler sample callback and preserves its observed row classes. The twelve-file sample remains at one Equal. [Validation](validation/part-2101-retained-callback-field/README.md).

Part 2100 matches the normalized scheduler accumulator and eliminates its five-slot frame. The twelve-file sample remains at one Equal. [Validation](validation/part-2100-checked-tuple-leaf/README.md).

Part 2099 matches the normalized scheduler zip helper and reduces its frame to four slots. The twelve-file sample remains at one Equal. [Validation](validation/part-2099-zipped-row-frame/README.md).

Part 2098 matches the normalized scheduler safe_div/2 and remove_io/1 bodies. The twelve-file sample remains at one Equal. [Validation](validation/part-2098-frameless-division-closure/README.md).

Part 2097 emits the scheduler zip helper in OTP order and matches the atom and import chunks. The twelve-file sample remains at one Equal. [Validation](validation/part-2097-tuple-list-zip/README.md).

Part 2096 emits the missing asn1ct_func generator helper and matches LocT. The twelve-file sample remains at one Equal. [Validation](validation/part-2096-discarded-tuple-effects/README.md).

Part 2095 retains the matched singleton and reduces the host_file/0 frame to one Y slot. EUnit remains the sole Equal file in the twelve-image sample. [Validation](validation/part-2095-matched-list-case-frame/README.md).

Part 2094 keeps the checked record in one Y slot through the namespace end call in build_dom/2. EUnit remains Equal and Xmerl remains Different. [Validation](validation/part-2094-direct-checked-record-call/README.md).

Part 2092 matches the normalized parse_attributes/6 body with a retained tuple and a trimmed recursive frame. The remaining xmerl_sax_old_dom instruction mismatch is build_dom/2. [Validation](validation/part-2092-direct-deferred-tuple-accumulator/README.md).

Part 2091 matches the whole Windows OTP 29.1.1 eunit.beam file through the direct compiler. The post-try and retained-list layouts also restore the dependent closure digest. [Validation](validation/part-2091-direct-eunit-release/README.md).

Part 2090 shares same-arity tagged receive dispatch and trims the terminating branch. The normalized eunit:event_logger_loop/2 body agrees with pinned OTP. The same twelve release images remain Different. [Validation](validation/part-2090-direct-shared-tagged-receive/README.md).

Part 2089 emits one-slot branch-owned frames for guarded list recursion. The normalized eunit:start_listeners/1 body matches pinned OTP. [Validation](validation/part-2089-direct-guarded-cons-recursion/README.md).

Part 2088 restores six previously failing Windows compiler checks and the exact installed inet_epmd_tls_socket image. The twelve-file release selection remains 0 Equal, 12 Different. The read_index_file/1 body retains its pinned two-slot and trim layout. [Validation](validation/part-2088-direct-frame-regressions/README.md).

Part 2087 matches the complete normalized eunit:event_logger/1 body and the submit/3 tail argument order. The same twelve direct files remain Different and three controls remain Equal. Six inherited Windows Runtime Platform failures reproduce locally. [Validation](validation/part-2087-direct-checked-receive-call/README.md).

Part 2086 matches the normalized eunit cast and listener-wait functions. The checked cons frame retains the required operands and a fresh monitor marker. The twelve direct files remain Different and three controls remain Equal. [Validation](validation/part-2086-direct-checked-cons-effects/README.md).

Part 2085 emits consecutive receive success paths before the retry and wait blocks. The complete normalized eunit:test_run/2 body matches OTP. The same twelve direct files remain Different and the three controls remain Equal. [Validation](validation/part-2085-direct-ordered-receives/README.md).

Part 2084 shares tuple checks after a call, reproducing the complete normalized eunit:test/3 body. The twelve direct files remain Different and three controls remain Equal. [Validation](validation/part-2084-direct-tagged-call-cases/README.md).

Part 2083 reuses the checked tagged tuple in log_mf_h:handle_info/2 and emits the cons arm first in xmerl_sax_old_dom:parse_attributes/6. The twelve direct files remain Different and three controls remain Equal. [Validation](validation/part-2083-direct-constructor-order/README.md).

Part 2082 reproduces the complete normalized log_mf_h:read_index_file/1 body with a two-slot frame and a one-slot trim. The same direct cohort retains 12 Different and all three controls remain Equal. [Validation](validation/part-2082-closed-catch-list-joins/README.md).

Part 2081 recomputes live Y values across guard, join and handler edges. Eight release functions now use one fewer slot. The 12 measured direct files remain Different and the three controls remain Equal. [Validation](validation/part-2081-complex-branch-frames/README.md).

Part 2080 preserves a dense X prefix in nested checked call leaves with skipped fields. The 12 direct and three control images reproduce Part 2079 bytes. Eight focused tests pass on the final emitter. [Validation](validation/part-2080-dense-branch-projections/README.md).

Part 2079 places the shared frame and allocates multi-range Y homes for nested checked call decisions. The complete normalized collect_host_nodes/2 now agrees with OTP. The same 12 direct images remain Different and the three exact controls remain Equal. [Validation](validation/part-2079-direct-branch-frames/README.md).

Part 2078 applies shared branch-owned frame placement and Y-slot allocation in the direct compiler. The checked XML name conversion now matches the complete normalized OTP function. The 12 direct files retain their whole-file differences and three controls remain exact. [Validation](validation/part-2078-direct-shared-tuple-frames/README.md).

Part 2077 confirms 51 exact files on the active 1,366-path acceptance and 12 exact files in a separate historical diagnostic. The historical tally reaches 202 confirmed source witnesses. [Validation](validation/part-2077-historical-source-witnesses/README.md).

Part 2076 measures a read-only binding experiment and re-ranks 12 current direct-emitter differences. Three managed source-pass controls retain exact bytes, with a 41.737-second observed wall-time reduction. [Validation](validation/part-2076-binding-cost-and-direct-frame-diagnosis/README.md).

Part 2075 verifies 47 exact Windows release images from the indexed ETS compiler. All 47 prepare in pinned ERTS. Seventeen historical direct differences gain an exact source comparison. [Validation](validation/part-2075-release-corpus-47/README.md).

Part 2074 fixes the PR 144 dispatcher rollback test. A held guest keeps admission failure within the dispatcher while the test checks storage rollback and subsequent physical drain. [Validation](validation/part-2074-pr144-dispatch-rollback/README.md).

Part 2073 preserves the exact Monitor645 source-freeze bytes on Windows checkouts. The source-admission validator keeps the reviewed raw SHA-256. [Validation](validation/part-2073-pr144-windows-source-admission/README.md).

Part 2072 repairs the source admission failures in PR 144. The unchanged local admission checks now pass. Hosted validation runs on the updated branch. [Validation](validation/part-2072-pr144-source-admission/README.md).

Part 2071 closes the connected project regression for the indexed ETS package through exact retakes. The managed catalog covers 10,718 passing cases. The native catalog passes 1,321 checks. The active uncached release snapshot has seven exact images, including erlang.beam. The historical worklist has 171 exact source witnesses and 654 pending paths. [Validation](validation/part-2071-ets-connected-regression/README.md).

Part 2070 reduces integer ETS group matching costs while preserving physical order. The pinned attribute module remains exact and its managed build takes 246.808 s against 487.766 s in the separate parent scope. Ten focused tests pass. The connected regression and new uncached whole-release comparison are next. [Validation](validation/part-2070-ets-integer-index/README.md).

Part 2069 verifies 16 newly persisted paths and native preparation, bringing the physically checked active subset to 33. Record expansion and graph observations agree. The historical worklist now has 170 verified source witnesses and 655 pending paths. [Validation](validation/part-2069-native-release-delta/README.md).

Part 2068 preserves two exact controls and their native admission in the isolated large-root observation trial. The measured scope does not justify replacing the assembly set in the active acceptance. [Validation](validation/part-2068-large-root-observation/README.md).

Part 2067 updates the canonical ranked worklist to 155 archived source matches among the 825 historical direct differences. The current acceptance snapshot contains 17 exact physical outputs, all prepared by Windows ERTS. Diameter dictionary and Merl observations agree. [Validation](validation/part-2067-updated-ranked-worklist/README.md).

Part 2066 recovers whole-file equality for qlc_pt and completes all eight string and transform comparisons. Scalar observation keeps the three exact controls and remains an experiment. The same compiler now covers the release manifest in four independent accepted lanes. [Validation](validation/part-2066-qlc-retake-and-observation-cost/README.md).

Part 2065 measures 177.012 seconds with server GC against 227.203 seconds with workstation GC on four uncached images. Both sides preserve byte equality and pinned native loading. Two isolated 555-file lanes now cover the unstarted tail of the 1,366-file acceptance while the original process continues its prefix. [Validation](validation/part-2065-corpus-gc-and-lanes/README.md).

Part 2064 saves seven new exact string and transform witnesses. All seven load in pinned Windows ERTS, and the selected string dictionary and match specification outcomes agree. The qlc_pt write failure is archived with its isolated retake in progress. Portable subtree observation was slower and remains an experiment. [Validation](validation/part-2064-string-transform-witnesses/README.md).

Part 2063 archives all 10,717 passing managed tests from the frozen compiler package, the 1,321-module Windows qualified catalog and the native package checks. The original regression stopped at the inherited async-worker flag. Exact continuation checks passed after clearing that flag and moving the remaining packaging outputs to D. Whole-file release acceptance remains in progress. [Validation](validation/part-2063-connected-regression-continuation/README.md).

Part 2062 confirms 24 exact frame-placement witnesses in 24 applications. Every image loads in pinned ERTS. Compiler graph cleanup and XPath scanning outcomes agree. The archived source gains now include 140 distinct formerly differing images. [Validation](validation/part-2062-frame-family-source-witnesses/README.md).

Part 2061 prepares abstract forms for all 1,365 release source inputs and checks the remaining assembly profile. The full uncached comparison is running with six workers. The archived direct residual map now excludes 116 verified source gains. [Validation](validation/part-2061-source-form-admission-and-residual-map/README.md).

Part 2060 confirms all 48 ranked direct differences in the uncached source-pass scope. Forty-six are newly observed exact outputs. All images prepare and load in pinned ERTS after four isolated sticky retakes. Selected binary TFTP callbacks agree. [Validation](validation/part-2060-ranked-source-residuals/README.md).

Part 2059 checks prioritization by an explicit corpus manifest. Both two-file controls retain exact image hashes, including the only assembly input. The separate 1,366-entry schedule is ready. [Validation](validation/part-2059-prioritized-corpus-manifests/README.md).

Part 2058 confirms profiles for all 1,366 release inputs and reconstructs both sides of all 25 string pool differences from saved instructions. The two-file observation reuse trial keeps exact bytes and is shelved after measurement. [Validation](validation/part-2058-corpus-profiles-and-string-schedule/README.md).

Part 2057 compiles the second-stage merl_transform through its source-built bootstrap and matches all 17,592 release bytes. Nine selected managed cases pass. The earlier generator sample adds an exact Diameter dictionary and keeps the opcode and LDAP controls. Native observations agree. [Validation](validation/part-2057-managed-parse-transform-forms/README.md).

Part 2056 tries an index for hosted pass function signatures. The two HTTP controls and three managed cases pass. The experiment is shelved after the native source binding check rejects the changed executor. A separate generated opcode image matches the release and reproduces the selected native calls. [Validation](validation/part-2056-indexed-managed-pass-functions/README.md).

Part 2055 confirms 52 more exact whole-file outputs in disjoint source-pass scopes. The bounded worker queue keeps three exact source outputs and two unchanged direct controls. Windows ERTS prepares and loads all scoped source outputs. The last complete direct comparison remains 541 of 1,366. [Validation](validation/part-2055-independent-source-pass-workers/README.md).

Part 2054 preserves source-pass literal payload bytes during container assembly. maps becomes exact, httpd_esi remains exact and thirteen native outcomes agree. Both frozen gate failures pass after updating the fixtures to the current interfaces. [Validation](validation/part-2054-source-pass-literal-framing/README.md).

Part 2053 saves completed corpus observations as individually flushed JSON Lines records. A two-file direct comparison preserves both output hashes and reproduces twelve scanner outcomes in Windows ERTS. [Validation](validation/part-2053-corpus-progress-stream/README.md).

Part 2052 emits three exact release files with the ordinary source-pass host. beam_utils and asn1ct_value gain equality after fixing their private worker binding, and httpd_esi remains exact. Eleven focused managed checks, fourteen release outcomes and the original 115-value apply comparison pass. [Validation](validation/part-2052-compiler-owned-workers/README.md).

Part 2051 verifies four full source-pass images and eighteen Windows ERTS observations. binary, erl_anno and erl_bits gain equality relative to the direct baseline, while crypto_ec_curves retains it. [Validation](validation/part-2051-source-pass-binary-scope/README.md).

Part 2050 builds the managed pass provider from 100 pinned sources. The prior binary-lint failure becomes an exact ram_file image. Both scoped files load in Windows ERTS, eight RAM file observations and three managed cases pass. [Validation](validation/part-2050-reproducible-source-pass-provider/README.md).

Part 2049 ranks the complete current direct residual scope. Frame placement patterns cover 791 modules and 14,837 function keys. Excess frame homes cover 759 modules and 7,461 function keys. The inventory names every affected module and function. [Worklist](validation/part-2049-rank-full-direct-residuals/README.md).

Part 2048 preserves linked source-pass worker exit reasons. Three focused checks pass and httpd_esi remains byte-equal with six matching Windows ERTS header outcomes. The isolated ASN.1 and inliner diagnostics record the remaining term graph and runtime issues. [Validation](validation/part-2048-source-worker-exit-reason/README.md).

Part 2047 measures 541 Equal and 825 Different across the full uncached Windows OTP 29.1.1 direct corpus at 0cdb6baec. All 825 differing images prepare in Windows ERTS. Against the archived Part 1902 full run, 129 images gain equality and none loses it. [Validation](validation/part-2047-full-direct-windows-diagnostic/README.md).

Part 2046 confirms six exact source-pass controls, including one whole-file gain for ssh_fsm_userauth_client relative to the direct emitter. All six load in Windows ERTS and the 42-call wx event agrees. [Validation](validation/part-2046-source-pass-release-controls/README.md).

Part 2045 checks the heap boundary before constructing the projected-root proof graph. The three-file direct scope preserves all prior output hashes and passes the native load and 42-call wx observations. [Validation](validation/part-2045-defer-heap-projection-proof/README.md).

Part 2044 enables the Core inliner's managed ETS backend. Its permanent counter fixture passes and httpd_esi remains exact. The recovered Part 2039 project gate passes all 10,716 managed cases and the completed catalog, native and package checks. [Validation](validation/part-2044-inline-ets-provider/README.md).

Part 2043 compiles xref_scanner and httpd_esi directly from profiled Erlang source with the managed pass provider. Both whole images and eighteen Windows ERTS observations agree. The direct control retains 57 Equal out of 78. [Validation](validation/part-2043-direct-release-source-passes/README.md).

Part 2042 shares BEAM image assembly. The direct emitter preserves all 78 compared outputs, with 57 Equal. The C# source-pass experiment reproduces the complete xref_scanner and httpd_esi images and their selected Windows ERTS observations. [Validation](validation/part-2042-source-pass-image-assembly/README.md).

Part 2041 matches checked tuple projection registers and the allocation live prefix in xref_scanner. The 78-file scope stays at 57 Equal and 21 Different. Windows ERTS agrees on twelve scanner inputs. [Validation](validation/part-2041-shared-arity-registers/README.md).

Part 2040 restores all 18,596 bytes of ex_frame_utils.beam and preserves the 56 prior equal images in its 78-file sample. Windows ERTS loads the six changed images and the command-event trace agrees on 42 wx calls. [Validation](validation/part-2040-call-frame-trim-cuts/README.md).

Part 2039 restores all 3,536 bytes of httpd_esi.beam by preserving the existing checked-pair loop after alias analysis. The 78-file sample reaches 56 Equal and 22 Different. The generated release image agrees on six Windows ERTS header observations. [Validation](validation/part-2039-checked-pair-string-loop/README.md).

Part 2038 tracks proven native result types across exact comparisons. The 157-file scope retains 57 Equal and 100 Different, with three normalized instruction gains. The frozen Part 2033 regression stops at 10,714/10,716. Isolated retakes verify the Kernel timeout and the corrected compiler fixture. [Validation](validation/part-2038-builtin-comparison-types/README.md).

Part 2037 restores byte equality for all 5,624 bytes of user_sup.beam. The 70-file release sample contains 55 Equal and 15 Different. The actual generated image loads in pinned ERTS and agrees on delayed registration and message relay. [Validation](validation/part-2037-effect-branch-capture-order/README.md).

Part 2036 separates a checked call result from the value preserved on a retry arm. In the uncached 70-file scope, 54 files remain Equal and 16 Different. The complete wait_for_user_p/1 disassembly matches and delayed registration succeeds in Windows ERTS. [Validation](validation/part-2036-checked-wait-frame/README.md).

Part 2035 keeps a proved list-construction root in X and orders independent tail restores. Its 70-file scope retains 54 Equal and 16 Different. The normalized relay body matches and both changed release images match selected ERTS observations. [Validation](validation/part-2035-owned-constructor-roots/README.md).

Part 2034 applies the known Boolean domain to grouped cons tests and coalesces labels entering the same wait. Its 99-file scope retains 56 Equal and 43 Different. Two normalized bodies gain equality and the selected delayed registration succeeds in native ERTS. [Validation](validation/part-2034-boolean-and-wait-labels/README.md).

Part 2033 groups disjoint tagged cons heads and removes discarded receive literals. The 231-file release scope retains 60 Equal and 171 Different. All 32 changed images prepare and three normalized bodies gain equality. [Validation](validation/part-2033-cons-head-and-receive-results/README.md).

Part 2032 proves the atom tag for the selected arity and keeps the owned identity return with its tuple arm. user_sup:init/1 matches the full disassembly, and the Type section is byte-identical. The 70-file scope retains 54 Equal and 16 Different. [Validation](validation/part-2032-owned-tuple-case-types/README.md).

The Windows project regression on the isolated Part 2023 compiler snapshot passes all 10,716 managed tests, the configured 1,321-image catalog, native and async checks, package consumers and readiness. That snapshot and its recovered validation stages are archived. [Repository gate](validation/part-2023-checked-pair-schedule/repository-gate/README.md).

Part 2031 retains the checked tuple through its final read and uses parallel-copy cycles for outgoing arguments. user_sup:init/1 matches the OTP call setup and zero-slot frame. The 70-file scope retains 54 Equal and 16 Different. [Validation](validation/part-2031-outgoing-projection-rotation/README.md).

Part 2030 proves the closed atom arm of a terminal local-call constructor decision. The 68-file comparison retains 54 Equal and 14 Different. An independent parent run reconstructs 537 of 539 historical matches, with both differences already reproducible on the original Part 2017 compiler. [Validation](validation/part-2030-local-selector-result-domain/README.md).

Part 2029 removes an interior transient outgoing slot from its proved frame owner. The scoped frame gap narrows in three functions across two generated files. The 68-file comparison retains 54 Equal and 14 Different. [Validation](validation/part-2029-transient-slot-owners/README.md).

Part 2028 extends constructor partitioning to terminal local-call results. The generated user_sup module changes only in init/1 and matches its two native observations. The 68-file comparison retains 54 Equal and 14 Different. [Validation](validation/part-2028-local-mixed-case/README.md).

Part 2027 reuses initialized entry X values in pre-call constructors while preserving the Y copy. Five SNMP images change and all load in pinned ERTS. The uncached 68-file scope retains 54 Equal and 14 Different. [Validation](validation/part-2027-pre-call-constructor-roots/README.md).

Part 2026 restores exact dbg_wx_settings bytes by carrying case locations through physical label relocation. The same uncached 18-file scope advances to 8 Equal and 10 Different. Five headless native scenarios agree. [Validation](validation/part-2026-cold-case-locations/README.md).

Part 2025 restores the exact Windows dbg_wx_break image through shared closure argument scheduling and owned branch trimming. The uncached 18-file comparison has 7 Equal and 11 Different with no lost match. [Validation](validation/part-2025-owned-call-frames/README.md).

Part 2024 delays one checked field when the source tuple already needs a stack home or the intervening calls meet the pinned recursion heuristic. The synthetic instruction and runtime checks pass. All 40 selected release output hashes are unchanged. [Validation](validation/part-2024-single-checked-projection/README.md).

Part 2023 restores coordinated checked-pair scheduling. Both focused regressions pass, eight native synthetic observations agree, and all 24 scoped release output hashes are unchanged. [Validation](validation/part-2023-checked-pair-schedule/README.md).

Part 2022 preserves owned result handoff while moving dictionary-backed construction reservations. Five output hashes change and the eight-file comparison retains 3 Equal and 5 Different. Pinned ERTS accepts all five changed images. [Validation](validation/part-2022-dictionary-construction-roots/README.md).

Part 2021 restores whole-file equality for yeccscan.beam. The four-file uncached sample moves from 2 Equal to 3 Equal with one remaining difference. The actual C#-generated scanner executes the selected normal and error paths in pinned ERTS. [Validation](validation/part-2021-typed-catch-results/README.md).

Part 2020 reuses the projected frame planner for exhaustive source case arms. One synthetic function matches pinned instructions and five ERTS observations agree. The 55 selected release images retain 17 Equal and 38 Different with identical output hashes. [Validation](validation/part-2020-terminal-case-projections/README.md).

Part 2019 reuses incoming X arguments through guarded frame setup. The final 39-file sample retains 2 Equal and 37 Different. Thirty-one generated images change, all differing files prepare in ERTS, and the final eight managed checks pass. [Validation](validation/part-2019-entry-argument-roots/README.md).

Part 2018 proves contiguous X roots on all incoming edges before moving checked tuple reads across a heap reservation. The 23-file Windows comparison has 2 Equal and 21 Different. Twelve images changed and all prepare in pinned ERTS. Fifty selected managed checks pass. The complete project validator is running in an isolated worktree. [Validation](validation/part-2018-checked-heap-roots/README.md).

Part 2017 recovers all 25 compiler failures from the latest PR 143 platform run. The local selection passes all 44 cases, and five final synthetic modules match pinned ERTS on 25 observations. [Validation](validation/part-2017-pr143-platform-compiler/README.md).

Part 2016 repairs a computed maps:get/3 result lost at frame cleanup. Managed and pinned ERTS behavior checks pass. The local selected cohort retains 19 passes and 25 layout failures. [Validation](validation/part-2016-pr143-computed-key-trim/README.md).

Part 2015 preserves the original map carrier across constructor joins. The local 44-case selection passes 19 with 25 failures remaining. [Validation](validation/part-2015-pr143-map-join-registers/README.md).

Part 2014 recovers two platform cases with byte-equal tagged dynamic tails and constructor fixtures. The local 44-case cohort passes 18 and fails 26. [Validation](validation/part-2014-pr143-tagged-tail-and-singletons/README.md).

Part 2013 verifies nested Boolean call dispatch and the frameless native entry marker. The local 44-case selection passes 16 and fails 28. [Validation](validation/part-2013-pr143-boolean-and-native-entry/README.md).

Part 2012 shares common literal map keys across case clauses and recovers three more platform cases. The same local 44-case selection passes 14 and fails 30. [Validation](validation/part-2012-pr143-map-intersection/README.md).

Part 2011 integrates the local record and list tail checkpoint into PR 143. The selected 44 cases pass 11 with two recovered platform failures and all nine controls. Thirty-three platform failures remain in the local retake. [Validation](validation/part-2011-pr143-record-list-tail/README.md).

Part 2010 verifies first-use closure table order and the whole-module and installed-release controls. Focused retakes now recover 25 of the 60 published platform failures. [Validation](validation/part-2010-pr143-lambda-table-order/README.md).

Part 2009 restores byte equality for the previously matched client_server release. Focused retakes of the actual PR failures recover 24 of 60 cases. [Validation](validation/part-2009-pr143-platform-retake/README.md).

Part 2008 passes the complete registered whole-module compiler case, including 308 pinned images. The recheck of 44 previously failing cases passed 19. Eight selected release files remain Different. [Validation](validation/part-2008-pr143-compiler-fixture-check/README.md).

Part 2007 preserves the monitor freeze byte identity across Git checkout settings. The selected compiler harness passes 78 of 80. [Validation](validation/part-2007-pr143-checkout-recovery/README.md).

Part 2006 restores the passive source admissions for PR 143 and corrects several compiler and fixture failures. The 60 previously selected cases pass. The broader compiler block retains open failures. [Validation](validation/part-2006-pr143-source-admission/README.md).

Local Part 2005 restores the complete compiler and test source in Git. The full test project builds. The selected registered harness passed 58 of 60, with two compiler lowering gaps remaining. [Evidence](validation/part-2005-publication-source-closure/README.md).

Local Part 2003 groups checked cons-head tuple decisions, forwards GC BIF arguments and propagates proved literal binary operands. The 276-file Different scope gained 39 normalized function matches with none lost. The byte ledger remains 539 Equal. [Validation](validation/part-2003-local-cons-tuple-and-register-values/README.md).

Local Parts 2001 and 2002 share list decisions and terminal result construction, and pack literal bitstrings before instruction emission. The latest selected group remains 11 Different. The observed byte ledger remains 539 Equal and 827 Different. [Scoped evidence](validation/part-2002-local-fixed-list-and-bitstring-runs/README.md).

Local Part 2000 shares outgoing construction and terminal call placement. The 28-file scope changed 21 images and all prepared in OTP. The observed byte ledger remains 539 Equal and 827 Different. [Scoped evidence](validation/part-2000-local-call-arguments-and-frame-slots/README.md).

Local Part 1999 resolves source calls by emitted function identity and restores six outlined list-helper identities in three Different modules. [Scoped evidence](validation/part-1999-local-call-and-helper-identities/README.md).

Local Part 1998 verifies a shared inherited frame and normalized inequality branches. The 21-file corrected comparison adds three normalized matches and retains the observed byte-identical ledger of 539. [Scoped evidence](validation/part-1998-local-inherited-frames/README.md).

Local Part 1996 measures outgoing Y-root placement and bounded release map inlining. The latest scope remains 26 Different with zero Equal, Unsupported or SourceRejected. [Scoped evidence](validation/part-1996-local-root-schedule/README.md).

Local Part 1995 shares projected return graphs across record and guarded branches and restores selected generated helper identities. The three Different-file scopes add 8, 7 and 1 normalized body matches. The observed byte-identical ledger remains 539 of 1,366. [Scoped evidence](validation/part-1995-local-return-graphs/README.md).

Local Part 1994 retains checked return fields in X and applies the returning-call Y relocation recipe. The 86-file scope adds 23 normalized matches, including restored Common Test. The observed byte-identical ledger remains 539 of 1,366. [Scoped evidence](validation/part-1994-local-call-results/README.md).

Local Part 1993 shifts checked tuple projections to their final call and return regions. The latest scope had 0 Equal, 37 Different, 0 Unsupported and 0 SourceRejected, with two normalized gains and zero losses. [Scoped evidence](validation/part-1993-local-tuple-sinking/README.md).

Local Part 1992 restores the scoped projection regressions. The latest run had 0 Equal, 28 Different, 0 Unsupported and 0 SourceRejected on the selected files. [Scoped evidence](validation/part-1992-local-projection-liveness/README.md).

Local Part 1991 measures 18 new normalized bodies with zero losses in the 72-file projection scope. The accumulated byte-identical ledger stays at 539 of 1,366. [Scoped evidence](validation/part-1991-local-projected-frames/README.md).

The local Part 1990 checkpoint transfers shared source value planning, atom domains and frame placement. The accumulated observations are 539 Equal, 827 Different, 0 Unsupported and 0 SourceRejected. The latest 28-file comparison measured one new normalized body and zero losses. [Local evidence](validation/part-1990-local-parity/README.md).

Part 1989 passed all 10,410 managed cases and the complete linked repository gate. [Repository evidence](validation/part-1989-repository-gate/README.md).

Part 1989 records 513 Equal, 853 Different, 0 Unsupported, 0 SourceRejected. All 620 selected checks and 105 native outcomes passed. [Evidence](validation/part-1989/README.md).

Part 1988 linked source passed all 10,397 managed cases and the complete repository gate. [Repository evidence](validation/part-1988-repository-gate/README.md).

Part 1988 records 513 Equal, 853 Different, 0 Unsupported, 0 SourceRejected. All 607 selected cases and 82 native observations passed. [Evidence](validation/part-1988/README.md).

Part 1987 records 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. All 603 selected cases and 82 native observations passed. [Evidence](validation/part-1987/README.md).

Part 1986 recorded 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. All 600 focused tests and 79 selected native observations passed. [Evidence](validation/part-1986/README.md).

Frozen Part 1985 measured 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. It passed 597 compiler cases and 74 pinned native observations, and all 113 changed images prepared. [Evidence](validation/part-1985/README.md).

The integrated Part 1983 repository gate passed all 10,383 managed cases, the pinned native catalog, package consumers and command-line validation in 65 minutes 26 seconds. [Repository evidence](validation/part-1983-repository-gate/README.md).

Part 1984 measured 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. A single uncached compile supplied the focused image selection, with 595 managed and 70 native cases. [Evidence](validation/part-1984/README.md).

Part 1983 uncached corpus result is 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. Its 593 compiler cases and 66 native observations passed. [Evidence](validation/part-1983/README.md).

The Part 1982 repository gate recorded 10,374 of 10,376 passing cases. The two lifecycle fixtures were corrected and verified in the integrated Part 1983 gate. [Repository attempt](validation/part-1982-repository-failure/README.md).

Part 1982 measured 512 of 1,366 byte-exact Windows OTP images. The combined compiler and all 62 scoped native observations have exact payload identities. [Evidence](validation/part-1982/README.md).

The frozen Part 1981 compiler produced 512 of 1,366 exact Windows OTP files. Its 584 managed checks, 53 native observations and 217 physical frame controls are recorded. [Evidence](validation/part-1981/README.md).

The frozen Part 1980 compiler produced 511 of 1,366 exact Windows OTP images. The integrated Part 1978 snapshot completed the repository validation. [Evidence](validation/part-1980/README.md).

Part 1978 reports 510 of 1,366 byte-exact release files and restores all 212 previously widened frame functions. The selected validation passed 567 compiler cases. [Evidence](validation/part-1978/README.md).

Part 1977 measured 510 of 1,366 byte-exact images, with 560 selected compiler checks and 25 native observations. The actual release census found 212 frame-width regressions. [Evidence](validation/part-1977/README.md).

Part 1976 verifies 510 of 1,366 byte-exact images, retaining all 510 previous matches. 552 focused tests and the linked native checks passed. [Evidence](validation/part-1976/README.md).

Part 1965 verifies 508 of 1,366 byte-exact images, retaining all 508 previous matches. 496 focused tests and the linked native checks passed. [Evidence](validation/part-1965/README.md).

Part 1964 verifies 508 of 1,366 byte-exact images, retaining all 508 previous matches. 492 focused tests and the linked native checks passed. [Evidence](validation/part-1964/README.md).

Part 1963 verifies 508 of 1,366 byte-exact images, retaining all 508 previous matches. 488 focused tests and the linked native checks passed. [Evidence](validation/part-1963/README.md).

Part 1962 verifies 508 of 1,366 byte-exact images, retaining all 508 previous matches. 486 focused tests and the linked native checks passed. [Evidence](validation/part-1962/README.md).

Part 1961 verifies 508 of 1,366 byte-exact images, retaining all 507 previous matches. 482 focused tests and the linked native checks passed. [Evidence](validation/part-1961/README.md).

Part 1960 verifies 507 of 1,366 byte-exact images, retaining all 506 previous matches. 479 focused tests and the linked native checks passed. [Evidence](validation/part-1960/README.md).

Part 1959 verifies 506 of 1,366 byte-exact images, retaining all 506 previous matches. 474 focused tests and the linked native checks passed. [Evidence](validation/part-1959/README.md).

Part 1958 verifies 506 of 1,366 byte-exact images, retaining all 506 previous matches. 468 focused tests and the linked native checks passed. [Evidence](validation/part-1958/README.md).

Part 1957 verifies 506 of 1,366 byte-exact release images and restores both normalized regressions. All 462 selected checks passed. [Evidence](validation/part-1957/README.md).

Part 1956 provisionally reaches 506 of 1,366 byte-exact files with every previous byte-exact match retained. Two normalized regressions block compiler promotion. [Evidence](validation/part-1956/README.md).

Part 1955 reached 505 provisional byte-exact files and found two compiler errors. An additional raw regression in erl_bifs blocks promotion. [Evidence](validation/part-1955/README.md).

Part 1954 recorded 504 provisional whole-image matches and retained all 503 accepted Part 1953 matches. One normalized closure capture difference blocks promotion. [Evidence](validation/part-1954/README.md).

Part 1953 reaches 503 of 1,366 byte-exact images. All 502 prior matches remain. The 432 selected checks pass and ERTS accepts all 387 changed images. [Evidence](validation/part-1953/README.md).

Part 1952 reaches 502 of 1,366 byte-exact images. All 500 prior matches remain. The 422 selected checks pass and ERTS accepts all 298 changed images. [Evidence](validation/part-1952/README.md).

Part 1951 reaches 500 of 1,366 byte-exact images. All 498 prior matches remain. The 410 selected checks pass and ERTS accepts all 35 changed images. [Evidence](validation/part-1951/README.md).

Part 1950 reaches 498 of 1,366 byte-exact images. All 495 prior matches remain. The 404 selected checks pass and ERTS accepts all 713 changed images. [Evidence](validation/part-1950/README.md).

Part 1949 reaches 495 of 1,366 byte-exact images. All 491 prior matches remain. The 399 selected checks pass and ERTS accepts all 447 changed images. [Evidence](validation/part-1949/README.md).

Part 1948 reaches 491 of 1,366 byte-exact images. All 490 prior matches remain. The 387 selected checks pass and ERTS accepts all 807 changed images. [Evidence](validation/part-1948/README.md).

Part 1947 reaches 490 of 1,366 byte-exact images. All 488 prior matches remain. The 382 selected checks pass and ERTS accepts all 10 changed images. [Evidence](validation/part-1947/README.md).

Part 1946 reaches 488 of 1,366 byte-exact images. All 486 prior matches remain. The 374 selected checks pass and ERTS accepts all 143 changed images. [Evidence](validation/part-1946/README.md).

Part 1945 reaches 486 of 1,366 byte-exact images. All 484 prior matches remain. The 363 selected checks pass and ERTS accepts all 69 changed images. [Evidence](validation/part-1945/README.md).

Part 1944 reaches 484 of 1,366 byte-exact images. All 482 prior matches remain. The 354 selected checks pass and ERTS accepts all 133 changed images. [Evidence](validation/part-1944/README.md).

Part 1943 reaches 482 of 1,366 byte-exact images. All 480 prior matches remain. The 346 selected checks pass and ERTS accepts all 55 changed images. [Evidence](validation/part-1943/README.md).

Part 1942 reaches 480 of 1,366 byte-exact images. All 480 prior matches remain. The 341 selected checks pass and ERTS accepts all 124 changed images. [Evidence](validation/part-1942/README.md).

Part 1941 reaches 480 of 1,366 byte-exact images. All 479 prior matches remain. The 335 selected checks pass and ERTS accepts all 96 changed images. [Evidence](validation/part-1941/README.md).

Part 1940 reaches 479 of 1,366 byte-exact images. All 479 prior matches remain. The 328 selected checks pass and ERTS accepts all 109 changed images. [Evidence](validation/part-1940/README.md).

Part 1939 reaches 479 of 1,366 byte-exact images. All 478 prior matches remain. The 319 selected checks pass and ERTS accepts all 22 changed images. [Evidence](validation/part-1939/README.md).

Part 1938 reaches 478 of 1,366 byte-exact images. All 478 prior matches remain. The 312 selected checks pass and ERTS accepts all 86 changed images. [Evidence](validation/part-1938/README.md).

Part 1937 reaches 478 of 1,366 byte-exact images. All 478 prior matches remain. The 305 selected checks pass and ERTS accepts all 30 changed images. [Evidence](validation/part-1937/README.md).

Part 1936 reaches 478 of 1,366 byte-exact images. All 478 prior matches remain. The 300 selected checks pass and ERTS accepts all 103 changed images. [Evidence](validation/part-1936/README.md).

Part 1935 reaches 478 of 1,366 byte-exact images. All 478 prior matches remain. The 295 selected checks pass and ERTS accepts all 497 changed images. [Evidence](validation/part-1935/README.md).

Part 1934 reaches 478 of 1,366 byte-exact images. All 477 prior matches remain. The 291 selected checks pass and ERTS accepts all 50 changed images. [Evidence](validation/part-1934/README.md).

Part 1933 reaches 477 of 1,366 byte-exact images. All 477 prior matches remain. The 286 selected checks pass and ERTS accepts all 192 changed images. [Evidence](validation/part-1933/README.md).

Part 1932 reaches 477 of 1,366 byte-exact images. All 476 prior matches remain. The 281 selected checks pass and ERTS accepts all 8 changed images. [Evidence](validation/part-1932/README.md).

Part 1931 reaches 476 of 1,366 byte-exact images. All 475 prior matches remain. The 276 selected checks pass and ERTS accepts all 77 changed images. [Evidence](validation/part-1931/README.md).

Part 1930 reaches 475 of 1,366 byte-exact images. All 475 prior matches remain. The 268 selected checks pass and ERTS accepts all 597 changed images. [Evidence](validation/part-1930/README.md).

Part 1929 reaches 475 of 1,366 byte-exact images. All 475 prior matches remain. The 266 selected checks pass and ERTS accepts all 348 changed images. [Evidence](validation/part-1929/README.md).

Part 1928 is held after the pinned disassembler and the managed loader both rejected invalid asn1ct helper targets. The accepted count remains 475 of 1,366. [Held evidence](validation/part-1928/README.md).

Part 1927 reaches 475 of 1,366 byte-exact images. All 474 prior matches remain. The 262 selected checks pass and ERTS accepts all 108 changed images. [Evidence](validation/part-1927/README.md).

Part 1926 reaches 474 of 1,366 byte-equal images. All 473 prior matches remain. The 259 selected checks pass and ERTS accepts all 317 changed images. [Evidence](validation/part-1926/README.md).

Part 1925 reaches 473 of 1,366 byte-equal images. All 472 previous matches remain. The 251 selected checks pass and ERTS accepts all 316 changed images. [Evidence](validation/part-1925/README.md).

Part 1924 reaches 472 of 1,366 byte-equal images. All 470 previous matches remain. The 246 selected checks pass and ERTS accepts all 151 changed images. [Evidence](validation/part-1924/README.md).

Part 1923 reaches 470 of 1,366 byte-equal images. All 466 previous matches remain. The 241 selected checks pass and ERTS accepts all 97 changed images. [Evidence](validation/part-1923/README.md).

Part 1922 reaches 466 of 1,366 byte-equal images. All 462 previous matches remain. The 232 selected checks pass and ERTS accepts all 24 changed images. [Evidence](validation/part-1922/README.md).

Part 1921 reaches 462 of 1,366 byte-equal images. All 458 previous matches remain. The 225 selected checks pass and ERTS accepts all 584 changed images. [Evidence](validation/part-1921/README.md).

Part 1920 reaches 458 of 1,366 byte-equal images. All 456 previous matches remain. The 217 selected checks pass and ERTS accepts all 896 changed images. [Evidence](validation/part-1920/README.md).

Part 1919 reaches 456 of 1,366 byte-equal images. All 453 previous matches remain. The 211 selected checks pass and ERTS accepts all 24 changed images. [Evidence](validation/part-1919/README.md).

Part 1918 reaches 453 of 1,366 byte-equal images. All 449 previous matches remain. The 204 selected checks pass and ERTS accepts all 72 changed images. [Evidence](validation/part-1918/README.md).

Part 1917 reaches 449 of 1,366 byte-equal images. All 446 previous matches remain. The 195 selected checks pass and ERTS accepts all 37 changed images. [Evidence](validation/part-1917/README.md).

Part 1916 reaches 446 of 1,366 byte-equal images. All 443 previous matches remain. The 189 selected checks pass and ERTS accepts all 30 changed images. [Evidence](validation/part-1916/README.md).

Part 1915 reaches 443 of 1,366 byte-equal images. All 439 previous matches remain. The 181 selected checks pass and ERTS prepares all 63 changed images. [Evidence](validation/part-1915/README.md).

Part 1914 reaches 439 of 1,366 byte-equal images. All 436 previous matches remain. The 172 selected checks pass and ERTS prepares all 58 changed images. [Evidence](validation/part-1914/README.md).

Part 1913 reaches 436 of 1,366 byte-equal images. All 434 previous matches remain. The 162 selected checks pass and ERTS prepares all 222 changed images. [Evidence](validation/part-1913/README.md).

Part 1912 has 434 of 1,366 byte-equal release images. All 431 prior matches remain and all 155 selected checks pass. ERTS prepares all 87 changed images. Normalized equality improves by 156 functions. [Release evidence](validation/part-1912/README.md).

Part 1911 reaches 431 of 1,366 exact Windows release images. diameter_session, ftp_progress and megaco_trans_sup are newly equal and all 428 prior byte matches remain. All 146 selected tests pass. 32 changed images prepare in ERTS, and 131 more functions match after normalization. [Release evidence](validation/part-1911/README.md).

Part 1910 reaches 428 of 1,366 exact Windows release images. wxAcceleratorTable and megaco_tcp_accept are newly equal. All 426 prior matches, 135 scoped tests and 71 native preparations pass. 147 functions gain normalized equality. [Release report](validation/part-1910/README.md).

Part 1909 reaches 426 of 1,366 exact Windows release images. The complete comparison adds ssh_io and xmerl_xs with all 424 prior exact files retained. All 129 selected tests pass. All 335 changed images are checked by pinned ERTS loading or preparation and 64 functions gain normalized equality. [Release report](validation/part-1909/README.md).

Part 1908 reaches 424 of 1,366 exact Windows release images. The complete comparison adds ct_event, X509-ML-DSA-2025, SLH-DSA-Module-2024 and CMSAesRsaesOaep-2009, retaining 420 preceding matches. All 123 selected tests pass on the final snapshot. The 61 changed images prepare in pinned ERTS, and 368 more normalized functions match. [Release and native data](validation/part-1908/README.md).

Part 1907 matches 420 of 1,366 Windows OTP 29.1.1 release images. The complete uncached run adds X509-ML-KEM-2025 and snmpm_server_sup and retains all 418 prior matches. All 118 scoped cases pass. ERTS prepares the 60 changed images. Normalized equality gains 277 functions without losses, and the Mnesia Schema frame returns to two slots. [Raw and native proof](validation/part-1907/README.md).

Part 1906 reaches 418 of 1,366 exact Windows OTP 29.1.1 release images. The linked debugger and mnesia_frag_hash outputs add two complete files and retain all 416 outside matches. All 114 selected checks pass across the fast and exclusive lanes. Pinned ERTS prepares all 45 incremental images, and the full comparison records 273 additional normalized exact functions. Full repository readiness retains its earlier green input. [Release proof](validation/part-1906/README.md).

Part 1905 matches 416 of 1,366 Windows OTP 29.1.1 files in the complete uncached comparison. Et viewer adds one complete match and all 415 previous matches remain. Fifteen normalized functions improve to equality. The original 109/110 focused attempt and the exact-payload single-case retakes are both recorded. Native ERTS prepares 93 changed images and executes the two separately loaded on-load modules. The full repository and readiness results retain their earlier scopes. [Full evidence](validation/part-1905/README.md).

Part 1904 matches 415 of 1,366 Windows OTP 29.1.1 release files after an uncached 965.045-second comparison. DSS, PKCS-3 and megaco_user_default newly match, with all prior matches retained. All 108 focused cases pass. Native ERTS prepares the 31 changed images and executes 18 cases through the three new complete matches. The complete managed result remains Part 1898, and canonical readiness still uses the green Part 1875 report. [Full comparison](validation/part-1904/README.md).

Part 1902 recompiles all 1,366 Windows OTP 29.1.1 release files without cache. It retains 412 Equal and 954 Different, with zero Unsupported and SourceRejected. Eight Line, five Dbgi and eight other raw sections reach equality. All 749 changed images prepare or run in pinned ERTS. Eighty-three normalized functions gain equality. The latest complete managed result belongs to Part 1898 and records 9,880 of 9,885 checks passed. Four failures pass individually on both payloads. The original Jaro worker timeout reproduces on both. Canonical readiness stays tied to the last passed full report. [Release result](validation/part-1902/full-release/README.md) · [Managed result](validation/part-1898/local-managed-final/README.md) · [Four-case reproduction](validation/part-1898/local-managed-reproduction/README.md).

Part 1898 improves the uncached Windows OTP 29.1.1 release comparison to 412 Equal and 954 Different, with zero Unsupported or SourceRejected, in 1,055.41 seconds. The previous accepted commit gains prim_eval and systools with zero losses. All 90 focused tests pass. The native Megaco stack and the affected typed record instructions pass their independent checks. Libraries, Catalog, async, cold consumption and Packages passed. The managed gate remains open after the original Jaro worker deadline reproduced on the previous and candidate runtime payloads. [Release evidence](validation/part-1898/full-release/README.md) · [Local gate and raw diagnostics](validation/part-1898/local-environment/README.md).

Part 1875 completes the full uncached Windows comparison in 525.42 seconds, retaining 410 Equal and 956 Different with zero unsupported and rejected sources. All 75 changed images prepare. Twenty-three Dbgi sections and the remaining diameter_make normalized body gain equality. Complete local validation passes all 9,830 managed cases, standard library, runtime evidence, tool, Catalog and package gates on the verified source. Readiness records 733 registered MFAs across 21 modules with zero delta. [Full release report](validation/part-1875/full-uncached/README.md) · [Local gates](validation/part-1875/local-gates/README.md).

Part 1874 completes the full uncached comparison in 661.74 seconds. There are 410 Equal, 956 Different, 0 Unsupported and 0 SourceRejected, with inet6_sctp as the only new raw match and no losses. All 161 newly changed images prepare and the 19 normalized body gains have no losses against Part 1870. [Full evidence](validation/part-1874/full-uncached/README.md).

Part 1873 passes all 31 targeted tests. The full 171-file selection keeps 37 Equal and 134 Different. All 103 changed outputs prepare. Fifty-eight Dbgi sections and 17 normalized bodies gain equality. Eleven of 12 preceding normalized losses restore. [Evidence](validation/part-1873/README.md).

Part 1872 passes all 28 selected cases and keeps 6 Equal and 43 Different in its 49-file scope. All 39 changed images prepare. Nine of 12 preceding normalized losses restore. The strict generator scope adds 27 matching helper keys and 14 normalized bodies. Pinned native generator outcomes and stack lines agree. [Evidence](validation/part-1872/README.md).

Part 1871 passes 27 targeted tests. The two uncached scopes cover 64 files with 7 Equal and 57 Different, preserving all statuses. Pinned ERTS prepares all 17 changed outputs and actual file and nested cleanup behavior agrees. Six of the 12 preceding normalized losses restore. [Evidence](validation/part-1871/README.md).

The full uncached Part 1870 comparison finishes in 492.11 seconds with 409 Equal, 957 Different, 0 Unsupported and 0 SourceRejected. No complete file gains or losses. Pinned ERTS prepares or loads all 406 changed images and native crypto and tail witnesses agree. There are 87 new Dbgi and one LitT matches, 19 normalized body gains and 12 losses under investigation. All 27 correlation cases passed. [Full evidence](validation/part-1870/full-uncached/README.md).

Part 1868 restores all 231 widened Part 1866 frames and emits the correct nil failure across 133 Yecc sites. The integrated Part 1869 release selection retains 30 Equal and 75 Different and adds 58 exact Dbgi sections. All 25 selected tests pass and 64 modified images prepare. [Part 1868](validation/part-1868/README.md) · [Part 1869](validation/part-1869/README.md).

Part 1867 restores all six normalized tail-wrapper losses in nine witnesses and restores the two older frame widths. A managed numeric check exposes the remaining allocation step. The timed seven-file probe enables the next isolated two-worker selection while retaining exact hashes. [Evidence](validation/part-1867/README.md).

Part 1866 passes 21 targeted tests and preserves 7 Equal and 74 Different in 81 paths. All 17 changed images prepare and the Megaco start_link/1 body gains equality. The scoped parser regressions block integration until neutral failure-line handling preserves stack compaction. [Evidence](validation/part-1866/README.md).

The complete uncached Part 1865 Windows corpus finishes in 573.51 seconds with 409 Equal, 957 Different, 0 Unsupported and 0 SourceRejected. All 356 changed images prepare or load. Thirty-six normalized bodies gain equality and six lose it through an extra X temporary in tail wrappers. The narrowed correction is staged for the next candidate. [Full evidence](validation/part-1865/README.md).

Part 1865 passes all 19 focused cases at normal resources and retains 6 Equal and 49 Different in its 55-file release selection. All 46 changed images prepare and 22 normalized function bodies gain equality with no losses. A complete uncached corpus is running. [Evidence](validation/part-1865/README.md).

Part 1864 restores the normalized keyfind case in erl_syntax_lib and matches 60 local return type operands in 41 modules. The 80-image selection retains 8 Equal and 72 Different, all 52 changed images prepare, and 17 focused tests pass. The full Windows count remains 409/1,366. [Evidence](validation/part-1864/README.md).

Part 1863 passes 16 targeted cases and retains 4 Equal and 23 Different in its 27-image selection. All ten changed images prepare, four native fixture pairs agree and three function bodies gain normalized equality. Part 1862 confirms 409 Equal of 1,366 in the complete Windows corpus, with one newly identified normalized keyfind regression under repair. [Part 1863 scope](validation/part-1863/README.md) · [Part 1862 full result](validation/part-1862/README.md).

The isolated Part 1861 candidate passes all nine declared tests. Its 32-path selection preserves 5 Equal and 27 Different with no unsupported or rejected sources. All 25 changed images prepare. Applied changes close 15 tagged helpers, nine early arity checks and six aligned operand types in the scope. The latest complete corpus remains 409/1,366. [Evidence](validation/part-1861/README.md).

The complete uncached Part 1860 corpus preserves 409 Equal, 957 Different, 0 Unsupported and 0 SourceRejected in 604.36 seconds. All 82 changed images prepare in pinned ERTS. Seventy-nine changed functions gain normalized equality and none lose it. Both Part 1858 normalized regressions are restored, and all 55 focused tests pass. Standard build and Tooling pass. The complete managed result is 9,802/9,803, with the existing original Jaro command timeout. [Evidence](validation/part-1860/README.md).

The uncached Part 1858 corpus confirms 409 Equal, 957 Different, 0 Unsupported and 0 SourceRejected in 556.72 seconds. mnesia_kernel_sup.beam is the only new file match. All 415 changed images prepare or load in pinned ERTS. All 50 selected tests pass. The complete managed gate on this compiler remains pending. [Evidence](validation/part-1858/README.md).

Part 1857 confirms a new exact mnesia_kernel_sup.beam in the 64-image linked pilot. It retains 12 Equal and 52 Different with zero Unsupported or SourceRejected. All 48 selected tests pass. All 47 changed images prepare and 42 functions gain normalized equality. The latest full result remains 408 Equal and 958 Different while the preceding runtime gate completes. [Part 1857 evidence](validation/part-1857/README.md).

The six Part 1856 fixes pass 44 linked tests. In 46 selected modules they retain 8 Equal and 38 Different, with no unsupported modules or source rejections. All 32 changed images prepare in pinned ERTS, and 33 functions gain normalized equality with zero losses. The most recent uncached full release result remains 408 Equal and 958 Different. [Part 1856 evidence](validation/part-1856/README.md).

The uncached Part 1855 comparison confirms 408 Equal, 958 Different, 0 Unsupported and 0 SourceRejected in 646.91 seconds. ssh_channel_sup.beam is the only new exact image. All 412 changed files prepare or load in pinned ERTS. All 38 focused tests, the standard solution build and the Tooling gate pass. The restored provider manifest passes all 24 preflight cases. The corrected full managed run passes 9,786 of 9,787, with one previously observed 15-second original lifecycle fixture timeout. Canonical readiness retains its previous complete passed report. [Evidence](validation/part-1855/README.md).

The full uncached Part 1853 comparison confirms 407 Equal, 959 Different, 0 Unsupported and 0 SourceRejected on Windows OTP 29.1.1. megaco_tcp_sup.beam is the only new exact file. All 471 changed images prepare or load in pinned ERTS. The linked full .NET run passes 9,783 of 9,784 cases. The original Jaro timeout matches the isolated Part 1839 baseline. Canonical readiness retains the previous passed report. [Evidence](validation/part-1853/README.md).

Part 1846 recompiles 107 modules and preserves all 9 Equal files. Sixty-six changed images prepare or load in pinned ERTS. Four functions gain normalized equality. Part 1848 adds a byte-identical fixture for guarded leaf allocation. The release cohort for this later change remains pending. [Map root evidence](validation/part-1846/README.md) · [Guarded BIF evidence](validation/part-1848/README.md).

Part 1845 reports 406 byte-identical Windows OTP images and 960 differences in the full uncached corpus. ssl_dh_groups and snmp_app_sup are new matches. All 351 changed images load or prepare in pinned ERTS. The complete local runtime comparison passed 9,768 of 9,774 cases and retained six deadline-related failures. [Evidence](validation/part-1845/README.md).

Part 1840 gains the first byte-identical ssl_dh_groups image in a 30-module cohort. It retains 24 Different and has zero Unsupported and SourceRejected. All three changed images prepare in ERTS. Seven normalized functions gain equality. Full release acceptance remains at Part 1839. [Evidence](validation/part-1840/README.md).

Part 1839 retained 404 byte-identical images in the full uncached Windows OTP corpus. There are 962 differences, zero unsupported modules and zero source rejections. Twelve normalized functions and two Type sections gained equality. All seven changed images passed ERTS preparation. All 9,767 local regression cases pass. [Evidence](validation/part-1839/README.md).

Part 1837 restored the SSL wrapper and retained 404 full image matches. Its full comparison against Part 1833 gained 64 normalized function matches and lost ten. Part 1839 restored all ten. [Evidence](validation/part-1837/README.md).

Part 1835 preserves all 24 release sample statuses and gains three normalized function matches. A saved-output audit supplies frame-removal evidence for 92 functions in 66 modules. [Evidence](validation/part-1835/README.md).

Part 1834 retains 7 byte-identical images in its 40-module cohort and gains ten normalized function matches. ERTS admitted all 32 changed images. Subsequent full runs independently retain 404 of 1,366 file matches. [Evidence](validation/part-1834/README.md).

Part 1833 retains 404 whole-release matches. Against Part 1832, ERTS admitted all 356 changed files and the full normalized comparison gained 39 functions and lost one. [Evidence](validation/part-1833/README.md).

Part 1832 increases the full Windows OTP 29.1.1 corpus from 402 to 404 byte matches. The new files are `diameter_misc_sup` and `diameter_sup`. The full release has 962 differences. Full local regression passed 9,748 of 9,751 with three original-backend timeouts. [Evidence](validation/part-1832/README.md).

Part 1831 increases byte-identical Windows OTP 29.1.1 images from 400 to 402. The full uncached comparison covers all 1,366 binaries. The new matches are `diameter_callback` and `ex_notebook`. [Evidence](validation/part-1831/README.md).

Part 1830 extends frameless leaf allocation to binary arithmetic GC BIFs with exit-only failure. The Windows corpus retains 400 byte matches. ERTS admitted all 114 changed images. [Evidence](validation/part-1830/README.md).

Part 1829 extends leaf register allocation to tuple construction. The Windows corpus retains 400 byte matches. ERTS admitted all 274 changed images through the two load paths. [Evidence](validation/part-1829/README.md).

Part 1828 removes list argument frames around local tail calls. The Windows corpus retains 400 byte matches. ERTS admitted all 276 changed images. [Evidence](validation/part-1828/README.md).

Part 1827 reuses checked tuple projections across a forward failure edge. The corpus retains 400 of 1,366 byte matches and ERTS admitted all 413 changed images across both load paths. [Evidence](validation/part-1827/README.md).

Part 1826 removes frames in leaf functions that construct lists and proves the initialized X root prefix at heap checks. Full-file parity remains 400 of 1,366. All 57 changed images passed ERTS loader preparation. [Evidence](validation/part-1826/README.md).

Part 1825 combines closed atom clauses into a dispatch table for mixed literal and call results. The release corpus retains 400 byte matches. [Evidence](validation/part-1825/README.md).

Part 1824 removes leaf frames after entry tests. The full Windows release retains 400 byte matches. ERTS accepted all 80 changed images. [Evidence](validation/part-1824/README.md).

Part 1823 implements branch stack-slot reuse when an instruction reads a value for the last time. The focused regression and ERTS controls pass. The full Windows OTP corpus retains 400 byte matches. ERTS accepted all 155 changed images. The final pull-request revision passed the required hosted checks. [Evidence](validation/part-1823/README.md).

Part 1822 stabilizes the phash2 allocation guard with five measurements, the existing 4,096-byte limit and a copy check on every sample. [Validation](validation/part-1822/README.md).

Part 1821 recovered working-copy BEAM compiler changes. The full Windows OTP 29.1.1 run generated all 1,366 images. The same 400 matched byte for byte, including ELDAPv3. [Validation](validation/part-1821/results.json).

Part611 adds the selectable error_logger backend with all 29 exports. Both backends pass 143 targeted observations and 10 upstream tests. [Publication evidence](validation/error-logger-port-20261105/publication/README.md).

Part609 adds the selectable C# supervisor backend with 24 exports. Both backends matched 287 API observations and 105 focused scenarios on the main-based branch. [Validation evidence](validation/supervisor-port-20261106/README.md).

Part605 adds selectable Managed and original BEAM backends for all 53 explicit io exports on OTP 29.1.1. [Backend contract](io-backends.md), [focused evidence](validation/io-port-20261105/README.md).

Part604 adds a selectable C# sys backend for all 37 non-metadata exports. Both alternatives pass 137 focused OTP 29.1.1 observations, and the 52 error observations match at each additional backtrace depth. [Evidence](validation/part-604/README.md).

Part602 integrates the native node/dist reference query behind erts_debug and both erts_internal backends. Actual owner/header/storage census, all-scheduler admission, signal/heap classification and retirement are covered by262/262 observations plus59/59 scenarios per backend,13 physical and43 connected groups. Original Erlang/BEAM and98 exports remain. Full regression/readiness were deliberately not run; broader upstream/distributed/resource/platform acceptance and universal compatibility remain unverified. [Receipt](validation/erts-internal-part-593/README.md).

Part603 preserves DETS fixed-scan continuations across deletion. A retained FREE collection remains readable, while an unknown status at a recorded collection address reports bad_object. The public select/3 to select/1 regression and Windows validation are recorded in [Part603](validation/part-603/README.md).

Part601 verifies the native-word resource/magic and atomics/counters port in Windows x86/x64 Debug and Release. All six final-source CI jobs pass, including actual C resource NIF execution, GC retirement and byte parity against pinned original ERTS with word sizes 4 and 8. Other managed resource platforms and full resource lifecycle parity remain open. [Exact scope and results](validation/part-601/README.md).



Part600 ports ordinary native-cell/word and collector dependencies to little-endian 32-bit words. Windows x86 real NIF and focused GC checks pass locally and in CI on 6197702e. Windows x64/ARM64, Linux glibc/musl x64/ARM64, macOS x64/ARM64 and FreeBSD 15 amd64 real-image regressions also pass. [Scope/evidence](validation/part-600/README.md). Other 32-bit hosts, full native-resource/atomics/counters/loader resource profiles and alias/wire parity remain open; no module/MFA promotion.


Part598 verifies real NIF execution on FreeBSD 15 amd64 with pinned community CLR 10.0.13, SDK 10.0.400 managed builds, same-host original OTP and unchanged-ELF ETF parity. OpenSSL SONAME selection and native dlsym caller scope are fixed. Part599 verifies Windows x86 public ABI/layout, native descriptor initialization and C/C# varargs only: full 32-bit VM/NIF execution remains rejected by the native-cell source-profile guard. See [exact source/target evidence](validation/nif-freebsd-ilp32-20261105/README.md). No MFA or whole-module acceptance is added.


Part597 extends the NIF target ABI and executes native/managed platform CI with original OTP29.1.1 image comparisons. macOS executable-bound bundles use a native CLR launcher exporting the existing bridge. BSD evidence is C-only; 32-bit/remaining OS profiles and full NIF lifecycle/API parity remain open. Registered MFA delta is zero. See [exact target/head results](validation/part-597/README.md).


Part596 fixes PR119 test synchronization: await physical dirty-handler unwind and give the two timer539 cases an outer preparation/phase/drain budget while preserving internal watchdogs and assertions. Production source is unchanged. See [failure analysis and focused evidence](validation/part-596/README.md); fresh hosted checks remain pending.

Part595 repairs the remaining PR119 CI function407 failure: original OTP confirms one tail-badfun source frame, including the exact synthetic image. Focused6/6 and complete66/66 raw/typed outcomes pass. See [native proof and receipt](validation/part-595/README.md); fresh hosted checks remain pending.

Part594 repairs the four CI failures reported for PR119: complete badfun/badarity/apply stacks and bounded Jaro actor batches. Focused final-source checks are recorded in [the repair receipt](validation/part-594/README.md); full hosted validation remains separate.

Part593 complete for the targeted platform package: Windows/Linux/macOS each pass74 managed/86 original grouped checks,21 whole OTP scenarios/full error stacks per backend and bidirectional files. Both review findings, native cursors, reopened free lists and readonly errno are fixed; C#/Erlang selection remains. Descriptor54/54 and exact source/pin/census checks pass. See [bound receipts](validation/dets-reconciliation-20261104/README.md). No full local regression or universal compatibility promotion.

Part592 splits prim_file deletion into a common C# result boundary and Windows/POSIX implementations. Unix unlink preserves raw filename bytes and uses separate Linux/Darwin errno tables; Windows directory/invalid-name errors now follow OTP. Focused Windows native-OTP and cross-ABI/path evidence is recorded in [the receipt](validation/prim-file-platform-delete-20261104/README.md). This earlier deletion-only checkpoint is superseded by Part593; full Unix file bindings are now implemented and targeted host execution is in progress.

Part591 DETS adds all64 explicit exports through selectable C#/original Erlang alternatives, native v9 incremental storage and connected file/buffer/RAM/resource-lifetime primitives. Focused backend/upstream/interchange acceptance and limitations are in [the receipt](validation/dets-publication-20261104/README.md). Original Erlang is unchanged; no full regression or global readiness refresh.

ETS PR116 review fixes: see [current evidence](validation/ets-review-20261104/README.md). Original Erlang remains selectable; directory rename and OS-atomic append are connected native acceptance scopes.

Part589 updates ASN.1 PR118 from timer main29b92f63d, retaining both components and the qualified file atom. Fresh focused build,65 checks/26 OTP outcomes and passive bindings pass. [Evidence](validation/part-589/README.md).

Part588 fixes the ASN.1 consumer CS0119 exposed after the file backend was added: qualify the existing file atom constant. Focused build and65 checks/26 fresh OTP outcomes pass; no runtime or compatibility change. [Evidence](validation/part-588/README.md).

[Part587](validation/part-587/README.md) fixes the gen_statem sys continuation review finding:97 retained managed machines become1 after32 generations. Both backends pass74+311 full observations/scenarios. Final-head hosted review/CI and wider OTP acceptance remain separate.

[gen_statem merge repair](validation/gen-statem-merge-20261104/README.md) reconciles gen_statem PR112 with code/file/gen_event main and refreshes declared source identities. Prior module comparisons remain historical; final-head hosted checks and the sys continuation review finding remain open.
Part586 fixes the omitted Monitor source-freeze manifest behind main CI41836436436 and adds a committed-manifest guard. No runtime or compatibility change. [Failure and focused validation](validation/part-586/README.md).

PR111 Part585 reconciles code/file/gen_event on current main, refreshes declared source/producer pins and checks the retained BEAM image hash. Fresh105/105 per backend passes; final-head CI remains required. [Repair evidence](validation/part-585/README.md).


Part584 adds selectable C# gen_event alongside retained Erlang/BEAM and removes magic literals using semantic owners. Clean focused build and primary105/105 per backend pass; Managed depth3 retains an upstream zero-timeout race (104/105). [Evidence and open gate](validation/part-584/README.md).

[Part583](validation/part-583/README.md) repairs Windows checkout conversion of the Part582 source freeze. Raw source admission remains strict; no compatibility status is promoted.

[Part582](validation/part-582/README.md) reconciles file PR110 with code main, retains both backend selections and refreshes source/producer identities. Connected validation and final-head hosted CI apply; compatibility classifications remain unchanged.

[Part581](validation/part-581/README.md) repairs PR110 source admission and producer pins; runtime behavior and compatibility classifications are unchanged. Final-head hosted CI remains required.

Part574 consolidates the final Linux descriptor poll source and audits stale branches. Exact-head Linux/original replay, CI, review and merge remain pending; no API/full-contract promotion. See [branch decisions and acceptance gates](validation/part-574/README.md).

Draft Part568 prepares the bulk physical-occurrence runtime patch in a separate PR to main. Ordsets stays6 Verified/15 KnownDifferences; current whole ETF replay remains RED. See [evidence and open acceptance gates](validation/part-568/ordsets-bulk/README.md).

## Current status sources

- [Managed Unicode utility](validation/part-591/README.md): all20 C# utility exports, an Erlang-free managed closure and retained original/backend selection; current evidence and delivery gates remain explicit.

- [PR114 analysis consumer CI](validation/code-testanalysis-ci-20261104/README.md): original code_server boot repair passes235 checks and2463 unchanged original outcomes in hosted CI; reconcile main and repair its remaining source-layout failure. Final-head CI remains required.

- [File alternatives](file-backends.md): selectable C# surface for all 69 exports, unchanged original Erlang and semantic owners for protocol/layout/source/configuration values. Both backends match 408 focused observations; five complete filesystem cycles remain failing native/provider gates. See [Part580](validation/part-580/README.md); no full-compatibility or global-readiness promotion.

- [PR109 CI/review repair](validation/part-579/README.md): refreshed existing source-plan identities and fixed module_status helper stacks. Both backends pass159 complete outcomes plus25 lifecycle results;17 focused groups and passive source admissions pass locally. Hosted final-head CI remains pending.

- [Selectable code backend](validation/code-port-20261104/README.md): all69 exports,156 full observations and25 lifecycle results per backend;17 connected groups pass on isolated current-main composition. Domain literals are named; universal/JIT/platform acceptance remains open.
- The opt-in gen_statem C# port and retained Erlang alternative are prepared with semantic constant owners; focused acceptance and PR delivery are recorded in [gen_statem publication](validation/gen-statem-port-20261104/README.md).

- [Downstream CI producer repair](validation/part-577/README.md): reconcile the remaining native/integrated producer identities and monitor completed final-head workflows.

- [Unicode CI repairs](validation/part-576/README.md): linear conversion accumulation, 20 focused groups, retained OTP buffer observations and refreshed source-plan bindings; final-head CI remains the delivery gate.

- [Unicode alternatives](validation/unicode-port-20261104/PUBLICATION.md): complete 22-export C# surface and retained original Erlang; focused validation and prior working-corpus evidence are tracked separately.


- [String integration](validation/string-otp-merge-20261104/README.md): both71-API alternatives retain explicit selection;9706 full tests and separate8522/depth comparisons per backend pass. Source identities and limitations remain explicit; final delivery is tracked in [PR105](https://github.com/develmax/Erlang.Net/pull/105).

- [Accepted main PR103](https://github.com/develmax/Erlang.Net/pull/103): native async accounting, independent logical/physical port closure, pending RPC shutdown and final microstate cancellation. See the [retained report](validation/part-557/REPORT.md) and [exact incoming progress snapshot](history/main-103-progress/index.md). These bounded results do not close the whole statistics contract.

- [Integration PR #102](https://github.com/develmax/Erlang.Net/pull/102): documentation/history split and local libraries are combined; final-head delivery gates are tracked in the PR and [integration evidence](validation/integration-20261103/README.md).

- [ordsets verification](ORDSETS_COMPATIBILITY.md): all 21 APIs have a permanent whole-result/stack/effect corpus; the managed merge stack discrepancy is repaired. Universal compatibility acceptance remains open.

- [math backends](math-backends.md): complete 26-MFA managed surface and retained original Erlang selection; differential corpus passed, full compatibility acceptance remains open.

- [Module readiness](MODULE_READINESS.md): registered APIs, compatibility classifications and component scope.
- [Remaining work](remaining-work/INDEX.md): maintained contract queue and detailed checkpoints.
- [Detailed work changelog](../CHANGELOG.md): completed and in-progress work, validation and delivery evidence.
- [Compatibility](COMPATIBILITY.md) and [semantic differences](semantic-differences.md): contract boundaries and known limitations.

Use the source report and its exact revision when quoting results. This documentation reorganization adds no runtime, compatibility or delivery claims.

## Historical progress

The previous progress document started at Part485; the maintained work queue and changelog contain later records. Its complete content is preserved in [ordered historical volumes](history/progress/index.md), including failures, pending checks and superseded checkpoints.

## Updating progress

Keep this page as a short entry point. Put new work results in the active changelog volume and update the owning readiness or remaining-work document. Link to evidence instead of copying checkpoint narratives here.

PR102 is merged as f0c23d603. Its complete unit report passed9687/9687, while overall main Validate failed before async observer execution on a stale caller pin. The [repair evidence](validation/part-569/ci-integrated-pins-and-reuse/hosted-results/README.md) records corrected native cohort and async23 focused successes. Final repair-head whole CI/current review remain pending; generated readiness is unit evidence, not a whole-pipeline acceptance claim.


Timer PR113: the user explicitly requested a full C# timer port with retained Erlang/BEAM and selectable implementation. This is the overriding authorization for this module; the general pure-OTP policy remains. See [timer backend and review evidence](timer-backends.md).
