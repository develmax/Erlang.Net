# Architecture decisions

## Part 2750 - Dictionary traversal and managed profiles

Snapshot Erlang dictionary entries in bucket order under the owning lock and export the result after release. Preserve insertion order for public .NET consumers. Use the receiving runtime for atom homes. Validate each explicit managed profile with its own dependency set and retain a separate stripped build. See [measurements and scope](validation/part-2750/README.md).

## Part 2749 - Promotion admission and driver cleanup

Compute the minor destination from the free gap through the stack and the larger of the existing size and the immediate request plus the reserved margin. Apply the physical peak check before changing generations. Charge shared headers early on wake only when their survival is established. Preserve the actual post-collection check for provisional transport headers.

Keep the production driver retirement contract. An observer of an intentionally killed child may accept the same exception object published by both retirement tasks after physical cleanup. Require joined work, row removal, a missing reply and completed cleanup. An error string cannot identify the retiring operation. The [validation record](validation/part-2749/README.md) separates the hosted failure from the local fault observations.

## Part 2748 - Guest tuple allocation and heap pressure

Keep allocation and the final heap plan tied to physical storage. Use the caller's live stack for the admission boundary. Preserve one guest reference for each shared box and check distinct storage independently. Reserve both spaces for copying. When the physical budget rules out that copy, retain eligible young segments, relocate live fragment cells within the available budget, or adopt an entire live fragment under the owning heap gate. Separate explicit warning policy from the limit on temporary copies. Validate every occupied range before in-place compaction and repair binary chain links even if native resizing declines. [Decision evidence and remaining limits](validation/part-2748/tuple-heap/README.md).

## Part 2676 - Domain names and BEAM reader compatibility

Use domain terms for new symbols, filenames, test namespaces and helper scripts. Keep externally consumed observation keys, version numbers and historical evidence stable.

## Part 2674 - Debugger color controls and NuGet symbols

Use the same theme-aware swatch, RGB editor and editable hex field for code and debugger colors. Preview sample values locally with no debug session calls. Keep the existing Apply boundary.

## Part 2673 - Erlang Observer and hybrid package identity

Use a bounded 60-sample window shared by both IDE transports. Observe occupancy without enabling wall-time tracking or requesting GC. Treat trends as diagnostic hints. Name the developer metapackage Erlang.Net.Hybrid to describe mixed-language usage. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

Compare on-demand samples, with no periodic debugger timer or new per-message runtime callback. A visible process view coalesces stop updates. Only mailbox expansion reads message previews. Limit parent traversal to 64 links and flatten filtered results. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

Use DAP threads for instrumented call chains. Stop a single process at probes with its own continuation. Release the session lock before serializing a complete thread list. Resolve mailbox details only on expansion. Use the native Visual Studio proximity expression service for Autos. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

Compare short previews in the editor. Never compare entire terms or evaluate arbitrary expressions for highlighting. Cap preview work, invalidate references on resume and page children only when requested. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

Represent records as Erlang tuples, binary sizes as arithmetic progressions and integer intervals using arbitrary precision. Export relations only for mandatory comparisons in a single guard sequence. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

Keep type variables in signatures and instantiate a fresh environment per candidate. Bind ordinary inputs before callbacks and resolve composed callbacks in dependency order. Represent unresolved higher-order outputs as portable bounded shapes. Keep source bodies out of public interfaces. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

Keep Erlang.Analysis free of compiler, IDE and MSBuild references. Use two projections of one versioned format. Keep private inference and invalidation metadata under obj. Package public signatures and summaries with their own library. Read the restored target graph instead of probing the entire NuGet cache. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

Use the existing C# language server in batch mode for build diagnostics, including the same compiler and header tree. Keep analysis in the SDK tool directory. Default to Warning and opt into Error in CI. Memoize document summaries and only cache clean build inputs by content. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed editor analysis

Share compiler parsing with the language server. Use an in-memory include resolver, keep parse transforms out of editor analysis, and recheck proposed renames with the compiler. Report disjoint inferred types as warnings. [Evidence](validation/part-2665/README.md).

## Part 2664 - Shared Erlang IntelliSense

Generate completion metadata from the pinned inventory and Erlang source specifications at build time. Keep application execution and language-server analysis separate. Use the compiler lexer, cache documents and invalidate dependent modules on header edits. [Evidence](validation/part-2664/README.md).

## Part 2663 - Visual Studio projects and shared Erlang language service

Register .erlproj through the installed Common Project System and expose an MSBuild property rule. Reuse the NuGet and Test Explorer hosts. Package the same compiler-backed stdio language server beside both editor clients. Keep editor dependencies outside application publish output. [Evidence](validation/part-2663/README.md).

## Part 2662 - Compiler debug maps and Visual Studio 2026

Generate probes on the shared expanded forms. Evaluate tail-call arguments before a frame replacement and leave the call last. Use a read-only guard subset and existing term ordering. Reuse the installed Visual Studio Debug Adapter Host through a classic editor MEF extension. [Guide](ERLANG_SDK.md#visual-studio-2026) · [Evidence](validation/part-2662/README.md)

## Part 2661 - Erlang source debugging in VS Code

Use one DAP implementation over the generated host standard streams. Both compilers consume instrumented source copies. The generated map records original files, lines and names. Module registration selects the actual engine. Keep normal builds and deployment separate. [Guide](ERLANG_SDK.md#debug-erlang-applications-in-vs-code) · [Evidence](validation/part-2661/README.md)

## Part 2660 - EUnit and dotnet test for .erlproj

Discover tests from build-time exports and store source locations in a sidecar. Keep test execution outside discovery. Reuse the generated application host in a fresh process per case and the platform TRX logger. Compile the test sources separately with original erlc for optional comparison. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

Keep a plain BEAM export available without an OTP build dependency. Opt in to the release toolchain with ErlangOtpRelease. Resolve installed application directories explicitly, use original systools to generate boot instructions and make the tarball an optional copy of the runnable tree. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

Keep the SDK opt-in. ErlangStartApplication=true ensures the project application before main, or waits for its master when main is absent. A console can manage the application API directly. Use one controller per registry with local metadata, group leadership and linked root ownership. Map terminal restart policies to host termination. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

Store relative application metadata next to local outputs and in each implementation package. Preserve original resource files. Resolve the application graph before compilation for include_lib and emit the same dependency order for host data and OTP publication. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

Discover the entry point from effective module exports. Keep compiler processes isolated and share restore, layout and report tasks across SDKs. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

Simulate removal by following dependencies from surviving roots. Keep shared assets and count each disposable file once. Measure net changes separately with a baseline. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

Generate publication diagnostics in the build tool from NuGet assets, final publish items and catalog metadata. Read PE metadata without loading user assemblies. Keep reports outside the deployment by default. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

Keep the user dependency graph on each catalog root. Select whole sibling packages at executable restore using the resolved root version and per-module choices. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Use the NuGet framework graph as the only list of active projects and packages. MSBuild evaluates local declarations via the pack target. Merge both inputs under the selected identity and version before computing implementation dependencies. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

Use the NuGet-selected graph for transitive declarations. A host pin wins over library requests. Two distinct concrete requests fail without a decision. A separate ErlangModuleOverride chooses a delivered user module implementation before considering the launch flag. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

Resolve module edges once in the host project before NuGet collection. Keep graph cycles out of package metadata. Use first-class CLR selections with image-local native bindings, startup ownership checks, old code purge and runtime snapshots. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

The interpreter owns the register file, calls, binary operations and receive execution. Runtime.Core exposes a typed provider contract and discovers the optional engine once. The scheduler, process state, shared loader and execution admission stay in Core. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

Keep source compilation separate from expression execution. Generate module catalogs per project. Libraries may ship both implementations together or as version-matched siblings. The register dispatch loop ships independently. Core retains image preparation and execution helpers. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

Use one [pinned reference](../reference-baseline.json) for OTP 29.2.1 compilation, runtime and library refreshes. Keep the older compiler profile confined to [release reproduction](validation/part-2643/README.md). The updater prepares a reviewable change and leaves promotion to an explicit repository decision.

## Part 2612 - [Adaptive Pure joins](../examples/Interop/Pure/README.md#choosing-a-plan)

Use both list counts to choose scan or index once. Fit separate build and probe weights for scalar and composite keys against forced timings. Keep both build overrides.

## Part 2611 - [Automatic Pure joins](../examples/Interop/Pure/README.md#automatic-equality-joins)

Index the independent inner source once per invocation after outer filters. Use typed key heads and linked original positions without caching across calls.

## Part 2610 - [Pure invoices](../examples/Interop/Pure/README.md)

Bind local name and arity to partial signatures. Use an index for first-argument list tails and append directly for recursive cons results. Leave index selection explicit.

## Part 2609 - [Typed lists](../examples/Interop/Pure/README.md)

Bind partial signatures to Parser.ParseModule results at build time. Keep the compiler in the analyzer context. Pool reference-cleared temporary storage for filtered lists.

## Part 2608 - [C# interop](../examples/Interop/README.md)

Keep AdditionalFiles generation independent of ProcessRuntime. Bind trusted module functions at host startup. Resolve Roslyn from the selected SDK for desktop MSBuild.

## Part 2598 - Derive release flags from pinned make inputs

Read [upstream rules](../tools/Validation/Erlang.BeamCorpus/Inputs/recipes/README.md) as data in C#. Keep configuration and workspace identities separate. Preserve the argument ordering observed by erl_compile. Never derive options from comparison binaries.

## Translate computed list heads and use ETS interchange - 2026-12-18

Keep generated pass files reproducible from the pinned generator inputs. Evaluate head expressions before recursive arguments in independent binding scopes. Defer cons construction until the call chain succeeds. Use OTP file2tab/1 read-only semantics for ASN.1 imports and compare the resulting table rows independently from generated BEAM bytes.

## Load compiler plugins at first call — 2026-12-18

Use the private runtime error handler to resolve missing remote calls, then explicitly check the export before redispatch. Share a pending load among callers and discard failed entries. Use the registry on-load protocol for callback isolation, completion, publication and retirement. Neither discovery nor an unused import may execute module initialization.

## Compile outside the original closed source set — 2026-12-18

Use trusted BEAM providers selected through the caller's code path before the translated transform fallback. Reuse the compiler translator for OTP ASN.1 and model its devices in a private session. Defer list construction across recursive pass calls to avoid consuming a CLR frame per source token. Read explicit OTP build targets in the validation adapter. Keep paths, target macros and installation versions outside the optimizer. See [Part 2595](validation/part-2595-otp-inputs/README.md).

## Use the pinned Erlang compiler passes for every BEAM entry point — 2026-12-18

Part 2593 translates a source-verified closure into checked-in C# at development time. The driver orders passes and applies the option gates in `compile.erl`. The build profile supplies source identity, macros and flags. The code generator derives instructions and the assembler builds chunks from the result. A missing provider yields a diagnostic. The separate managed output API keeps its own purpose. Test complete images with an independent oracle and verify execution separately. [Routes and limitations](validation/part-2593-compiler-passes/audit/README.md).

## Keep validation of the merged frame repair separate — 2026-12-17

Part 2592 records the unchanged tree shared by 12d2a9a72 and 023f3a16c. Rank first instruction differences separately from whole files. Count exclusive blockers only after proving that every other observed difference in a file is resolved.

## Keep folded list reads live until scheduling is final — 2026-12-17

Part 2591 treats both destinations of a fused list read as consumers of one input interval. Preserve the post-kill X0 reload and combine heap reservations across non-collecting projections after register assignment. [Validation](validation/part-2591-frame-repair/README.md).

## Keep parse-transform provider selection explicit — 2026-12-17

Use an explicitly selected BEAM image in a fresh runtime or an already prepared and published BEAM image in a caller-owned host. Verify provider ownership and reject unknown transformed form changes. Use OTP-compatible string and file services for the comment scanner. Do not loosen loader admission or equate transformed form equality with binary equality. [Scoped validation](validation/part-2590-merl-transform/README.md).

## Preserve a call result until a live edge crosses a clobber — 2026-12-17

Prove availability of X0 through live successor paths. Keep the continuation at width zero after the last spill disappears. Calls on cold branches still require a save when a later restore reads the value. [Validation](validation/part-2589-yregs/README.md).

## Use distinct X lifetimes for projection inputs and outputs — 2026-12-17

Protect the original X0 for failures. A temporary list tail can occupy the former cons register after the read. Check outstanding intervals, the other destination, live X operands and collection boundaries. [Validation](validation/part-2588-projections/README.md).

## Track saved call results through live edges — 2026-12-17

A value used on the failure path can die earlier on the successful path. Prove X0 survives on every live edge before eliding a save or restore. Keep a promoted capture visible to GC and reject a conflicting X0 definition. [Validation](validation/part-2587-roots/README.md).

## Accumulate construction requirements within a basic block — 2026-12-17

Keep the first reservation and root prefix. Sum words, floats and functions separately. End the scan on control flow, potential GC, unsupported allocations or overflow. A later check can be removed only after intervening construction. [Validation](validation/part-2586-heap/README.md).

## Keep definition identities through branch allocation — 2026-12-17

Separate the legality of removing a copy from the legality of assigning its stack home. Discard tentative substitutions on rejection. Propagate the pre-write state on failure, constrain joins only for live values, and intersect definite definitions before placing call kills. Leave handlers, receive loops and trim epochs to their current owners. [Validation](validation/part-2585-frame-values/README.md).

## Schedule register promotion after sharing failure paths — 2026-12-17

Share predicates and available field definitions only with a proof on every incoming edge. Delay post-call field promotion until the retry graph is simplified. Reuse liveness and interference over the whole continuation, preserving the frame for the return address. Keep early guard arithmetic, collection and protected regions outside this late proof. [Validation](validation/part-2584-match-retries/README.md).

## Share values before register allocation — 2026-12-17

Keep a separate continuation for each constructor partition and guard retry. Use the original row emitter for repeated bindings and results. Carry successful integer bounds to arithmetic only within their proven block. Preserve independent call-frame planning until ownership is established. [Validation](validation/part-2583-match-columns/README.md).

## Lower checked paths using branch ownership and existing operand identities — 2026-11-19

Keep a checked tuple argument in its original register when all crossed effects leave it available. Place a checked record frame in its owning call path and retain distinct cold paths. Propagate source-derived binary constraints through checked decoder continuations. Preserve separate raw, normalized and native evidence. [Full evidence](validation/part-1904/README.md).

## Preserve source-derived tail lines and owned record roots — 2026-11-19

Use the pinned call kind and tail position to decide ordinary Line emission. Keep active handler, executable-line and debug scopes under their source-specific behavior. Compact ordinary line references through the existing first-use table writer. Validate typed record allocation using the original source, explicit destinations and replacement reads. Keep compact record instructions, release byte identity and native behavior under separate acceptance checks. [Decision evidence](validation/part-1902/full-release/README.md).

## Verify release assembly and checked record attribution from source — 2026-11-19

The existing C# assembler reads generated textual BEAM assembly, and the existing preprocessing route supplies the optional abstract companion. Track the source and companion identities in the release profile. Keep raw chunk and native function comparisons independent. In checked tuple record updates, the lowest-order changed field provides the expanded failure location. Apply specialized fallback code schedules before broader compatible frame allocation. [Evidence](validation/part-1898/full-release/README.md).

## Separate native ABI capability from VM admission — 2026-11-05

Public x86 NIF layout/descriptor/varargs capability is measured independently of
full VM admission. Keep the native-cell64 and physical-resource guards and keep
the full 32-bit loader closed while its runtime source profile is unported. Raw
nif_init execution is descriptor initialization, not a guest module load callback.
Use source-bound x64 controls and explicit x86 ABI-only/gate reports.

FreeBSD RTLD_DEFAULT requires a caller address in a known ELF object. Preserve
the native wrapper call/return frame instead of tail-jumping from CLR-generated
code. The FreeBSD 15 CLR profile selects the actual OpenSSL 3 library via the
supported version override and records distribution/runtime identity. See
[platform contract](nif-platform-portability.md).


## NIF platform ownership and macOS executable exports — 2026-11-05

Keep glibc per-runtime namespaces on x64/ARM64. Other admitted 64-bit Unix hosts
use a process-owned, target-compiled bridge and reject a second ProcessRuntime,
foreign enif providers and unsupported reviewed descriptor/reallocation loading.
For Mach-O bundles bound to the original VM executable, export the same bridge
from a small native CLR launcher. Ordinary dotnet supports explicitly linked
bridge NIFs; the launcher supports the tested unchanged OTP-linked fixture.
C# retains runtime semantics; C supplies only native ABI/OS adapters and hosting.
See [implementation and platform gates](nif-platform-portability.md).


## Current decisions

[gen_statem alternatives and constant ownership](decisions/0007-gen-statem-alternatives.md) record the module-specific user authorization, retained OTP assets, runtime reuse and finite acceptance scope.

Accepted main [PR103](https://github.com/develmax/Erlang.Net/pull/103) adds native async accounting/cancellation records. Their [complete original decisions](history/main-103-decisions/index.md) are preserved separately from the six architecture records below; bounded native controls do not establish whole statistics acceptance.

The [decision index](decisions/index.md) contains separate documents for:

- [Baseline and immutable term model](decisions/0001-baseline-and-term-model.md)
- [Runtime ownership and OTP backends](decisions/0002-runtime-and-otp-backends.md)
- [Compiler pipeline and source mapping](decisions/0003-compiler-and-source-mapping.md)
- [Evidence and compatibility](decisions/0004-evidence-and-compatibility.md)
- [Packaging, licensing and delivery](decisions/0005-packaging-and-delivery.md)
- [Pattern and closure binding scope](decisions/0006-pattern-scope.md)

Each document preserves its original decision text and identifies current interpretation and superseded assumptions. Current project instructions take precedence over historical checkpoint permissions or architecture wording. These documents do not establish that every planned compiler/runtime capability is implemented.

## Historical decisions and checkpoint records

The complete previous document is preserved in [ordered decision history](history/decisions/index.md), including all numbered architecture decisions, per-part implementation choices, acceptance records, failed attempts and pending gates. No records were deleted.

## Maintenance

Give a new architectural decision its own document with context, decision, status, consequences and evidence links. Update the index. Record implementation progress in the active [changelog](../CHANGELOG.md), and preserve superseded records with an explicit status. Keep current compatibility in the [compatibility overview](COMPATIBILITY.md).
