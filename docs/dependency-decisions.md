# Dependency and compatibility decisions

The [PR 175 file-server checks](validation/part-2748/ci-windows/README.md) load the original net_kernel image for dflag_unicode_io/1 and admit its declared crypto dependency only for that image. The probe starts no crypto services. Rebuild Erlang.Runtime and Erlang.Terms together for the internal inline payload accessor. No new production package is required.

[Part 2748](validation/part-2748/README.md) uses the Apache-2.0 OTP 29.2.1 sources, headers and original compiler images for the generated C# bodies, Core Erlang, SOFS, random state, file behaviours and process reference cases. See [generation inputs](validation/part-2748/direct-otp/README.md), [cerl attribution](validation/part-2748/cerl/README.md), [tree and clause sources](validation/part-2748/core-utilities/README.md) and [SOFS sources](validation/part-2748/sofs/README.md). Existing .NET file and timer facilities supply host operations. OTP specifies the device protocol, read-ahead, cancellation and ownership rules. System.Random cannot reproduce the exported Erlang generator state. Stream compression alone lacks the zlib reset and controlling-process contracts. The implementations use the selected runtime and its managed libraries. Native OTP tools only generate and compare test data. The pending code probe uses a guaranteed failing path and executes no initializer.

[Part 2747](validation/part-2747/README.md) uses the Apache-2.0 OTP 29.2.1 sources for erl_tracer, seq_trace, scheduler, proc_lib, kernel_refc and lists alongside the ERTS process, scheduling and allocation code. The reference installation and suite sources remain external validation inputs. The managed runtime uses the existing VM, tracing, term storage and native owner interfaces. The [allocation profiler](validation/part-2747/collections/README.md) is a separate validation executable. No profiler dependency enters the runtime. The [manifest audit](validation/part-2747/admission/README.md) records source changes and preserves the historical byte checks.

[PR 175 integration](validation/merge-pr-175/README.md) uses the repository’s existing .NET scheduler strategies, inline compiler, Roslyn integration and embedding examples from main. The runtime continues to enforce the selected backend policy. The replay scripts use Python and PowerShell standard libraries. This integration adds no third-party runtime or package dependency. The repository code remains under Apache-2.0.

[Part 2746](validation/part-2746/README.md) uses the Apache-2.0 OTP 29.2.1 stdlib sources for sets, dict, gb_trees, gb_sets, array, calendar, digraph and digraph_utils, the ERTS hash table implementation and the Windows time conversion routines as references. Generic CLR containers hide the exposed Erlang representations, equality rules, insertion order, callback order and ETS ownership. The C# implementations use existing Erlang terms, module selection, registered primitives and .NET time-zone support. The BEAM line-table recipes and guarded literal lookup reuse the runtime's process heap and identity checks. The reference suites run from the pinned checkout during validation. No new third-party runtime dependency was added.

[Part 2745](validation/part-2745/README.md) uses OTP 29.2.1 lib/stdlib/src/gen.erl, maps.erl, lib/kernel/src/kernel_refc.erl, sys_core_fold.erl and the ERTS Windows loader as behavioral references. Generic actor frameworks cannot supply the existing PID, alias, monitor and term identities. The implementations reuse those facilities, the BEAM source table and .NET encodings and Windows diagnostics. The upstream Apache-2.0 suite sources are extracted from the pinned Git tag only for comparisons. No new third-party runtime package or embedded OTP helper is required by the strict probes. For queue.erl the existing reviewed guest registration preserves term identity. A separate CLR queue would not retain the exposed Erlang tuple and list edges. The validation uses erts_debug:same/2 and the existing .NET sampling tools.

[Part 2744](validation/part-2744/README.md) reuses ProcessRuntime's process-table gate, CancellationToken and the existing staged mailbox graph. The .NET 10 BCL provides cancellation, JSON, file hashing and ordinal comparisons. An independent queue or actor framework cannot atomically order sends with this runtime's process removal. The inventory joins the existing Erlang.Tool source reader, BEAM reader and live registries. OTP's code, beam_lib and erlang modules supply the separate reference capture. The checker uses the Python standard library. No new runtime packages or redistributed third-party code.

[Part 2743](validation/part-2743/README.md) reuses the Part 2742 .NET 10 probe design and OTP escript without adding packages or license obligations.

[Part 2742](validation/part-2742/README.md) uses the existing disposal and target recheck path without new packages or licensing changes.

[Part 2741](validation/part-2741/README.md) uses the existing runtime and OTP escript for validation without new dependencies.

[Part 2740](validation/part-2740/README.md) uses the existing .NET runtime and reflection for validation only. No new dependencies were introduced.

[Part 2739](validation/part-2739/README.md) uses standard thread-local storage and existing .NET collections. Temporary stopwatch probes are excluded from production builds.

[Part 2738](validation/part-2738/README.md) plans packed offsets with managed index storage and reuses existing native slabs and allocation APIs.

[Part 2737](validation/part-2737/README.md) uses the existing allocator and collection gate for cross-slab compaction without new dependencies.

[Part 2736](validation/part-2736/README.md) uses the existing test host and process memory counters without adding dependencies.

[Part 2735](validation/part-2735/README.md) uses existing cell buffers, bounded initial collection capacities and packed destination reservations. No new dependency is required.

[Part 2734](validation/part-2734/README.md) uses existing native slabs and GCHandle ownership with no additional dependencies.

[Part 2733](validation/part-2733/README.md) reuses the existing process slabs and OTP 29.2.1 oracle. No new dependencies.

[Part 2732](validation/part-2732/README.md) uses the existing process heap, .NET collections and installed OTP 29.2.1 tools. No new packages or imported OTP source.

[Part 2731](validation/part-2731/README.md) reuses the existing Apache-2.0 process collector, BEAM interpreter and NIF loader. Windows drive-relative resolution uses System.IO.Path.GetFullPath in the existing .NET runtime. No additional package or third-party implementation was imported. The installed OTP 29.2.1 distribution served as the comparison oracle.

The explicit proplists BEAM probe supplies the pinned sets image and maps provider. Both are existing dependencies. The managed orddict path reuses lists:ukeysort/2 and the runtime callback machinery. The managed base64 codec has no external dependencies. See [Part 2701](validation/part-2701/README.md).

## Embedded C# expressions

The inline project references the SDK Roslyn assemblies and the existing Erlang parser and evaluator. The existing Interop generator expects module-level functions and List inputs. The new emitter instead accepts inline expressions and typed IEnumerable inputs. No new third-party dependency or license. Editor providers use the existing VS Code and Visual Studio SDKs.

## Release tooling and handbook rendering

The distribution tool uses the .NET 10 BCL for archive inspection, XML, JSON and process execution. The handbook renderer uses [Markdig 1.3.2](https://github.com/xoofx/markdig/tree/fc705234fa211d179ee1d5e7656b51ab99f70ca9) under BSD-2-Clause for fenced code and pipe tables with raw HTML disabled. The package metadata and net10.0 assets were inspected locally. This development-only dependency is outside PackErlang.proj and the published runtime.

## Part 2674 - Debugger color controls and NuGet symbols

Use SDK pack targets for ordinary builds and the existing NuGet.Packaging writer for generated OTP artifacts. Symbol packages have the same identity as their primary package and add no runtime dependencies.

## Part 2673 - Erlang Observer and hybrid package identity

The developer metapackage changes only its PackageId. Erlang.Net.Hybrid still references Erlang.Net.CSharp. Erlang.Otp.* identifies OTP library packages resolved by the OTP SDK. No new runtime or UI package dependency. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

Use framework named pipes restricted to the current Windows user for the VS DebugAdapterHost inspector, native WPF shell resources and the existing VS Code TreeView API. No new external runtime dependencies. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

The SDK debug templates use the new read-only process inspection API in Runtime.Core. The Visual Studio extension uses installed shell and text manager interfaces plus System.Drawing for theme selection. No new package dependency or OTP module registration. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

Reviewed Erlang.Terms, the compiler debug map, DAP adapter and existing editor hosts. Reused framework reference identity, VS editor services and VS Code APIs. No additional package or third-party implementation. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

Reviewed existing abstract forms, public table validation and SDK packing. Original Apache-2.0 C# uses System.Numerics.BigInteger from the framework. No additional library, runtime component or third-party source. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

Reviewed existing C# inference and PLT readers plus installed OTP 29.2.1 stdlib lists.erl specs for map, filter, flatmap, foldl and mapfoldl. Keep the analyzer independent with original Apache-2.0 C# and System.Text.Json. No new package, upstream code copy or runtime dependency. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

Reviewed the existing C# AnalysisCommand, Workspace, compiler forms adapter and SDK split packaging. Consulted the installed OTP 29.2.1 dialyzer_cplt implementation for version checks. Use an original Apache-2.0 implementation with .NET 10 collections, System.Text.Json, SHA-256 and same-directory temporary files. No new external dependency, OTP table reader, native runtime requirement or additional upstream code. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

Inspected Erlang.Net Document.Types, Workspace and BeamPassCompiler.AnalyzeSource (Apache-2.0), the installed OTP 29.2.1 dialyzer_succ_typings module (upstream Apache-2.0) and the .NET SDK ToolTask pipeline. Use original C# transfer functions and BCL collections, JSON and SHA-256. The existing compiler supplies EPP and lint. Dialyzer remains a validation oracle only. No new NuGet dependency or OTP source copy. The SDK includes the existing OTP license for bundled headers. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed semantic services

The editor reuses the existing internal compiler passes through friend assembly access. Its virtual source snapshot handles includes. Code generation and parse transforms stay outside the editor analysis boundary. No new runtime or package dependency.

## Part 2664 - Bundled OTP editor metadata

Generate a local catalog from the pinned OTP 29.2.1 sources, ship the retained include files and OTP license in both extensions. No new library or service dependency. Keep the editor payload out of the application runtime.

## Part 2663 - Erlang project and language services

Use the installed Visual Studio Common Project System, managed project capabilities, NuGet, Test Explorer and language client contracts. The existing compiler and .NET JSON APIs provide the shared language service. No Visual Studio binaries are distributed. Build against the installed Visual Studio 2026 SDK.

## Part 2662 - Compiler debugging and Visual Studio 2026

Use the existing EPP forms and Erlang term comparisons. The Windows VSIX references the installed Visual Studio 18 editor and shell contracts, WPF and .NET Framework 4.8 at build time. The existing Visual Studio Debug Adapter Host launches the same .NET debug host. No IDE or third-party binaries are redistributed. Original extension code is Apache-2.0.

## Part 2661 - Source debugging

Inspected the installed OTP 29.2.1 debugger int.erl interface, existing compiler lexer, .NET process context, registry and VS Code debug adapter launcher. Reuse the repository lexer, .NET streams and System.Text.Json. The adapter runs in the selected .NET host. The VS Code bridge uses the editor API and Node built-ins. No third-party debugger binaries, external services or new package dependencies.

## Part 2660 - EUnit and dotnet test for .erlproj

Test projects privately reference Microsoft.NET.Test.Sdk 17.14.1 (MIT) for VSTest hosting. The internal adapter compiles against the ObjectModel in the pinned SDK. The language SDK ships existing OTP 29.2.1 eunit.hrl and assert.hrl unchanged under Apache-2.0 with the OTP license. Original erl and erlc are optional external tools for comparison. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

Use the installed OTP 29.2.1 erl, systools and release_handler for native release metadata. The SDK supplies the repository OTP license text. The existing compiler reads application data and System.Formats.Tar plus System.IO.Compression handle archives. No new NuGet dependency. OTP tools are required only for this publication mode. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

Reused the Apache-2.0 managed ApplicationModule, SourceApplicationController, runtime process groups and existing SDK delivery of Erlang.Otp.Kernel.Managed. The local concurrent path reuses application graph traversal and uses Task.WhenAny for local request completion. The ordinary controller protocol remains available. No third-party package was added. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

The compiler parses literal application terms at build time. The generated host decodes ETF through the runtime. The task assembly maps the resulting manifest into MSBuild items. No new package or installed OTP dependency is required to build. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

Both SDKs carry Erlang.Build.Tasks from one build project. The MSBuild host supplies the framework and utilities assemblies. Custom builds can reference the standalone private package. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

The reporter uses existing restore metadata, SDK inventories and published file lengths. It introduces no runtime dependency or license change. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

The publication report shares one implementation across both SDKs. It uses the existing .NET metadata and JSON libraries without new runtime dependencies or a change to the OTP baseline. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

Both SDKs share the catalog resolver. It reads NuGet assets and text manifests with the .NET libraries already in use. No additional dependency or change to OTP licensing. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Reused MSBuild target outputs, package restore and the existing OTP JSON format. The local path index stays under obj. No new external dependencies or license changes. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

Use the existing .NET SDK NuGet restore and System.Text.Json. A private discovery graph in obj supplies manifests before the final host restore. Libraries publish declarative JSON with their package. No new runtime dependency or package feed is required. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

The build tool uses NuGet.Packaging and NuGet.Common supplied with the pinned SDK. Generated libraries depend on Erlang.Net.Runtime.Clr. The optional SDK has no application runtime assets. Preserve the shared Managed bootstrap and the OTP license material. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

Erlang.Net.Beam.Format depends on Serialization and Terms. The core uses format services for loader operations. The optional VM depends on Core. No new third-party dependency was introduced. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

SDK build tools stay private. Dynamic compiler consumers opt into Erlang.Net.Compiler. Existing notices apply. The local package catalog lists dependencies. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

Use [OTP 29.2.1](../reference-baseline.json) at 6c3c93a67d57d665c2fe204fcf587cb22eaf328f for new builds and reference checks. Keep .NET SDK 10.0.400 and the existing license terms. Preserve dated fixtures and the [frozen backend evidence](validation/part-2642/README.md) with their original provenance.

## Part 2642 - OTP candidate checks (before promotion)

The [candidate](validation/part-2642/README.md) uses the admitted OTP provider and the existing .NET tools. PCRE2 continuation codes and serialization version require explicit review. No dependency or license change accompanies the updater work.

## Part 2641 - Runtime selection and target compiler differences

Reuse the authenticated erts_internal image, TermOrder comparison stack and existing registry linker. Generic CLR ordering cannot express exact Erlang keys, signed zero or equality-only bitstring comparisons. [Diagnostic controls](validation/part-2641/README.md) use OTP beam_asm, beam_lib, beam_doc and SSA sources in isolated processes. Existing Apache-2.0 notices and dependencies remain unchanged. No replacement compiler or third-party package was added.

## Part 2640 - Full OTP upgrade rehearsal

The [Windows rehearsal](validation/part-2640/README.md) uses the admitted OTP image, existing .NET projects, Git, Python and PowerShell. Keep the alternate prebuilt compiler profile diagnostic. No new production dependency or redistribution decision.

## Part 2639 - Isolated OTP update candidate

Reuse the existing Erlang.CompilerPasses and Erlang.Tool projects under Apache-2.0 for translation and inventory. Use SDK-provided System.IO.Compression, System.Text.Json, HttpClient and SHA256 plus the existing Git executable. No additional NuGet dependency or redistributed release archive. Preserve upstream notices in the isolated candidate.

## Part 2606 - CLR profile

The validation reader uses Microsoft.Diagnostics.Tracing.TraceEvent 3.1.21 (MIT, Microsoft PerfView) to resolve EventPipe stacks offline. No shipped dependency.

## Part 2602 - Compiler atom initialization

Reuse Erlang.Net AtomNameTable, OtpBuildRules and BeamLinkedCodeReader. Derive initial names from pinned OTP 29.1.1 make_tables inputs and compile boot modules with Erlang.Net. Upstream OTP source is Apache-2.0. No new dependency or third-party project input is needed at runtime.

## Part 2601 - Release comparison

Reuse the repository C# BeamCorpus compiler, Python standard library hashing, PowerShell and the pinned upstream OTP 29.1.1 Windows archive under Apache-2.0. No new .NET library or NuGet dependency. The archived originals supply the comparison hashes. Checked-in BEAM assets alone lack complete path coverage.

## Part 2600 - Rebar3 validation

Use the Rebar3 3.28.1 compiler callback interface (Apache-2.0) for graph scheduling and the existing C# compiler for emission. MSBuild does not evaluate Rebar dependency rules. Consult OTP compile.erl and code_server.erl (Apache-2.0). Cowboy, Ranch and Cowlib (ISC), JSX (MIT) and Rebar3 are external comparison inputs only. No additional product dependency.

## Part 2598 - Windows build rules

Reviewed pinned OTP make/otp.mk.in, application makefiles, vsn.mk and configure sources (Apache-2.0). Reuse OtpMakeTargets, BCL regular expressions and embedded resources. MSBuild evaluation does not implement GNU make semantics. Read the flag-bearing subset as inert data without shell calls or a new dependency.

## Part 2597 - ASN.1 database interchange

Reviewed OTP-29.1.1 asn1_db.erl, ets.erl, disk_log.hrl and disk_log_1.erl (Apache-2.0).
Reuse the project ETF codec and session tables with .NET BinaryPrimitives and MD5 for the OTP large-record size checksum. System.Formats.Asn1 implements value encodings, not the ETS disk log format. No package added.

## Part 2596 — 2026-12-18 — Transform dependencies

Reviewed OTP 29.1.1 lib/kernel/src/error_handler.erl and code_server.erl (Apache-2.0) and the existing ModuleRegistry.LoadPreparedOnLoadAsync protocol. Reuse the registry and System.Collections.Concurrent for per-compilation pending loads. AssemblyLoadContext has no Erlang callback or publication semantics. No external dependency added.

## Part 2595 — 2026-12-18 — Build-time transform resolution

Use the existing module registry, BEAM reader and compiler worker for transforms on an explicitly supplied path. The reference is OTP 29.1.1 compile.erl transform_module and foldl_transform, with the code path ordering of code.erl (Apache-2.0). The .NET assembly loader resolves CLR assemblies and cannot resolve Erlang exports or preserve BEAM process state. Reuse System.IO for paths and bytes. No third-party package or external Erlang runtime is needed for this path.

For ASN.1, System.Formats.Asn1 provides encoders and readers. Generating Erlang codecs, headers and compiler attributes requires the OTP schema compiler. Reuse the compiler translator, mailbox, term support and private virtual files with the OTP 29.1.1 ASN.1 sources and runtime templates (Apache-2.0). A stack of pending list heads implements constructor recursion in the translator without increasing the CLR stack. The Windows build adapter reads the pinned target recipes, including their original notices, using System.IO and regular expressions. MSBuild does not evaluate GNU Make syntax.

External comparison inputs stay in the ignored work directory. JSX v3.1.0 (MIT), Ranch 2.2.0 and Cowlib 2.14.0 (ISC) are independent test subjects. No implementation code or generated images from these libraries ship in Erlang.Net.

## Part 2593 — 2026-12-18 — Translate the compiler closure at development time

Reviewed the existing C# emitter, managed parser, source translator, BEAM runtime, ETF and zlib integration, and the installed Windows OTP compiler as a development oracle. The handwritten emitter duplicated lowering decisions and differed on branch joins, guard facts, closure lifetimes and stack allocation. Reused the project parser and term infrastructure for the source translator, the existing host/runtime and pinned compression implementation. The release and ordinary BEAM entry points use translated OTP preprocessing, parsing, lint, optimization, allocation, validation and assembly. The generator needs the pinned source inputs during regeneration. Compiling an ordinary Erlang file from the checked-in implementation requires no external OTP compiler.

The [104 input identities](validation/part-2593-compiler-passes/translation/origins.json) trace to OTP-29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5` and six corresponding Windows distribution inputs. Retained upstream copyright and attribution under the [Apache-2.0 option](../licenses/OTP-LICENSE.txt). The BER helpers also carry the source attribution. SDK Roslyn, the in-project style checker and the existing OTP development oracle suffice. No new package, external compiler service or library backend registration was introduced. [Regeneration](../tools/Compiler/Erlang.CompilerPasses/README.md) and [scope](validation/part-2593-compiler-passes/README.md).

## Part 2592 — 2026-12-17 — Reproduce the merged compact compiler

Reused the in-tree C# BeamCorpus, readiness and runtime harnesses. Pinned OTP 29.1.1 compiler sources and ERTS provide comparison evidence under the existing upstream notices. No additional .NET package or runtime dependency was needed.

Part 2591 checked OTP 29.1.1 beam_ssa_pre_codegen and beam_ssa_codegen at ad05823719d77c8faee87348ea39513d4e2f99c5 under Apache-2.0. Reuse the C# projection interval scan, post-kill move scheduling and construction heap combination. No external allocator, compiler package or new runtime dependency. [Validation](validation/part-2591-frame-repair/README.md).

Part 2590 inspected pinned erl_comment_scan and the relevant epp encoding reader. The managed scanner elects Apache-2.0 and retains upstream notices. It reuses the OTP-compatible string and file/logging boundaries rather than introducing a dependency or copying a BEAM. The compiler reuses the BEAM interpreter and direct emitter. [Scoped validation](validation/part-2590-merl-transform/README.md).

Part 2589 compared the Apache-2.0 OTP 29.1.1 beam_ssa_pre_codegen find_yregs_is and beam_ssa_codegen prefer_xregs with the existing C# value identities and register preservation logic. Reused BeamFrameValueLiveness and the branch writer without additional dependencies. [Validation](validation/part-2589-yregs/README.md).

Part 2588 compared the Apache-2.0 OTP 29.1.1 beam_ssa_codegen register preferences and beam_ssa_pre_codegen live intervals with the existing .NET value intervals. Reused BeamProjectionFlow and the compact frame writer, with no new library dependency. [Validation](validation/part-2588-projections/README.md).

Part 2587 compared the Apache-2.0 OTP 29.1.1 beam_ssa_codegen X preferences and beam_ssa_pre_codegen register reservation with the existing .NET value intervals. Reused BeamProjectionFlow and the compact frame writer, with no new library dependency. [Validation](validation/part-2587-roots/README.md).

Part 2586 compared the Apache-2.0 OTP 29.1.1 beam_ssa_codegen heap analysis and compact allocation encoding with the existing .NET heap scan. Extended BeamCompactReader and BeamCompactWriter usage within the existing optimizer, with no new library dependency. [Validation](validation/part-2586-heap/README.md).

Part 2585 reviewed OTP 29.1.1 beam_ssa_pre_codegen and beam_ssa_codegen under Apache-2.0. The existing C# BeamFrameValueLiveness, BeamProjectionFlow, branch effects and compact writer already expose the required interval and register operations. Reused those components without a new package or runtime dependency. [Validation](validation/part-2585-frame-values/README.md).

Part 2584 inspected the Apache-2.0 OTP 29.1.1 beam_ssa_dead, beam_ssa_opt and beam_ssa_pre_codegen passes. Reused BeamProjectionFlow, the leaf frame allocator and .NET collections. Existing C# liveness and interference analysis can validate machine operands after SSA lowering. No additional package, copied BEAM or license change. [Validation](validation/part-2584-match-retries/README.md).

Part 2529 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_bsm, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2529-positioned-fields/README.md).

Part 2528 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_dead (combine_eqs), beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2528-tagged-prefix-calls/README.md).

Part 2527 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_bsm, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2527-cursor-inputs/README.md).

Part 2526 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_bsm, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2526-binary-prefix-fold/README.md).

Part 2525 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type (simplify), beam_ssa_pre_codegen (place_frames, find_yregs, reserve_yregs, linear_scan) and beam_ssa_codegen (setup_args). No new dependency. [Validation](validation/part-2525-field-sequence/README.md).

Part 2524 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types (types, copy_list), beam_ssa_type (simplify), beam_jump. No new dependency. [Validation](validation/part-2524-producer-spines/README.md).

Part 2523 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen, beam_jump (remove_unused_labels), beam_clean. No new dependency. [Validation](validation/part-2523-terminal-mapper-lines/README.md).

Part 2522 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type (simplify), beam_jump (remove_unused_labels), beam_clean. No new dependency. [Validation](validation/part-2522-generator-exits/README.md).

Part 2521 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core (lc_tq1), beam_core_to_ssa (letrec_local_function, new_fun_name), beam_ssa_type. No new dependency. [Validation](validation/part-2521-nested-mapper/README.md).

Part 2520 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen (live_intervals, reserve_regs, linear_scan, expire_active), beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2520-projected-list-cursors/README.md).

Part 2519 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen (place_frames and find_yregs), beam_ssa_codegen (setup_args), beam_trim and beam_asm. No new dependency. [Validation](validation/part-2519-mapper-calls/README.md).

Part 2518 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt (ssa_opt_sink), beam_ssa_pre_codegen (place_frames and find_yregs), beam_ssa_codegen (setup_args), beam_trim. No new dependency. [Validation](validation/part-2518-mapped-spine/README.md).

Part 2517 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen (place_frames and find_yregs), beam_ssa_codegen (setup_args), beam_trim. No new dependency. [Validation](validation/part-2517-byte-arms/README.md).

Part 2516 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen (place_frames and find_yregs), beam_ssa_codegen (setup_args), beam_trim. No new dependency. [Validation](validation/part-2516-length-arms/README.md).

Part 2515 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types (types for length), beam_ssa_type (infer_success_type and infer_type), beam_ssa_opt and beam_jump. No new dependency. [Validation](validation/part-2515-length-paths/README.md).

Part 2514 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa (select_cons), beam_ssa_pre_codegen (place_frames, find_yregs), beam_ssa_codegen (setup_args), beam_trim and beam_ssa_type. No new dependency. [Validation](validation/part-2514-cons-arms/README.md).

Part 2513 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen (place_frames, find_yregs), beam_ssa_codegen (setup_args), beam_trim and beam_ssa_opt. No new dependency. [Validation](validation/part-2513-projected-arms/README.md).

Part 2512 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa (get_match, new_vars, uexpr and atomic_list_vars) and beam_ssa_codegen. No new dependency. [Validation](validation/part-2512-projection-captures/README.md).

Part 2511 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen (setup_args, order_moves), beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2511-dynamic-tail-cycles/README.md).

Part 2510 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt (ssa_opt_sink), beam_ssa_pre_codegen (find_yregs and linear_scan), beam_ssa_codegen. No new dependency. [Validation](validation/part-2510-pair-lifetimes/README.md).

Part 2509 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core (right_assoc), beam_ssa_dead (combine_eqs), beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2509-guard-chains/README.md).

Part 2508 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen (find_yregs, turn_yregs, linear_scan), beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2508-projected-list/README.md).

Part 2507 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_ssa_type, beam_ssa_opt, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2507-discarded-protection/README.md).

Part 2506 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and v3_core. No new dependency. [Validation](validation/part-2506-call-result-join/README.md).

Part 2505 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2505-shared-fields/README.md).

Part 2504 reuses the C# register and control flow planners following Apache-2.0 OTP v3_kernel, beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2504-keyed-field/README.md).

Part 2503 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen, beam_trim and beam_block. No new dependency. [Validation](validation/part-2503-alternative-kills/README.md).

Part 2502 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2502-branch-reader/README.md).

Part 2501 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2501-lifted-bindings/README.md).

Part 2500 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_jump. No new dependency. [Validation](validation/part-2500-prefix-result/README.md).

Part 2499 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_jump. No new dependency. [Validation](validation/part-2499-nested-predicate/README.md).

Part 2498 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_pre_codegen and beam_jump. No new dependency. [Validation](validation/part-2498-nested-reference/README.md).

Part 2497 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt (ssa_opt_no_reuse), beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2497-projected-prefix/README.md).

Part 2496 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2496-caught-payload/README.md).

Part 2495 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2495-mapped-suffix/README.md).

Part 2494 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_ssa_opt (ssa_opt_sink), beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2494-checked-generator/README.md).

Part 2493 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2493-retained-apply/README.md).

Part 2492 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2492-retained-builder/README.md).

Part 2491 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen (setup_args and opt_move_to_x0), beam_block and beam_trim. No new dependency. [Validation](validation/part-2491-branch-effects/README.md).

Part 2490 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen (place_frames), beam_ssa_type, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2490-guarded-conversion/README.md).

Part 2489 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2489-retired-messages/README.md).

Part 2488 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2488-length-choice/README.md).

Part 2487 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2487-projected-calls/README.md).

Part 2486 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen place_frames, find_yregs, live_intervals and beam_ssa_codegen. No new dependency. [Validation](validation/part-2486-dead-spills/README.md).

Part 2485 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt and beam_ssa_codegen. No new dependency. [Validation](validation/part-2485-branch-lists/README.md).

Part 2484 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2484-projected-reads/README.md).

Part 2483 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen prefer_xregs, beam_block and beam_trim. No new dependency. [Validation](validation/part-2483-saved-list-tests/README.md).

Part 2482 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2482-filtered-rows/README.md).

Part 2481 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2481-joined-choices/README.md).

Part 2480 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2480-carried-mapping/README.md).

Part 2479 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2479-projected-trim/README.md).

Part 2478 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2478-branch-results/README.md).

Part 2477 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2477-bif-products/README.md).

Part 2476 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2476-retained-list-arguments/README.md).

Part 2475 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2475-keyed-modules/README.md).

Part 2474 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_trim. No new dependency. [Validation](validation/part-2474-inherited-errors/README.md).

Part 2473 reuses the C# register and control flow planners following Apache-2.0 OTP beam_types, beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_trim. No new dependency. [Validation](validation/part-2473-record-options/README.md).

Part 2472 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_bsm, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_throw. No new dependency. [Validation](validation/part-2472-binary-columns/README.md).

Part 2471 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2471-tagged-bits/README.md).

Part 2470 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_bsm, beam_ssa_pre_codegen, beam_ssa_codegen and beam_ssa_throw. No new dependency. [Validation](validation/part-2470-mode-scans/README.md).

Part 2469 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2469-projected-series/README.md).

Part 2468 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2468-shared-key-guards/README.md).

Part 2467 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2467-terminal-fields/README.md).

Part 2466 reuses the C# register and control flow planners following Apache-2.0 OTP beam_bounds, beam_ssa_type, beam_types and beam_ssa_codegen. No new dependency. [Validation](validation/part-2466-divided-ranges/README.md).

Part 2465 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_types, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2465-guarded-codes/README.md).

Part 2464 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_types and beam_ssa_codegen. No new dependency. [Validation](validation/part-2464-offset-argument/README.md).

Part 2463 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_jump. No new dependency. [Validation](validation/part-2463-outgoing-values/README.md).

Part 2462 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_trim. No new dependency. [Validation](validation/part-2462-branch-products/README.md).

Part 2461 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2461-mapped-sequences/README.md).

Part 2460 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2460-projected-products/README.md).

Part 2459 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2459-column-tails/README.md).

Part 2458 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2458-saved-products/README.md).

Part 2457 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type (simplify_update_record), beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2457-record-replacements/README.md).

Part 2456 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2456-predicate-scans/README.md).

Part 2455 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2455-mapped-captures/README.md).

Part 2454 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2454-projected-calls/README.md).

Part 2453 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2453-excluded-keys/README.md).

Part 2452 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_types and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2452-tuple-list-omission/README.md).

Part 2451 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2451-list-products/README.md).

Part 2450 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2450-arity-products/README.md).

Part 2449 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt (ssa_opt_tail_literals), beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2449-tail-success/README.md).

Part 2448 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2448-tagged-products/README.md).

Part 2447 reuses the C# register and control flow planners following Apache-2.0 OTP sys_core_fold, beam_ssa_opt and beam_ssa_codegen. No new dependency. [Validation](validation/part-2447-constructor-runs/README.md).

Part 2446 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt and beam_ssa_codegen. No new dependency. [Validation](validation/part-2446-tuple-inputs/README.md).

Part 2445 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_call_types and beam_ssa_opt. No new dependency. [Validation](validation/part-2445-proven-tail-guards/README.md).

Part 2444 reuses the C# register and control flow planners following Apache-2.0 OTP sys_core_fold, beam_ssa_opt and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2444-arm-constants/README.md).

Part 2443 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_bool and beam_ssa_codegen. No new dependency. [Validation](validation/part-2443-predicate-references/README.md).

Part 2442 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen, beam_jump and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2442-shared-columns/README.md).

Part 2441 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2441-apply-frames/README.md).

Part 2440 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2440-rebuilt-pairs/README.md).

Part 2439 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2439-local-selector/README.md).

Part 2438 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2438-setup-delivery/README.md).

Part 2437 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2437-watched-exit/README.md).

Part 2436 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2436-callback-replies/README.md).

Part 2435 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2435-wrapped-options/README.md).

Part 2434 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_recv, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2434-typed-mail/README.md).

Part 2433 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2433-pending-answers/README.md).

Part 2432 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2432-visit-counters/README.md).

Part 2431 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2431-retained-routes/README.md).

Part 2430 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2430-caught-groups/README.md).

Part 2429 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2429-dual-marker/README.md).

Part 2428 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2428-mail-columns/README.md).

Part 2427 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2427-fold-columns/README.md).

Part 2426 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2426-joined-columns/README.md).

Part 2425 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_block. No new dependency. [Validation](validation/part-2425-guarded-callbacks/README.md).

Part 2424 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2424-remote-columns/README.md).

Part 2423 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2423-singleton-alternatives/README.md).

Part 2422 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_core_to_ssa, beam_ssa_codegen and beam_asm. No new dependency. [Validation](validation/part-2422-projected-order/README.md).

Part 2421 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_trim. No new dependency. [Validation](validation/part-2421-nested-envelopes/README.md).

Part 2420 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2420-guarded-record-forward/README.md).

Part 2419 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2419-retained-columns/README.md).

Part 2418 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2418-excluded-columns/README.md).

Part 2417 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2417-finite-projection/README.md).

Part 2416 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_ssa_opt and beam_jump. No new dependency. [Validation](validation/part-2416-grouped-record-fold/README.md).

Part 2415 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_ssa_opt and beam_jump. No new dependency. [Validation](validation/part-2415-pair-accumulator/README.md).

Part 2414 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2414-nested-lookups/README.md).

Part 2413 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2413-mapped-pairs/README.md).

Part 2412 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2412-projected-fields/README.md).

Part 2411 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2411-record-aliases/README.md).

Part 2410 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2410-captured-difference/README.md).

Part 2409 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2409-guarded-rows/README.md).

Part 2408 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2408-pair-flow/README.md).

Part 2407 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2407-saved-closure/README.md).

Part 2406 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_bsm, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2406-nested-cells/README.md).

Part 2405 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2405-membership-projection/README.md).

Part 2404 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2404-difference-dispatch/README.md).

Part 2403 reuses the C# register and control flow planners following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen, beam_trim and lists. No new dependency. [Validation](validation/part-2403-key-append/README.md).

Part 2402 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, sys_core_fold, beam_core_to_ssa, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2402-singleton-traversals/README.md).

Part 2401 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2401-timed-monitor/README.md).

Part 2400 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2400-protected-pairs/README.md).

Part 2399 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and lists. No new dependency. [Validation](validation/part-2399-collection-dispatch/README.md).

Part 2398 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_trim and beam_ssa_type. No new dependency. [Validation](validation/part-2398-tuple-append/README.md).

Part 2397 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2397-recursive-map-fields/README.md).

Part 2396 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2396-nested-map-defaults/README.md).

Part 2395 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2395-receive-map-guards/README.md).

Part 2394 reuses the C# register and control flow planners following Apache-2.0 OTP beam_types, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2394-map-value-joins/README.md).

Part 2393 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2393-nested-map-paths/README.md).

Part 2392 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2392-recursive-mailbox/README.md).

Part 2391 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2391-tagged-effects/README.md).

Part 2390 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_recv, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2390-monitor-joins/README.md).

Part 2389 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2389-guarded-cursor/README.md).

Part 2388 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2388-counted-queue/README.md).

Part 2387 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2387-field-proofs/README.md).

Part 2386 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2386-notified-products/README.md).

Part 2385 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2385-fallback-lifetimes/README.md).

Part 2384 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2384-projected-map/README.md).

Part 2383 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2383-finite-retry/README.md).

Part 2382 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2382-length-continuations/README.md).

Part 2381 reuses the C# register and control flow planners following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_codegen and beam_jump. No new dependency. [Validation](validation/part-2381-disjoint-payloads/README.md).

Part 2380 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core lc_tq, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2380-protected-append/README.md).

Part 2379 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2379-protected-sources/README.md).

Part 2378 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2378-protected-calls/README.md).

Part 2377 reuses the C# register and control flow planners following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2377-projected-return/README.md).

Part 2376 reuses the C# register and control flow planners following Apache-2.0 OTP v3_core, beam_core_to_ssa, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2376-nested-rows/README.md).

Part 2375 uses the C# frame, move and message construction planners following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_block. No new dependency. [Validation](validation/part-2375-map-watch/README.md).

Part 2374 uses the C# frame, move and message construction planners following Apache-2.0 OTP erl_bifs, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2374-send-continuations/README.md).

Part 2373 uses the C# atom dispatch, move and message construction planners following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2373-product-sends/README.md).

Part 2372 extends the C# tuple worklist and construction planner following Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2372-receive-product-returns/README.md).

Part 2371 shares the direct send planner and existing wait edges following Apache-2.0 OTP beam_ssa_recv, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2371-projected-replies/README.md).

Part 2370 reuses existing typed operands and frame writes following Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2370-measured-arguments/README.md).

Part 2369 reuses AttributeLiteral, the compiler walk and existing substitution following Apache-2.0 OTP beam_ssa_opt and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2369-dominating-literals/README.md).

Part 2368 reuses mask bounds, type joins, binary construction, exception handling and beam_trim following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2368-protected-resources/README.md).

Part 2367 reuses counter bounds, binary construction, tuple projection and exception handling following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2367-indexed-conversion/README.md).

Part 2366 reuses range proofs, binary construction and reply projections following Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2366-reversed-pairs/README.md).

Part 2365 reuses literal dispatch, frame allocation and ordered argument moves following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2365-prefix-columns/README.md).

Part 2364 reuses guarded argument proofs, tuple arity dispatch and mailbox comparisons following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2364-mailbox-paths/README.md).

Part 2363 reuses closed call enumeration, mask fixed points and field projection following Apache-2.0 OTP beam_bounds, beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2363-paired-masks/README.md).

Part 2362 reuses term ordering, literal selection and binary construction following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2362-normalized-fields/README.md).

Part 2361 reuses reply analysis, frame allocation and saved argument moves following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2361-reply-retries/README.md).

Part 2360 reuses integer range normalization, binary segment packing and record tests following Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2360-bounded-requests/README.md).

Part 2359 reuses binary segment packing and literal dispatch following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2359-projected-binaries/README.md).

Part 2358 reuses terminal construction plans, binary fold segments and the local call walk following Apache-2.0 OTP beam_ssa_destructive_update, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2358-receive-accumulator/README.md).

Part 2357 reuses terminal construction plans following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2357-protected-values/README.md).

Part 2356 reuses the entry fixed point and ordered moves following Apache-2.0 OTP beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2356-guarded-inputs/README.md).

Part 2355 reuses record proofs and terminal case frames following Apache-2.0 OTP beam_core_to_ssa and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2355-column-branches/README.md).

Part 2354 reuses record proofs and literal dispatch following Apache-2.0 OTP beam_core_to_ssa and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2354-record-selector/README.md).

Part 2353 reuses the shared-return pass following Apache-2.0 OTP beam_jump share_1 and eliminate_fallthroughs. No new dependency. [Validation](validation/part-2353-tag-returns/README.md).

Part 2352 reuses the frame planner following Apache-2.0 OTP beam_ssa_pre_codegen reserve_yregs and beam_ssa_opt filter_gc_deflocs. No new dependency. [Validation](validation/part-2352-live-projections/README.md).

Part 2351 reuses the compiler list analysis following Apache-2.0 OTP beam_call_types copy_list, lists_fold_type_1 and beam_ssa_type. No new dependency. [Validation](validation/part-2351-cons-branches/README.md).

Part 2350 reuses the terminal planner following Apache-2.0 OTP beam_ssa_opt partition_deflocs, filter_deflocs and filter_gc_deflocs. No new dependency. [Validation](validation/part-2350-field-destinations/README.md).

Part 2349 reuses the deferred tuple field planner following Apache-2.0 OTP beam_ssa_opt is_on_stack and filter_gc_deflocs. No new dependency. [Validation](validation/part-2349-retained-tuple-arguments/README.md).

Part 2348 reuses RecordExpressions.Create with erl_expand_records record_inits field order, the terminal planner and BEAM reader following Apache-2.0 OTP beam_ssa_opt and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2348-delayed-call-fields/README.md).

Part 2347 reuses the closure writer and branch planner following Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type and beam_ssa_pre_codegen. No new dependency. [Validation](validation/part-2347-projected-closure-inputs/README.md).

Part 2346 reuses the arithmetic register planner and writer following Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2346-bitwise-result-registers/README.md).

Part 2345 reuses the safe BIF catalog, tagged tuple reader and integer type table following Apache-2.0 OTP beam_ssa_codegen, beam_jump and beam_core_to_ssa. No new dependency. [Validation](validation/part-2345-guard-entry-order/README.md).

Part 2344 reuses decoded registers and the call argument scheduler following Apache-2.0 OTP beam_ssa_codegen prefer_xregs and setup_args. No new dependency. [Validation](validation/part-2344-copied-tuple-arguments/README.md).

Part 2343 reuses recursive list mapper extraction and generator exits following Apache-2.0 OTP v3_core and sys_core_fold. No new dependency. [Validation](validation/part-2343-list-send-effects/README.md).

Part 2342 reuses the late instruction reader and register writer following Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_trim. No new dependency. [Validation](validation/part-2342-tuple-projection-lifetimes/README.md).

Part 2341 reuses private entry facts and linear frame trimming following Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2341-recursive-map-inputs/README.md).

Part 2340 reuses frame ownership, list-tail liveness and the boolean result catalog following Apache-2.0 OTP beam_ssa_pre_codegen, beam_call_types and beam_ssa_type. No new dependency. [Validation](validation/part-2340-frameless-guard-inputs/README.md).

Part 2339 reuses the existing tuple projection order pass and compact operand writer following Apache-2.0 OTP beam_ssa_opt and beam_ssa_pre_codegen. No dependency change. [Validation](validation/part-2339-independent-tail-fields/README.md).

Part 2338 reuses the existing record proof and projection flow following Apache-2.0 OTP beam_ssa_type and beam_types. No dependency change. [Validation](validation/part-2338-record-callers/README.md).

Part 2337 reuses closure capture analysis, tuple state proofs, error arms and frame code following OTP beam_core_to_ssa, beam_types, beam_ssa_pre_codegen and beam_ssa_codegen under Apache-2.0. No dependency change. [Validation](validation/part-2337-selected-closures/README.md).

Part 2336 reuses guard BIF resolution, argument reconstruction, caller analysis and tuple emission following OTP beam_ssa_type, beam_ssa_throw, beam_ssa_codegen and beam_jump under Apache-2.0. No dependency change. [Validation](validation/part-2336-signed-slice-options/README.md).

Part 2335 reuses compiler callback proofs, tuple emission and frame code following OTP beam_types, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim under Apache-2.0. No dependency change. [Validation](validation/part-2335-slice-producers/README.md).

Part 2334 reuses private caller analysis, bit segment emission and protected arguments following OTP beam_ssa_destructive_update and beam_ssa_codegen under Apache-2.0. No dependency change. [Validation](validation/part-2334-writable-binary-folds/README.md).

Part 2333 reuses compiler term folding, protected calls, argument lists and frame code following OTP beam_ssa_pre_codegen and beam_ssa_codegen under Apache-2.0. No dependency change. [Validation](validation/part-2333-protected-arguments/README.md).

Part 2332 reuses compiler term folding, size operations, match commands and frame code following OTP v3_core, beam_ssa_bc_size, beam_ssa_bsm and beam_ssa_destructive_update under Apache-2.0. No dependency change. [Validation](validation/part-2332-fixed-binary-generators/README.md).

Part 2331 reuses expression rewriting, fresh bindings and reachability following OTP sys_core_inline and cerl_trees under Apache-2.0. No dependency change. [Validation](validation/part-2331-inline-generators/README.md).

Part 2330 reuses tuple arity dispatch, catch lowering and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2330-protected-zip-loops/README.md).

Part 2329 reuses tuple arity dispatch, catch lowering and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2329-protected-cursor-joins/README.md).

Part 2328 reuses tuple return analysis, register moves and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2328-retained-tuple-appends/README.md).

Part 2327 reuses recursive call-site evidence, register arithmetic and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2327-partitioned-cons-rows/README.md).

Part 2326 reuses tuple analysis, call-copy cycles, register arithmetic and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2326-masked-list-cursors/README.md).

Part 2325 reuses tuple analysis, local call resolution and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2325-tagged-list-continuations/README.md).

Part 2324 reuses call-site analysis, list type facts and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2324-caught-reason-selection/README.md).

Part 2323 reuses call-site analysis, list type facts and heap reservation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2323-counted-head-selection/README.md).

Part 2322 reuses call-site analysis, entry type facts and register trimming against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2322-measured-call-arguments/README.md).

Part 2321 reuses the measured loop entry proof for parameter forwarding against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2321-forwarded-length-bounds/README.md).

Part 2320 reuses ordinary call resolution and conditional branch emitters against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2320-measured-list-offsets/README.md).

Part 2319 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2319-eager-predicate-loops/README.md).

Part 2318 reuses closed pattern folding, tagged selection and paired call results against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2318-tuple-list-dispatch/README.md).

Part 2317 reuses the exhaustive literal result visitor and failure emitter against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2317-nested-maybe-results/README.md).

Part 2316 reuses record matching, atom selection and ordinary call resolution against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2316-maybe-list-continuations/README.md).

Part 2315 reuses closure environment analysis, record proof and guarded boolean calls against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2315-sibling-closure-lists/README.md).

Part 2314 reuses record shape readers, checked calls and frame tail emission against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2314-delayed-record-reads/README.md).

Part 2313 reuses finite atom flow, tuple return proof and arity dispatch against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2313-closed-guard-directions/README.md).

Part 2312 reuses literal pattern analysis, type proofs and tuple projection helpers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2312-literal-record-fields/README.md).

Part 2311 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_types:lub/2, beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2311-record-stack-joins/README.md).

Part 2310 reuses incoming record and function proofs, typed calls and the record update header against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2310-record-callback-dispatch/README.md).

Part 2309 reuses spawn checks, declared fun registration and receive edges against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2309-captured-receive-tails/README.md).

Part 2308 reuses guard and BIF resolution, record shape proofs and paired tuple analysis against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2308-projected-record-pairs/README.md).

Part 2307 reuses typed tag tests, tuple reconstruction, case failures and record updates against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2307-nested-tagged-alternatives/README.md).

Part 2306 reuses tuple shape proofs, pair construction and frame tails against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2306-tuple-result-flow/README.md).

Part 2305 reuses tuple tests, parallel moves, literal append folding and frame tails against Apache-2.0 OTP sys_core_fold, beam_ssa_pre_codegen, beam_block and beam_trim. No dependency change. [Validation](validation/part-2305-trimmed-arguments/README.md).

Part 2304 reuses tuple tests, parallel moves, cons construction and frame tails against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2304-tuple-field-lists/README.md).

Part 2303 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2303-guarded-state-traversal/README.md).

Part 2302 reuses record expansion, closure allocation, call emission and shared reporting against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2302-reported-callbacks/README.md).

Part 2301 reuses record parsing, tuple dispatch, typed arithmetic and boolean result proofs against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2301-depth-walk/README.md).

Part 2300 reuses record proofs, arity selection, frame trimming and final instruction ownership checks against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_alias, beam_ssa_destructive_update and beam_trim. No dependency change. [Validation](validation/part-2300-nested-state-fallback/README.md).

Part 2299 reuses event record parsing, tuple arity dispatch, call result proofs and closure allocation against Apache-2.0 OTP beam_core_to_ssa, beam_call_types, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2299-recursive-record-visitors/README.md).

Part 2298 reuses closed result proofs, dictionary access, arithmetic, tuple and map emitters against Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_trim. No dependency change. [Validation](validation/part-2298-record-map-lifetimes/README.md).

Part 2297 reuses cardinality checks, callback operands and trim emission against Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_opt and beam_trim. No dependency change. [Validation](validation/part-2297-fold-remainder/README.md).

Part 2296 reuses map operations, closure allocation and record ownership analysis against Apache-2.0 OTP sys_core_fold, beam_call_types, beam_ssa_type and beam_ssa_destructive_update. No dependency change. [Validation](validation/part-2296-map-fold-edges/README.md).

Part 2295 reuses record expansion, temporary bindings and terminal instruction decoding against Apache-2.0 OTP cerl_inline, erl_expand_records, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2295-record-products/README.md).

Part 2294 reuses entry argument moves, tuple result analysis and record tests against Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2294-take-edges/README.md).

Part 2293 reuses BeamTargetedInlining, RecordExpressions and closed result analysis against Apache-2.0 OTP cerl_inline, erl_expand_records, beam_ssa_type and beam_ssa_codegen. No dependency change. [Validation](validation/part-2293-release-inlining/README.md).

Part 2292 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2292-joined-projections/README.md).

Part 2291 reuses closure entries, call-site enumeration and throw stack proofs against Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_ssa_throw. No dependency change. [Validation](validation/part-2291-callback-tables/README.md).

Part 2290 reuses tuple selection, frame trimming, tuple result analysis and record updates against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2290-tagged-streams/README.md).

Part 2289 reuses tuple selection, input scheduling, throw stack analysis and append lowering against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2289-retained-call-arguments/README.md).

Part 2288 reuses ordered selection, local caller analysis, throw stack analysis and list construction against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2288-nested-character-scans/README.md).

Part 2287 reuses ordered cursor intervals, literal selection and accumulator input proofs against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2287-guarded-character-scans/README.md).

Part 2286 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2286-state-dispatch/README.md).

Part 2285 reuses field planning, protected calls, record updates and tuple arity selection against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2285-protected-record-updates/README.md).

Part 2284 reuses the record result proof, field reader and constructor expansion against Apache-2.0 OTP lists, beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2284-guarded-replies/README.md).

Part 2283 reuses the record proof, parallel move scheduler and fixed apply planner against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2283-record-exits/README.md).

Part 2282 reuses the argument constructor planner, exception branches and nested tuple selection against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2282-protected-choices/README.md).

Part 2281 reuses closed caller enumeration, closure environments and existing monitor instructions against Apache-2.0 OTP beam_ssa_recv, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2281-signal-choices/README.md).

Part 2280 reuses monitor reply planning, captured closure emission and closed BIF resolution against Apache-2.0 OTP beam_ssa_recv, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2280-monitored-return/README.md).

Part 2279 reuses ordered command selection, record updates and closed BIF resolution against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2279-option-rows/README.md).

Part 2278 reuses ordered selectors, call argument construction and branch frames against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2278-tagged-effects/README.md).

Part 2277 reuses local caller enumeration, fixed bit matching and branch frames against Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2277-counted-tails/README.md).

Part 2276 reuses local caller enumeration, ordered map keys and branch frames against Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2276-checked-carriers/README.md).

Part 2275 reuses the projection liveness, cold failure relocation and delayed product planning against Apache-2.0 OTP beam_call_types, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2275-delayed-input-products/README.md).

Part 2274 reuses the list, map, tuple and tail call emitters against Apache-2.0 OTP beam_call_types, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2274-list-apply-alternatives/README.md).

Part 2273 reuses the call graph, closure writer, integer range and trim emitters against Apache-2.0 OTP beam_call_types, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2273-captured-reductions/README.md).

Part 2272 reuses the arity dispatch, atom selection, record updates and exception writers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_jump and beam_z. No dependency change. [Validation](validation/part-2272-variant-continuations/README.md).

Part 2271 reuses the arity dispatch, atom selection, predicate analysis and receive writers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2271-receive-route-columns/README.md).

Part 2270 reuses the alias analysis, checked entry types, try frames and message generation against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2270-protected-tail-entry/README.md).

Part 2269 reuses the closure allocation, capture analysis, atom selection and private call proofs against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_type, beam_core_to_ssa and beam_ssa_codegen. No dependency change. [Validation](validation/part-2269-spawn-wait-lifetimes/README.md).

Part 2268 reuses the record field writers, successful result facts, call resolution and trim costs against Apache-2.0 OTP beam_ssa_pre_codegen, beam_call_types, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2268-record-use-order/README.md).

Part 2267 reuses the tuple checks, record writers and emitted call-edge ownership analysis against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_alias, beam_ssa_destructive_update and beam_ssa_codegen. No dependency change. [Validation](validation/part-2267-nested-variant-rows/README.md).

Part 2266 reuses the entry guards, joined argument facts and the stack liveness proof against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_codegen and beam_jump. No dependency change. [Validation](validation/part-2266-guarded-effect-joins/README.md).

Part 2265 reuses the arity dispatch, private call analysis and frame trimming against Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2265-receive-columns/README.md).

Part 2264 reuses the tuple projection and cold failure writers against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_jump. No dependency change. [Validation](validation/part-2264-projected-pair-exits/README.md).

Part 2263 reuses the list, closure and frame writers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2263-list-column-lifetimes/README.md).

Part 2262 reuses the record test, tuple projection, frame trim and record update writers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2262-shared-record-continuations/README.md).

Part 2261 reuses the atom matrix, tuple projection, checked record update and cold failure writers against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No dependency change. [Validation](validation/part-2261-tagged-field-updates/README.md).

Part 2260 reuses frame interval mapping, checked tuple writes and framed tails against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2260-retained-tuple-roots/README.md).

Part 2259 reuses frame root numbering, safe imports and the line table writer. Apache-2.0 OTP beam_ssa_pre_codegen turn_yregs, beam_ssa_codegen call_line and order_moves, beam_ssa_opt and erl_bifs are the references. No dependency change. [Validation](validation/part-2259-saved-constructor-inputs/README.md).

Part 2258 reuses argument moves, typed map fields and saved call operands. Apache-2.0 OTP beam_ssa_pre_codegen place_frames and reserve_xregs and beam_ssa_codegen guide branch placement and register use. No dependency change. [Validation](validation/part-2258-terminal-lookups/README.md).

Part 2257 reuses private call analysis, binary match commands, record projections and literal elimination. Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide the changes. No new dependency. [Validation](validation/part-2257-offset-scans/README.md).

Part 2256 reuses closure allocation, function reference interning and record construction with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2256-callback-options/README.md).

Part 2255 reuses exact tests, stack record updates and tuple arity selection with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2255-continuation-rows/README.md).

Part 2254 reuses head comparisons, closed selections, stack record projections and closure allocation with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2254-guarded-streams/README.md).

Part 2253 reuses local call analysis, record projections, existing closure targets and frame emission. Apache-2.0 OTP beam_ssa_type, beam_ssa_recv, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide the changes. No new dependency. [Validation](validation/part-2253-correlated-dispatch/README.md).

Part 2252 reuses private argument analysis, function application and tuple projections with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2252-counted-transfers/README.md).

Part 2251 reuses private argument analysis, receive helpers and tuple projections with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2251-deferred-transfers/README.md).

Part 2250 reuses closed result analysis, closure allocation and tuple projections with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2250-closed-result-edges/README.md).

Part 2249 reuses map reads, record projections, and frame trimming with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen, beam_ssa_bsm and beam_trim as references. No dependency change. [Validation](validation/part-2249-binary-state-choices/README.md).

Part 2248 reuses map reads, record projections, and frame trimming with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2248-shared-state-writes/README.md).

Part 2247 reuses ordered argument moves, literal dictionary reads, and map emission with Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2247-protected-effects/README.md).

Part 2246 reuses structural map analysis, tail argument ordering and map emission with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2246-variant-map-transfers/README.md).

Part 2245 reuses structural map analysis, tail argument ordering and map emission with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2245-nested-map-transfers/README.md).

Part 2244 reuses the existing AST rewrite and binding analysis against Apache-2.0 OTP sys_core_fold as references. No dependency change. [Validation](validation/part-2244-private-bindings/README.md).

Part 2243 reuses binary entry facts and binary command emission with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2243-shared-prefix/README.md).

Part 2242 reuses integer operand and binary command emission with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2242-dynamic-suffix/README.md).

Part 2241 reuses closed argument and fixed tuple analysis with Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen as references. No dependency change. [Validation](validation/part-2241-measured-list-folds/README.md).

Part 2240 reuses map default lowering and frame slot compaction with Apache-2.0 OTP sys_core_fold, beam_ssa_pre_codegen and beam_trim as references. No dependency change. [Validation](validation/part-2240-map-continuations/README.md).

Part 2239 reuses call-site and integer result proofs with Apache-2.0 OTP beam_ssa_pre_codegen, beam_call_types and beam_ssa_type as references. No dependency change. [Validation](validation/part-2239-clamped-sizes/README.md).

Part 2238 reuses size BIF emission and checked projections with Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_ssa_type as references. No dependency change. [Validation](validation/part-2238-guarded-sizes/README.md).

Part 2237 extends direct frame emission, tuple proofs and stack relocation against Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency change. [Validation](validation/part-2237-measured-products/README.md).

Part 2236 reuses list entry analysis, throw stack proofs and stack slot relocation against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_type and beam_ssa_codegen. No dependency change. [Validation](validation/part-2236-caught-list-folds/README.md).

Part 2235 reuses record tests, integer floor normalization and outgoing tuple emission against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_type and beam_ssa_codegen. No dependency change. [Validation](validation/part-2235-guarded-record-alternatives/README.md).

Part 2234 reuses record proofs, counter ranges and direct update emission against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_type and beam_ssa_codegen. No dependency change. [Validation](validation/part-2234-forwarded-record-updates/README.md).

Part 2233 reuses local entry range checks, projected list proofs and direct emission against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_type and beam_ssa_codegen. No dependency change. [Validation](validation/part-2233-numbered-list-branches/README.md).

Part 2232 reuses the direct emitter and existing TrimLinearStackFrames with Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim as references. No new dependency. [Validation](validation/part-2232-caught-pairs/README.md).

Part 2231 extends fixed tuple proofs and record alias emission against Apache-2.0 OTP beam_ssa_type, beam_core_to_ssa and beam_ssa_codegen. No dependency change. [Validation](validation/part-2231-tagged-transfers/README.md).

Part 2230 reuses EventRecord, parallel moves and match failure emitters against Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_core_to_ssa. No new dependency. [Validation](validation/part-2230-record-carriers/README.md).

Part 2229 reuses compact operand writers, tuple analysis and late scheduling against Apache-2.0 OTP beam_ssa_pre_codegen reserve_xregs and beam_ssa_codegen. No dependency change. [Validation](validation/part-2229-outgoing-tuples/README.md).

Part 2228 reuses decoded compact operands, shared returns and late frame scheduling against Apache-2.0 OTP beam_ssa_codegen prefer_xregs and beam_jump. No dependency change. [Validation](validation/part-2228-live-entry-copies/README.md).

Part 2227 reuses fixed tuple analysis, record projection, branch calls and protected cleanup against Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2227-partitioned-replies/README.md).

Part 2226 reuses record proofs, closure capture, call lowering and trim emission against pinned Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2226-protected-record-folds/README.md).

Part 2225 reuses ReadCallArgumentConstructions, entry facts and callback emission against pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2225-projected-callbacks/README.md).

Part 2224 reuses ProperListEntryFacts, decoded instructions and compact register writing against pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency. [Validation](validation/part-2224-cons-send-inputs/README.md).

Part 2223 reuses NumericComparisonBif, stack allocation and call lowering against pinned Apache-2.0 OTP beam_ssa_bool, beam_ssa_type and beam_ssa_codegen. No new dependency. [Validation](validation/part-2223-comparison-effects/README.md).

Part 2222 reuses HasOnlyLocalCalls, HasProvenRecordInput, closure capture analysis and compact instruction decoding against pinned Apache-2.0 OTP beam_ssa_alias, beam_ssa_destructive_update and beam_ssa_codegen. No new dependency. [Validation](validation/part-2222-record-transfers/README.md).

Part 2221 reuses ForwardGcBifCallArguments, stack copy checks and the compact operand writer against pinned Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen beam_block and beam_trim. No new dependency. [Validation](validation/part-2221-short-lived-call-results/README.md).

Part 2220 reuses ProperListEntryFacts, RemoveProtectedEntryArgumentReloads and SortOutgoingStackLoads against pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2220-captured-pair-facts/README.md).

Part 2219 reuses ReadPartialCallCopies, IndependentCallMoveOrder and SortOutgoingStackLoads against pinned Apache-2.0 OTP beam_ssa_codegen, beam_block and beam_trim. No new dependency. [Validation](validation/part-2219-stack-call-scheduling/README.md).

Part 2218 reuses HasProvenRecordInput, EmitKnownMapDefault and EmitDeclaredFunctionReference against pinned Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2218-record-map-folds/README.md).

Part 2217 reuses ReadSelectedRecordAlias, EmitGeneralClosure and EmitStackRecordUpdate against pinned Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2217-record-fold-branches/README.md).

Part 2216 reuses WriteCallArgumentCycle, tuple dominance checks and register encoding against pinned Apache-2.0 OTP beam_ssa_codegen:break_up_cycle. No new dependency. [Validation](validation/part-2216-tail-copy-cycles/README.md).

Part 2215 reuses IsExhaustiveLocalBooleanSelector and EmitClosedListFilter against pinned Apache-2.0 OTP beam_ssa_type and beam_trim. No new dependency. [Validation](validation/part-2215-captured-filter-frames/README.md).

Part 2214 reuses BuildRecursiveMapping and EmitMappingEnd with pinned Apache-2.0 OTP v3_core:lc_tq and beam_call_types:types for maps:to_list/1. No new dependency. [Validation](validation/part-2214-nested-map-generators/README.md).

Part 2213 reuses C# CollectMoveChains and stack operand decoding. Apache-2.0 OTP beam_ssa_pre_codegen:turn_yregs and beam_ssa_codegen:order_moves guide slot numbering and copy order. No new dependency. [Validation](validation/part-2213-entry-closure-arguments/README.md).

Part 2212 reuses C# return graph traversal, frame ownership, predecessor edges and call emitters. Apache-2.0 OTP beam_ssa_codegen and beam_trim guide projection sinking and the distinction between kills and dead slots. No new dependency. [Validation](validation/part-2212-last-stack-argument/README.md).

Part 2211 reuses C# return graph traversal, frame ownership, predecessor edges and call emitters. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_trim guide projection sinking and the distinction between kills and dead slots. No new dependency. [Validation](validation/part-2211-pair-case-continuations/README.md).

Part 2210 reuses the C# call proof, guard interval reader, projection and heap emitters. Apache-2.0 OTP beam_ssa_type, beam_ssa_opt and beam_ssa_pre_codegen guide entry domains and frame lifetimes. No new dependency. [Validation](validation/part-2210-private-state-scans/README.md).

Part 2209 reuses the C# return graph, column binder and stack emitter. Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt and beam_ssa_pre_codegen guide prefix grouping, projection sinking and frame placement. No new dependency. [Validation](validation/part-2209-projected-tail-calls/README.md).

Part 2208 reuses the C# integer bounds, call graph proofs, binary matcher and stack emitter. Apache-2.0 OTP v3_core, sys_core_fold, beam_ssa_type and beam_ssa_pre_codegen guide constant admission and input facts. No new dependency. [Validation](validation/part-2208-ordered-scan-guards/README.md).

Part 2207 reuses C# entry analysis, field emission, tuple projection and late frame compaction. Pinned Apache-2.0 OTP beam_bounds, beam_call_types, beam_ssa_pre_codegen and beam_ssa_codegen guide range and liveness proofs. No dependency added. [Validation](validation/part-2207-masked-input-ranges/README.md).

Part 2206 reuses the C# closed comprehension planner, type table, guard partition and stack management. Apache-2.0 OTP v3_core, beam_ssa_bc_size, beam_ssa_bsm, beam_ssa_type and beam_types guide the two lifted loops, cursor ownership and serialized ranges. No new dependency. [Validation](validation/part-2206-dynamic-segments/README.md).

Part 2205 reuses the C# constant bits reader, local call proof, binary matcher and stack emitter. Apache-2.0 OTP v3_core, sys_core_fold, beam_ssa_type and beam_ssa_pre_codegen guide constant admission and input facts. No new dependency. [Validation](validation/part-2205-closed-scalar-domains/README.md).

Part 2204 reuses the C# bit matcher, cursor writer, constant evaluator and terminal closure pass. Apache-2.0 OTP beam_ssa_pre_codegen, beam_types and beam_ssa_codegen guide positions, bounds and operand order. No new dependency. [Validation](validation/part-2204-fixed-codec-positions/README.md).

Part 2203 uses existing call-site analysis, bytecode writers and SDK collections. Pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen guide call and guard selection. No new dependency. [Validation](validation/part-2203-checked-product-dispatch/README.md).

Part 2202 uses existing call-site analysis, bytecode writers and SDK collections. Pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen guide call and guard selection. No new dependency. [Validation](validation/part-2202-guarded-type-proofs/README.md).

Part 2201 reuses C# call-site proofs, stack move ordering, tuple emitters and SDK collections. Pinned Apache-2.0 OTP beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim guide the implementation. No new dependency. [Validation](validation/part-2201-checked-list-producers/README.md).

Part 2200 reuses C# stack ownership, ordered calls, projection flow and SDK collections. The pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim provide the comparison algorithms. No added dependency. [Validation](validation/part-2200-record-guard-forwarding/README.md).

Part 2199 reuses C# record proofs, event projections, ordered moves and guarded tuple checks. Pinned Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_codegen, beam_trim and beam_ssa_pre_codegen guide the implementation. No new dependency. [Validation](validation/part-2199-protected-callback-selection/README.md).

Part 2198 reuses C# linear stages, typed returns, ordered moves and tuple checks. Pinned Apache-2.0 OTP beam_ssa_opt, beam_ssa_type, beam_ssa_codegen, beam_trim and beam_ssa_pre_codegen guide the implementation. No new dependency. [Validation](validation/part-2198-selected-call-lifetimes/README.md).

Part 2197 reuses C# entry facts, protected dispatch, tuple checks and range propagation. Pinned Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_codegen, beam_trim and beam_ssa_pre_codegen guide the implementation. No new dependency. [Validation](validation/part-2197-guarded-effect-ranges/README.md).

Part 2196 reuses C# entry ranges, closed exit analysis, projection liveness, frame emission and mailbox code. Pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen, beam_trim, beam_jump and beam_ssa_pre_codegen guide the implementation. No new dependency. [Validation](validation/part-2196-list-entry-lifetimes/README.md).

Part 2195 reuses C# entry facts, recursive list tails, move scheduling and frame liveness. Pinned Apache-2.0 OTP beam_types, beam_call_types, beam_ssa_type, beam_ssa_codegen and beam_ssa_pre_codegen guide the implementation. No new dependency. [Validation](validation/part-2195-filtered-call-frames/README.md).

Part 2194 reuses C# constructor folding, alias guards, list mappers and source-located match failures. Pinned Apache-2.0 OTP v3_core, beam_ssa_type, beam_call_types, beam_ssa_opt, beam_ssa_pre_codegen and beam_jump guide the implementation. No new dependency. [Validation](validation/part-2194-checked-list-producers/README.md).

Part 2193 reuses C# receive markers, constructed maps, try handlers and recursive producer proofs. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_codegen, beam_ssa_recv, erl_expand_records, beam_call_types, beam_ssa_pre_codegen, beam_jump and beam_trim guide the implementation. No new dependency. [Validation](validation/part-2193-protected-receive-edges/README.md).

Part 2192 reuses C# structural proofs, tuple guards, map emission and closure capture analysis. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_codegen, beam_call_types, beam_ssa_pre_codegen, beam_jump and beam_trim guide the implementation. No new dependency. [Validation](validation/part-2192-keyed-list-guards/README.md).

Part 2191 reuses C# closure analysis, call edges, map checks and the two-arity selector. Pinned Apache-2.0 OTP cerl_inline, beam_core_to_ssa, beam_ssa_codegen, beam_call_types, beam_ssa_pre_codegen, beam_jump and beam_trim guide the implementation. No new dependency. [Validation](validation/part-2191-cons-arity-dispatch/README.md).

Part 2190 reuses the C# closure capture analysis, existing ordinal assignment and type guards. Pinned Apache-2.0 OTP compile, cerl_inline kill_id_anns and beam_core_to_ssa uexpr guide residual identities. No new dependency. [Validation](validation/part-2190-residual-closure-names/README.md).

Part 2189 reuses the C# entry call planner, constant binding checks and ordered register moves. Pinned Apache-2.0 OTP beam_ssa_opt shrink_try and beam_ssa_codegen cg_try guide lifetime and landing register choices. No new dependency. [Validation](validation/part-2189-protected-entry-values/README.md).

Part 2188 reuses C# local call worklist, terminal carrier reuse, entry guards and frame trimmer and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_core_to_ssa and beam_trim guide disjoint tests, product types and continuation frames. No new dependency. [Validation](validation/part-2188-guarded-application-calls/README.md).

Part 2187 reuses C# register classification, tuple-shape analysis, call chains and the existing frame trimmer and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_core_to_ssa and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2187-checked-pair-projections/README.md).

Part 2186 reuses C# call argument chains for both direct emission and late register moves and SDK collections. Apache-2.0 OTP beam_ssa_opt redundant_br and beam_ssa_codegen order_moves guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2186-independent-call-inputs/README.md).

Part 2185 reuses C# closed-pattern extraction, entry call planning and exact term comparisons and SDK collections. Apache-2.0 OTP beam_ssa_opt redundant_br and beam_core_to_ssa guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2185-redundant-branches/README.md).

Part 2184 reuses C# tagged call groups, constant folding, frame assignment and tuple arity proofs and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_core_to_ssa, sys_core_fold and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2184-tagged-call-columns/README.md).

Part 2183 reuses C# guard lowering, receive markers, argument ordering and tuple construction and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2183-guarded-service-calls/README.md).

Part 2182 reuses C# map iterator lowering, acquisition cleanup, arity proofs and callback dispatch and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, sys_core_fold and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2182-stateful-callbacks/README.md).

Part 2181 reuses C# handler lowering, constant folding, entry proofs and callback dispatch and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, sys_core_fold and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2181-checked-continuations/README.md).

Part 2180 reuses C# cleanup and call emission, entry proofs, callback dispatch and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2180-cleanup-intervals/README.md).

Part 2179 reuses C# argument construction, entry proofs, callback dispatch and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide projection lifetimes, register moves and continuation frames. No new dependency. [Validation](validation/part-2179-guarded-arguments/README.md).

Part 2178 reuses C# capture analysis, record expansion, checked tuple calls and SDK collections. Apache-2.0 OTP erl_expand_records, v3_core, beam_ssa_codegen, beam_ssa_type and beam_trim guide fun identity, result checking, type proofs and frame assignment. No new dependency. [Validation](validation/part-2178-record-closures/README.md).

Part 2177 reuses C# ordered call moves, record projections, bit match commands and SDK collections. Apache-2.0 OTP beam_ssa_opt, beam_ssa_codegen, beam_ssa_bsm, beam_call_types and beam_block guide projection lifetimes, cursor reuse, typed operands and move scheduling. No new dependency. [Validation](validation/part-2177-length-fields/README.md).

Part 2176 reuses direct C# lifetime plans, ordered moves, record analyses, typed operands and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_recv, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_trim guide selective receive, frame assignment, type encoding and trimming. No new dependency. [Validation](validation/part-2176-map-mailbox/README.md).

Part 2175 reuses the C# emitter, typed operands, closure conversion, closed call analysis and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide record projection, range facts, register assignment and stack trimming. No new library. [Validation](validation/part-2175-record-transformations/README.md).

Part 2174 reuses the C# emitter, record and list analysis, range checks, bit syntax unit inference and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide branch ordering, type facts, call lifetimes and frame trimming. No new library. [Validation](validation/part-2174-ber-record-columns/README.md).

Part 2173 reuses the C# emitter, integer and prefix dispatch, typed operands, closed call analysis and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_codegen and beam_jump guide prefix trees, range facts, register assignment and shared returns. No new library. [Validation](validation/part-2173-typed-literal-cases/README.md).

Part 2172 reuses C# closure construction, entry proofs, branch emitters, list lowering and SDK collections. Pinned Apache-2.0 OTP beam_call_types, beam_ssa_codegen, beam_block, beam_ssa_pre_codegen, beam_trim, beam_z and v3_core guide callback type annotations, saved arguments, stack planning, lines and comprehensions. No new library. [Validation](validation/part-2172-forwarded-columns/README.md).

Part 2171 reuses the C# emitter, integer dispatch, constructor planner, closed call analysis and SDK collections. Pinned Apache-2.0 OTP v3_core, beam_ssa_type, beam_ssa_alias, beam_ssa_pre_codegen and beam_jump guide range proofs, update ownership, register assignment and shared returns. No new library. [Validation](validation/part-2171-column-guards/README.md).

Part 2170 reuses the C# emitter, register allocator, shared constructor planner and SDK collections. Pinned Apache-2.0 OTP sys_core_inline, v3_core, beam_ssa_type, beam_ssa_pre_codegen and beam_trim guide substitutions, binary ownership and frame planning. No new library. [Validation](validation/part-2170-inline-reductions/README.md).

Part 2169 reuses the C# emitter, register allocator, reachability graph and SDK collections. Pinned Apache-2.0 OTP yecc, sys_core_fold, beam_clean, beam_ssa_type and beam_ssa_pre_codegen guide reductions, entry facts and frame planning. No new library. [Validation](validation/part-2169-parser-stacks/README.md).

Part 2168 reuses the C# emitter, register allocator, cursor graph and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_type and beam_jump guide guard order, argument slots, projected list facts and literal moves. No new library. [Validation](validation/part-2168-partition-folds/README.md).

Part 2167 reuses the C# emitter, register allocator, cursor graph and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_destructive_update and beam_ssa_codegen guide guard order, frame layout, alias checks and local continuations. No new library. [Validation](validation/part-2167-state-columns/README.md).

Part 2166 reuses the C# emitter, register allocator, cursor graph and SDK collections. Pinned Apache-2.0 OTP beam_ssa, beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_bsm and beam_types guide failure order, cursor restoration and unit annotations. No new library. [Validation](validation/part-2166-ber-cursors/README.md).

Part 2165 reuses the C# emitter, register allocator, cursor graph and SDK collections. Pinned Apache-2.0 OTP beam_ssa, beam_core_to_ssa, beam_ssa_pre_codegen, beam_trim and beam_jump guide failure order, slot reuse and early trimming. No new library. [Validation](validation/part-2165-guard-prefixes/README.md).

Part 2164 reuses the C# emitter, register allocator, cursor graph and SDK collections. Pinned Apache-2.0 OTP beam_ssa, beam_core_to_ssa, beam_ssa_pre_codegen, beam_trim and beam_jump guide failure order, slot reuse and early trimming. No new library. [Validation](validation/part-2164-terminal-projections/README.md).

Part 2163 reuses the C# emitter, class tests, option mappers and SDK collections. Pinned Apache-2.0 OTP wxe.hrl, beam_core_to_ssa, beam_ssa_codegen, beam_jump and beam_block guide guard factoring and register movement. No new library. [Validation](validation/part-2163-overload-guards/README.md).

Part 2162 reuses the C# emitter, register, range, binary and tuple helpers and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_codegen and beam_jump guide literal grouping, packed keys, live inputs and exit order. No new library. [Validation](validation/part-2162-singleton-columns/README.md).

Part 2161 reuses the C# emitter, register, range, binary and tuple helpers and SDK collections. Pinned Apache-2.0 OTP beam_call_types, beam_ssa_type, beam_ssa_codegen, beam_ssa_pre_codegen and beam_trim guide literal key propagation, byte units, live slots and failure order. No new library. [Validation](validation/part-2161-guarded-scans/README.md).

Part 2160 reuses the direct C# emitter, frame ownership, record projection and map iterator helpers and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide register reservation, tuple projection, join order and list cursors. No new library. [Validation](validation/part-2160-projected-lists/README.md).

Part 2159 reuses the direct C# emitter, frame input tracking, alias and record proofs and list generator planning and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide projection placement, map cardinality, closure captures and list traversal. No new library. [Validation](validation/part-2159-checked-servers/README.md).

Part 2158 reuses the direct C# emitter, fixed tuple results, interval comparisons and protected continuation helpers and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide context propagation, paired returns, list traversals and stack observation. No new library. [Validation](validation/part-2158-paired-scanners/README.md).

Part 2157 reuses the direct C# emitter, entry type facts, callback frames and protected lookup helpers and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide register initialization, relational inference, protected mapping and list traversals. No new library. [Validation](validation/part-2157-guarded-map-folds/README.md).

Part 2156 reuses the direct C# emitter, entry type facts, callback frames and record ownership helpers and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide call arguments, list length ranges, shared exits and record updates. No new library. [Validation](validation/part-2156-map-continuations/README.md).

Part 2155 reuses the direct C# emitter, tuple match, projection and stack helpers, exact tests and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide guard placement, protected regions, shared exits and tuple projections. No new library. [Validation](validation/part-2155-guarded-projections/README.md).

Part 2154 reuses the direct C# emitter, match, projection and stack helpers, closure ordering and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and beam_ssa_opt guide closure placement, generator facts, binary contexts and tuple projections. No new library. [Validation](validation/part-2154-closure-generators/README.md).

Part 2153 reuses the direct C# emitter, match, projection and stack helpers, closure ordering and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types, beam_trim and diameter_exprecs guide record dispatch, generated locations, live ranges and tuple projections. No new library. [Validation](validation/part-2153-record-matrices/README.md).

Part 2152 reuses the direct C# emitter, match, projection and stack helpers, closure ordering and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_trim guide option trees, receive domains, live ranges and tuple projections. No new library. [Validation](validation/part-2152-ordered-projections/README.md).

Part 2151 reuses the direct C# emitter, match, projection and stack helpers, closure ordering and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_trim guide match retries, capture order, live ranges and relocation. No new library. [Validation](validation/part-2151-checked-dispatch/README.md).

Part 2150 reuses the direct C# emitter, projection flow, frame initialization, register shuffle, list, record and closure facilities and SDK collections. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_trim guide guard placement, argument copies and slot reuse. No new library. [Validation](validation/part-2150-checked-receivers/README.md).

Part 2149 reuses the existing direct C# emitter, entry facts, typed register encoding, closure extraction, list dispatch, frame and trim facilities, and SDK collections. Pinned Apache-2.0 OTP v3_core, beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_trim guide native entry flags, failure labels, projected field liveness and binary units. No new library. [Validation](validation/part-2149-prefix-guards/README.md).

Part 2148 reuses the direct emitter, existing frame trim planner, tuple read scheduling, guard and type writer, and SDK collections. Pinned Apache-2.0 OTP cerl_inline, beam_core_to_ssa, beam_ssa_opt, beam_ssa_pre_codegen, beam_types, beam_ssa_codegen, beam_clean and beam_trim guide definition order, type bounds and lifetimes. No new dependency. [Validation](validation/part-2148-callback-streams/README.md).

Part 2147 reuses the direct compiler, lexical closure planning, local call graph and BEAM type writer. Pinned Apache-2.0 OTP v3_core, beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen guide definition order, map and tuple facts, callback safety and frame placement. No new dependency. [Validation](validation/part-2147-closure-rows/README.md).

Part 2146 reuses C# capture analysis, call resolution, match commands and register allocation. Apache-2.0 OTP beam_ssa_throw, beam_ssa_type, beam_kernel_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide handler scopes, type proofs and allocation. No new dependency. [Validation](validation/part-2146-guarded-cursors/README.md).

Part 2145 reuses C# capture analysis, call resolution, record expansion and register allocation. Apache-2.0 OTP erl_expand_records, beam_ssa_type, beam_kernel_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide record defaults, type proofs and allocation. No new dependency. [Validation](validation/part-2145-protected-inputs/README.md).

Part 2144 reuses C# capture analysis, call resolution, receive lowering and register allocation. Apache-2.0 OTP sys_core_fold, cerl_inline, beam_kernel_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide callback expansion, selective receive and allocation. No new dependency. [Validation](validation/part-2144-protected-folds/README.md).

Part 2143 reuses C# capture analysis, call resolution, receive lowering and register allocation. Apache-2.0 OTP sys_core_fold, cerl_inline, beam_kernel_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide callback expansion, selective receive and allocation. No new dependency. [Validation](validation/part-2143-predicate-closures/README.md).

Part 2142 reuses BeamSourceReachability, C# register scheduling, record and generator emission, and release template analysis. Apache-2.0 OTP beam_ssa_bool, beam_ssa_opt, beam_ssa_alias, beam_ssa_pre_codegen, beam_types and beam_trim guide guard folding, range propagation, ownership and frame layout. No new dependency. [Validation](validation/part-2142-guard-branches/README.md).

Part 2141 uses the existing C# closure, register, clause, source-line and list planners. Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen, beam_ssa_codegen, beam_types and beam_block guide structural facts, live ranges and move order. No dependency added. [Validation](validation/part-2141-core-guards/README.md).

Part 2140 reuses the C# generator, label, frame and arithmetic planners. Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_block, beam_jump, beam_z and beam_dict guide helper order, Y loads and scoped locations. No dependency added. [Validation](validation/part-2140-list-cursors/README.md).

Part 2139 reuses C# branch, range, capture, entry proof and list construction code. Apache-2.0 OTP beam_core_to_ssa, beam_ssa_type, beam_ssa_pre_codegen, beam_trim and beam_asm guide reverse helper order, branch bounds, slot lifetimes and type entries. No package added. [Validation](validation/part-2139-typed-loops/README.md).

Part 2138 reuses the C# inline planner, tuple, record, map and list facts. Pinned Apache-2.0 OTP cerl_inline, beam_call_types, beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and genop.tab guide call cost, result proofs, selection and raw_raise. No dependency added. [Validation](validation/part-2138-tuple-matrix/README.md).

Part 2137 reuses C# lifted bodies, entry proofs, match and receive emission. Pinned Apache-2.0 OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim inform traversal, lifetimes and failure handling. No dependency added. [Validation](validation/part-2137-captured-callbacks/README.md).

Part 2136 reuses existing C# bit matching, record and arithmetic emission. Reference algorithms come from Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2136-byte-matrix/README.md).

Part 2135 reuses C# tuple tests, source-ordered arithmetic, entry call planning and record updates. Reference algorithms come from Apache-2.0 OTP beam_core_to_ssa, beam_ssa_opt, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2135-nested-selection/README.md).

Part 2134 reuses C# float operands, entry calls, tuple construction and mailbox helpers. Reference algorithms come from Apache-2.0 OTP beam_bounds, beam_ssa_opt, beam_ssa_recv, beam_ssa_codegen and genop.tab. No new dependency. [Validation](validation/part-2134-numeric-state/README.md).

Part 2133 reuses the C# private entry analysis, byte predicate, floating register allocator and projected call planner. Reference algorithms come from Apache-2.0 OTP beam_types, beam_call_types, beam_ssa_opt, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2133-binary-ranges/README.md).

Part 2132 reuses C# record tests, the call argument planner, exact key ordering, range trimming and the literal reader with its external function factory. Reference algorithms come from Apache-2.0 OTP erl_parse, v3_core, beam_ssa_opt, beam_ssa_codegen and beam_trim. No new dependency. [Validation](validation/part-2132-record-projections/README.md).

Part 2131 extends existing C# closure emission, call construction, checked pair scheduling and throw analysis. Pinned Apache-2.0 OTP beam_bounds, beam_ssa_throw, beam_ssa_opt, beam_ssa_pre_codegen and beam_ssa_codegen provide the algorithms. No new dependency. [Validation](validation/part-2131-closed-callbacks/README.md).

Part 2130 extends the existing C# liveness graph, entry facts, list lowering and frame trimming. Pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen, beam_block and beam_trim guide the constraints. No new dependency. [Validation](validation/part-2130-projection-lifetimes/README.md).

Part 2129 reused the local C# emitter, BeamCorpus and pinned Apache-2.0 OTP diagnostics. No new library or production code. [Validation](validation/part-2129-connected-windows-gate/README.md).

Part 2128 reused C# frame scheduling, call proofs and type encoding against pinned Apache-2.0 cerl_inline, beam_ssa_type, beam_ssa_pre_codegen and beam_trim. No dependency added. [Validation](validation/part-2128-source-range-folds/README.md).

Part 2127 reused C# record proofs, closure capture ordering and list constructors with pinned Apache-2.0 beam_ssa_type, beam_ssa_pre_codegen and beam_trim. No dependency added. [Validation](validation/part-2127-checked-header-folds/README.md).

Part 2126 reused C# pattern, record, type and call utilities with pinned Apache-2.0 beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim. No dependency added. [Validation](validation/part-2126-message-dispatch/README.md).

Part 2125 reused the C# entry facts, call emitter and tuple helpers against pinned Apache-2.0 beam_ssa_pre_codegen, beam_ssa_type and beam_trim. No new dependency. [Validation](validation/part-2125-guarded-service-calls/README.md).

Part 2124 reused the in-tree C# entry facts and emitter against pinned Apache-2.0 beam_ssa_type, beam_call_types and beam_ssa_pre_codegen. No package added. [Validation](validation/part-2124-local-result-domains/README.md).

Part 2123 extends in-tree C# ProperListEntryFacts and AtomDomain. Pinned Apache-2.0 beam_ssa_type and beam_call_types supply the argument join and list copy rules. No new package. [Validation](validation/part-2123-closed-list-domains/README.md).

Part 2122 reused the in-tree C# closure emitter, guard and tuple checks, register moves and floating-point helpers. Pinned Apache-2.0 beam_ssa_pre_codegen, beam_ssa_type and beam_ssa_codegen supplied the ordering and proof rules. No additional library. [Validation](validation/part-2122-utilization-joins/README.md).

Part 2121 reused the in-tree C# call resolver, tuple alias analysis, record emitter and operand type table. OTP 29.1.1 beam_ssa_pre_codegen, beam_trim, beam_ssa_type and beam_call_types under Apache-2.0 informed the implementation. No external dependency. [Validation](validation/part-2121-checked-call-results/README.md).

Part 2120 reuses C# record and closure emission plus frame ownership analysis. Pinned Apache-2.0 OTP beam_ssa_opt, beam_ssa_pre_codegen and beam_trim guide projection placement and slot reuse. No new dependencies. [Validation](validation/part-2120-delayed-record-fields/README.md).

Part 2119 reuses the C# tagged tests, tuple dispatch, record update and frame helpers. Pinned Apache-2.0 OTP v3_core, beam_ssa_pre_codegen and beam_trim guide matching and lifetimes. No new dependency. [Validation](validation/part-2119-shared-tuple-branches/README.md).

Part 2118 uses the existing decoded operand stream, helper planner and C# tuple writer. The Apache-2.0 OTP beam_ssa_pre_codegen linear scan, beam_ssa_opt sinking and beam_ssa_codegen argument order guide the changes. No new dependency. [Validation](validation/part-2118-short-lived-operands/README.md).

Part 2117 reuses the C# recursive helper planner, operand writer and decoded instruction stream. Pinned OTP compiler sources under Apache-2.0 guide placement, liveness and trim. No new dependency. [Validation](validation/part-2117-recursive-call-lifetimes/README.md).

Part 2116 reuses entry guard emission and comprehension dominance with pinned Apache-2.0 OTP beam_call_types and beam_ssa_type rules. No dependency was added. [Validation](validation/part-2116-mapped-field-proofs/README.md).

Part 2115 reuses the C# dominance analysis and recursive cons emitter with pinned Apache-2.0 OTP beam_ssa_type and beam_types. No dependency was added. [Validation](validation/part-2115-cons-element-proofs/README.md).

Part 2114 reuses C# recursive list planning, sibling numbering and lexical captures with pinned Apache-2.0 OTP v3_core lc_tq1. No dependency was added. [Validation](validation/part-2114-sibling-generators/README.md).

Part 2113 reuses C# entry projection and liveness analysis with the pinned Apache-2.0 OTP beam_ssa_pre_codegen frame and Y register rules. No dependency was added. [Validation](validation/part-2113-aliased-entry-lists/README.md).

Part 2112 reuses C# tuple proofs and the existing cycle writer following the pinned Apache-2.0 OTP beam_ssa_codegen order_moves and break_up_cycle. No new dependency was added. [Validation](validation/part-2112-projected-tail-frames/README.md).

Part 2111 reuses the existing C# list emitter, literal normalization and call resolution. The pinned Apache-2.0 OTP v3_core safe_list and is_safe guide evaluation order. No dependency was added. [Validation](validation/part-2111-safe-list-heads/README.md).

Part 2110 reuses existing .NET frame ownership, argument cycles and slot liveness for post-call closures. The pinned Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen supply the reference. No dependency was added. [Validation](validation/part-2110-closure-argument-lifetimes/README.md).

Part 2109 reuses C# frame ownership and trim liveness and uses the pinned Apache-2.0 OTP beam_trim and the fixed send operands as reference. No dependency was added. [Validation](validation/part-2109-owned-heap-trim/README.md).

Part 2108 reuses C# local call result inference and preserves that fact over nonclobbering tuple projections. The pinned Apache-2.0 OTP beam_ssa_type and beam_call_types describe the source type and its annotation. No dependency was added. [Validation](validation/part-2108-atom-through-projection/README.md).

Part 2107 reuses the keyfind result proof, control-flow index and comparison encoder. The pinned Apache-2.0 OTP beam_call_types supplies the atom-or-tuple result. No dependency was added. [Validation](validation/part-2107-keyfind-continuation/README.md).

Part 2106 reuses the existing entry comparison and direct arithmetic emitters. Pinned Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen supply liveness and return placement. No dependency was added. [Validation](validation/part-2106-guarded-arithmetic-return/README.md).

Part 2105 uses the existing expression emitter and the delay-only wait_timeout layout from pinned Apache-2.0 OTP. The checked .NET BEAM receiver model supports X operands for this wait without a mailbox matcher. No dependency was added. [Validation](validation/part-2105-delay-timeout-register/README.md).

Part 2104 extends the C# disjoint frame planner and reuses its control-flow and stack ownership checks. The pinned Apache-2.0 OTP beam_ssa_pre_codegen supplies the dominance rule for frame placement. No dependency was added. [Validation](validation/part-2104-disjoint-guard-chain/README.md).

Part 2103 reuses the C# comparison annotator and control-flow index, following the pinned Apache-2.0 OTP beam_call_types and beam_ssa_type success facts. No dependency was added. [Validation](validation/part-2103-numeric-guard-dominance/README.md).

Part 2102 reuses the C# local argument flow and float heap encoder, following the pinned Apache-2.0 OTP beam_ssa_type and beam_ssa_codegen. No dependency was added. [Validation](validation/part-2102-closed-float-input/README.md).

Part 2101 reuses the C# tuple construction and operand preparation with the pinned Apache-2.0 OTP frame and liveness rules. No dependency was added. [Validation](validation/part-2101-retained-callback-field/README.md).

Part 2100 reuses the C# membership, projection and heap encoders and the pinned Apache-2.0 OTP frame and liveness rules. No dependency was added. [Validation](validation/part-2100-checked-tuple-leaf/README.md).

Part 2099 reuses the C# cons continuation and pinned Apache-2.0 OTP frame and liveness rules for computed zip rows. No dependency was added. [Validation](validation/part-2099-zipped-row-frame/README.md).

Part 2098 reuses the C# comparison, float and tail-call emitters with the pinned Apache-2.0 OTP frame criteria. No dependency was added. [Validation](validation/part-2098-frameless-division-closure/README.md).

Part 2097 reuses the C# zip helper and local definition ordering with pinned Apache-2.0 OTP v3_core zip semantics. No dependency was added. [Validation](validation/part-2097-tuple-list-zip/README.md).

Part 2096 reuses the C# recursive list helper and lexical capture scan with the pinned Apache-2.0 OTP v3_core generator semantics. No dependency was added. [Validation](validation/part-2096-discarded-tuple-effects/README.md).

Part 2095 reuses the C# matched constructor and register case emitters with the pinned Apache-2.0 OTP sys_core_alias rules. No dependency was added. [Validation](validation/part-2095-matched-list-case-frame/README.md).

Part 2094 reuses the direct C# saved-record update planner and pinned Apache-2.0 OTP register liveness rules. The test compiles existing vendored Xmerl source. No dependency was added. [Validation](validation/part-2094-direct-checked-record-call/README.md).

Part 2092 reuses the C# closed local counter proof and constructor encoders with the pinned Apache-2.0 OTP rules for retaining checked tuples, assigning Y homes and releasing dead slots. No dependency was added. [Validation](validation/part-2092-direct-deferred-tuple-accumulator/README.md).

Part 2091 reuses the C# call, constructor and closure encoders and the pinned Apache-2.0 OTP SSA ordering, exception edges and frame-slot lifetimes. The module digest is calculated by the existing serializer. No dependency was added. [Validation](validation/part-2091-direct-eunit-release/README.md).

Part 2090 reuses the C# receive, operand and call emitters with the pinned Apache-2.0 OTP tuple constructor dispatch, heap scheduling and frame-release behavior. No dependency was added. [Validation](validation/part-2090-direct-shared-tagged-receive/README.md).

Part 2089 reuses the C# forward guard, call and constructor emitters with the pinned Apache-2.0 OTP SSA frame-capability and live-value rules. No dependency was added. [Validation](validation/part-2089-direct-guarded-cons-recursion/README.md).

Part 2088 uses the pinned Apache-2.0 OTP sys_core_alias and beam_ssa_pre_codegen rules, the existing grouped entry carrier and catch layout emitters, and existing exception-aware allocation passes. The late branch copy planner retains already selected guard, continuation, and handler layouts when its proof cannot reconstruct them. No dependency was added. [Validation](validation/part-2088-direct-frame-regressions/README.md).

Part 2087 reuses the C# selective receive and argument emitters with the pinned Apache-2.0 OTP beam_ssa_codegen order_moves scheduling and receive lowering. Retained tuple and message lifetimes are proved by the accepted source shape. No new dependency was added. [Validation](validation/part-2087-direct-checked-receive-call/README.md).

Part 2086 uses the existing checked list, tail-call and marker encoders plus source list facts. The pinned Apache-2.0 OTP beam_ssa_recv and beam_ssa_pre_codegen sources govern fresh-reference placement and checked branch frame ownership. No new dependency was added. [Validation](validation/part-2086-direct-checked-cons-effects/README.md).

Part 2085 reuses the direct receive emitter, capture analysis, existing short-root clearing and frame encoders. Pinned Apache-2.0 OTP beam_ssa and beam_ssa_codegen define the block order and wait operations. No package or external compiler dependency was added. [Validation](validation/part-2085-direct-ordered-receives/README.md).

Part 2084 ports the disjoint exact tag partition from the pinned Apache-2.0 OTP beam_core_to_ssa decision builder through the existing C# flow graph, liveness and compact operand writer. It adds no dependency. [Validation](validation/part-2084-direct-tagged-call-cases/README.md).

Part 2083 reuses the C# checked-entry alias matcher, list lowering, and .NET collection types. The pinned Apache-2.0 OTP sys_core_alias and beam_core_to_ssa sources define constructor reuse and disjoint type ordering. This compiler work requires no additional package. [Validation](validation/part-2083-direct-constructor-order/README.md).

Part 2082 uses the existing BEAM operand and flow infrastructure with the pinned OTP checked list, liveness and frame trim rules. [Validation](validation/part-2082-closed-catch-list-joins/README.md).

Part 2081 reuses the direct emitter dominance and stack edge analyses, the existing compact operand writer, and SDK collections. It follows pinned OTP 29.1.1 pre-codegen frame and liveness rules with no new dependency or reference bytes in production. [Validation](validation/part-2081-complex-branch-frames/README.md).

Part 2080 maintains dense X roots for the existing terminal call-decision lowering and uses the existing BEAM construction and frame logic. No dependency or OTP pin changed. [Validation](validation/part-2080-dense-branch-projections/README.md).

Part 2079 reuses the direct compiler frame placement, terminal register plans, and SDK collections for the pinned OTP 29.1.1 beam_ssa_pre_codegen and SSA sink rules. No .NET package or reference runtime dependency was added. The OTP source remains the Apache-2.0 development oracle. [Validation](validation/part-2079-direct-branch-frames/README.md).

Part 2078 uses the existing BEAM block ownership planner, value liveness and terminal lowering with .NET PriorityQueue and SortedSet for disjoint Y intervals. The pinned Apache-2.0 OTP pre-codegen and Core folder supply the allocation and literal-prefix rules. Existing SDK and upstream notices apply. [Validation](validation/part-2078-direct-shared-tuple-frames/README.md).

Part 2076 reuses the public .NET collection, delegate and async primitives with the existing OTP-29.1.1 binding and SSA evidence. The read-only binding optimization stays archived as an experiment. No external dependency is required. [Validation](validation/part-2076-binding-cost-and-direct-frame-diagnosis/README.md).

Part 2074 uses the existing dispatcher, VM owner registry, test observation helpers and TaskCompletionSource in the installed .NET SDK to hold and close a real guest. No external package is required. The observed invariant is specific to this managed runtime path and retains the existing OTP pin. [Validation](validation/part-2074-pr144-dispatch-rollback/README.md).

Part 2070 reuses the existing .NET SDK collections and System.Numerics.BigInteger for exact integer group lookup. The installed .NET SDK license and notices remain applicable. The pinned OTP Core inliner establishes the real private integer set workload. The existing ETS storage and ownership path remains authoritative. No third-party dependency was added. [Validation](validation/part-2070-ets-integer-index/README.md).

Part 2059 uses .NET's existing ordinal collections and the current compiler assemblies to map manifest order independently of report order. Existing dependencies and licenses continue. [Evidence](validation/part-2059-prioritized-corpus-manifests/README.md).

Part 2058 uses the existing pinned disassembler and release profiles. The ConditionalWeakTable trial preserves exact outputs and is shelved after the paired timing result. [Evidence](validation/part-2058-corpus-profiles-and-string-schedule/README.md).

Part 2057 follows pinned OTP compile.erl and the Syntax Tools bootstrap rule and reuses the existing assembly framing, ETF compression and managed source host. The new provider inputs retain their existing Apache-2.0 notices. [Evidence](validation/part-2057-managed-parse-transform-forms/README.md).

Part 2056 evaluates .NET 10 FrozenDictionary for stable pass definitions. The measured difference and native-inventory impact led to shelving the experiment. [Evidence](validation/part-2056-indexed-managed-pass-functions/README.md).

Part 2055 uses the existing C# source-pass compiler ownership with .NET 10 Parallel.ForAsync, Interlocked and asynchronous disposal. The existing framework, pinned provider and licenses are retained. [Evidence](validation/part-2055-independent-source-pass-workers/README.md).

Part 2054 follows the pinned Apache-2.0 beam_asm and beam_dict literal serialization. The compiler uses the existing C# BEAM framing rules and passes serialized literals through the writer. Runtime ETF decoding retains its native factory requirements. [Evidence](validation/part-2054-source-pass-literal-framing/README.md).

Part 2052 uses the existing opaque host callback binding for private compiler pass closures. The original and candidate release observations retain the pinned OTP and managed runtime dependencies, with no new package. [Evidence](validation/part-2052-compiler-owned-workers/README.md).

Part 2050 uses the existing C# preprocessor and managed definition writer with the pinned Apache-2.0 OTP compiler input. The generated provider includes the pinned erl_bits and eval_bits dependencies. No new third-party .NET package is needed. [Evidence](validation/part-2050-reproducible-source-pass-provider/README.md).

Part 2018 uses the managed BEAM predecessor graph, disjoint-frame ownership proof and compact writer. The Apache-2.0 pinned OTP compiler source supplies frame liveness and heap scheduling rules. The existing implementation provides the required Erlang failure-edge and BEAM register semantics. [Evidence](validation/part-2018-checked-heap-roots/README.md).

Part 2009 reuses the checked source path, entry type and branch frame planners with pinned OTP. Existing dependencies and licenses continue. [Evidence](validation/part-2009-pr143-platform-retake/README.md).

Part 2006 reuses existing checked entry, closure label and physical frame planners with pinned OTP Core and SSA evidence. Existing dependencies and licenses continue. [Evidence](validation/part-2006-pr143-source-admission/README.md).

Part 1989 reuses the managed frame, source-helper, register and CFG planners with pinned OTP source evidence. [Evidence](validation/part-1989/README.md).

Part 1988 reuses the managed helper, frame and constructor planners with pinned OTP Core, SSA and physical-code evidence. Existing dependencies and licenses continue. [Evidence](validation/part-1988/README.md).

Part 1987 reuses current managed compiler graph and list-helper planners with pinned Core and SSA source. Dependency and license inputs are unchanged. [Evidence](validation/part-1987/README.md).

Part 1986 relies on existing managed frame, liveness and source planners and pinned SSA control-flow rules with unchanged dependencies and licenses. [Evidence](validation/part-1986/README.md).

Part 1985 uses existing CFG liveness, emitted BEAM frame rules and source-known generator plans from pinned Core and SSA. The dependency and license set is unchanged. [Evidence](validation/part-1985/README.md).

Part 1983 preserves existing dependencies and applies pinned Core and SSA semantics within C#. [Evidence](validation/part-1983/README.md).

Part 1982 reuses compiler frame and control-flow proofs for source-owned entry and tail calls with unchanged dependencies. [Evidence](validation/part-1982/README.md).

Part 1981 extends the existing C# register, source and branch components from pinned OTP SSA and v3_core rules. The independent native comparison dependencies remain pinned. [Evidence](validation/part-1981/README.md).

Part 1980 reuses the pinned compiler's SSA placement and argument ordering rules, and the existing C# BEAM invocation boundary. The source-derived merl bootstrap is still open. [Evidence](validation/part-1980/README.md).

Part 1978 reuses the pinned OTP frame liveness, guarded writeable binary construction, and stack-to-argument order in existing C# emitters. No third-party dependency or license changed. [Evidence](validation/part-1978/README.md).

Part 1977 follows OTP Core traversal, SSA helper naming and list matching. It reuses existing managed compiler components and retains the OTP license provenance. [Evidence](validation/part-1977/README.md).

Part 1976 reuses pinned OTP Core/SSA call, constructor and register lifetime rules with existing C# emitters. [Evidence](validation/part-1976/README.md).

Part 1955 reuses Core literal partitioning, captured register ownership, binary generator layout, and the original checked record path. No dependencies added. [Evidence](validation/part-1955/README.md).

Part 1954 reuses the source reachability graph, pinned Diameter accessor annotation rules and BER transition lowering. No dependency is added. [Evidence](validation/part-1954/README.md).

Part 1953 reuses pinned OTP checked entry predicates, live-root ownership, nested branch allocation and ASN.1 generator selector scheduling. No dependencies added. [Evidence](validation/part-1953/README.md).

Part 1952 reuses OTP checked entry predicates, root and argument placement, conversion clause partitioning, and generated ASN.1 decoder ownership. No dependencies added. [Evidence](validation/part-1952/README.md).

Part 1951 reuses OTP guarded receive, argument scheduling, type-proven tuple filters, and the ASN.1 terminal selector ordering. No dependencies added. [Evidence](validation/part-1951/README.md).

Part 1950 reuses OTP construction ownership, handler field liveness, late frame trimming and exhaustive case lowering. No dependencies added. [Evidence](validation/part-1950/README.md).

Part 1949 reuses OTP entry-frame definitions, selective receive lowering, constructor dispatch and local ASN.1 generator passes. No dependencies added. [Evidence](validation/part-1949/README.md).

Part 1948 reuses OTP stack-root liveness, checked tuple lowering, and local ASN.1 generator passes. No dependencies added. [Evidence](validation/part-1948/README.md).

Part 1947 reuses OTP binary match contexts, frame reservation, Core comprehension helpers and local ASN.1 generator passes. No dependencies added. [Evidence](validation/part-1947/README.md).

Part 1946 reuses OTP frame reservation, Core comprehension helpers, checked record calls and local ASN.1 generator passes. No dependencies added. [Evidence](validation/part-1946/README.md).

Part 1945 reuses OTP conditional source and register ownership proofs, checked comprehension inputs and protected calls. No dependencies added. [Evidence](validation/part-1945/README.md).

Part 1944 reuses OTP argument scheduling, checked list projections and binary operand type rules. No dependencies added. [Evidence](validation/part-1944/README.md).

Part 1943 reuses OTP argument move scheduling, direct constructor destinations and checked record source binding. No dependencies added. [Evidence](validation/part-1943/README.md).

Part 1942 reuses register decoding, source record patterns and pinned frame, live-root and field scheduling. No dependencies added. [Evidence](validation/part-1942/README.md).

Part 1941 reuses source list pattern facts, pinned frame and call scheduling, terminal block sharing and constructor destinations. No dependencies added. [Evidence](validation/part-1941/README.md).

Part 1940 reuses source and SSA range proofs, register liveness, selection sharing and recursive comprehension helper lowering. No dependencies added. [Evidence](validation/part-1940/README.md).

Part 1939 reuses pinned frame liveness, cold block ownership, constructor propagation, selection sharing and helper naming. No dependencies added. [Evidence](validation/part-1939/README.md).

Part 1938 reuses pinned SSA type proofs, register destinations, branch ownership and block sharing. No dependencies added. [Evidence](validation/part-1938/README.md).

Part 1937 reuses pinned SSA cons proofs, measured branch frame placement and table use order. No dependencies added. [Evidence](validation/part-1937/README.md).

Part 1936 reuses pinned SSA private entry facts, guard proofs and final label edits. No dependencies added. [Evidence](validation/part-1936/README.md).

Part 1935 reuses pinned SSA destination liveness, record proof preservation and heap placement. No dependencies added. [Evidence](validation/part-1935/README.md).

Part 1934 reuses pinned SSA row-shape checks, independent call moves and register liveness. No dependencies added. [Evidence](validation/part-1934/README.md).

Part 1933 reuses pinned SSA context admission, constructor checks, tuple projection ordering and code generation. No dependencies added. [Evidence](validation/part-1933/README.md).

Part 1932 reuses source-backed protected branches, fixed-width unit inference and ASN.1 emitters. No dependencies added. [Evidence](validation/part-1932/README.md).

Part 1931 reuses source-backed branch and binary emitters, pinned literal coalescing and fixed-width unit inference. No dependencies added. [Evidence](validation/part-1931/README.md).

Part 1930 reuses the protected entry instruction and short-return expansion. Pinned beam_ssa_codegen and beam_jump guide the changes. No dependencies added. [Evidence](validation/part-1930/README.md).

Part 1929 reuses existing terminal-call frame normalization, pinned nontrapping BIF classification and the stack projection use scan. Pinned beam_ssa_pre_codegen guides the changes. No dependencies added. [Evidence](validation/part-1929/README.md).

Part 1927 reuses existing Boolean return inference, frame ownership and argument ordering, and shared wx class probes. Pinned beam_ssa_type and beam_ssa_codegen guide these changes. No dependencies added. [Evidence](validation/part-1927/README.md).

Part 1926 reuses saved call movement, tuple liveness, the fixed literal append threshold and codec field scheduling. Pinned beam_jump, sys_core_fold and beam_ssa_codegen guide emission. No external dependency was added. [Evidence](validation/part-1926/README.md).

Part 1925 reuses the existing bit-match context, proven register flow, checked ASN.1 labels and retained owner planning. Pinned beam_ssa_pre_codegen and beam_ssa_codegen guide these changes. No external dependency was added. [Evidence](validation/part-1925/README.md).

Part 1924 reuses the existing recursive mapper, its checked tail emission, source-scoped constructors and ASN.1 field/call planners. Pinned v3_core and beam_core_to_ssa guide generated helper identity and physical order. No new external dependency. [Evidence](validation/part-1924/README.md).

Part 1923 reuses the independent move chain, guarded receive flow, saved-call construction, and ASN.1 closure/record planning. Pinned v3_core and beam_ssa_codegen guide lowering and metadata order. No new external dependency. [Evidence](validation/part-1923/README.md).

Part 1922 reuses existing binary match operations, stashed call sequences, ASN.1 default-value discovery and protected call frames. Pinned v3_core, beam_ssa_pre_codegen and beam_ssa_codegen guide schedules. No new external dependency. [Evidence](validation/part-1922/README.md).

Part 1921 reuses the BEAM operand reader, final reference remapping, guarded source overloads and ASN.1 helper discovery. Pinned beam_asm, beam_ssa_pre_codegen and beam_ssa_codegen guide these changes. No new external dependency. [Evidence](validation/part-1921/README.md).

Part 1920 reuses final code-operand traversal and function metadata remapping, shared source guards and types, and generated ASN.1 decoder inference. Pinned beam_clean, beam_ssa_pre_codegen and beam_ssa_codegen guide these changes. No new external dependency. [Evidence](validation/part-1920/README.md).

Part 1919 reuses closed SSA selector plans, shared source guards, generated ASN.1 prefix decoders, and binary match-context and typed operand handling. Pinned OTP beam_core_to_ssa, beam_ssa_opt and beam_ssa_codegen guide these changes. No new external dependency. [Evidence](validation/part-1919/README.md).

Part 1918 reuses cold branch scheduling, shared source record and option guards, generated ASN.1 constructor helpers, interprocedural typed folds and deferred local definitions. Pinned OTP beam_core_to_ssa, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide these changes. No new external dependency. [Evidence](validation/part-1918/README.md).

Part 1917 reuses wx option scheduling, generated ASN.1 object and sequence contracts, boxed arithmetic emission and typed comprehension lowering. Pinned OTP v3_core, beam_ssa_type and beam_ssa_codegen guide these changes. No new external dependency. [Evidence](validation/part-1917/README.md).

Part 1916 reuses nested tuple guard and projection proofs, typed BEAM and generated ASN.1 lowering, wx option schedules and existing IEEE BIF emission. Pinned OTP v3_core, beam_ssa_type and beam_ssa_codegen guide these changes. No new external dependency. [Evidence](validation/part-1916/README.md).

Part 1915 reuses typed closure and entry proofs, ASN.1 constructor and default paths, native capture and label compaction. Pinned OTP beam_types, beam_ssa_type, beam_ssa_codegen and beam_trim guide the changes. No new external dependency. [Evidence](validation/part-1915/README.md).

Part 1914 reuses guard type reasoning, local argument closure proofs, frame scheduling and terminal construction. Pinned OTP beam_ssa_type, beam_ssa_pre_codegen, beam_ssa_codegen and beam_trim guide the changes. No new external dependency. [Evidence](validation/part-1914/README.md).

Part 1913 reuses native instruction readers, source construction planning and type facts. Pinned OTP SSA simplification, Core constructors, pre-codegen allocation and beam_trim guide the changes. No new external dependency. [Evidence](validation/part-1913/README.md).

Part 1912 reuses file provenance, ownership and type planners plus the compiler's source-derived construction pipeline. Pinned OTP Core and SSA drive helper numbering, counted folds, returned literals and immutable captures. Native reference files are used for comparison. [Release evidence](validation/part-1912/README.md).

Part 1911 reuses checked frame, arithmetic and source-construction planners. Pinned Core and SSA describe the closure constructor and operand order. BER exactness follows the pinned original generator and pooled match contexts with effective release options. No extra external packages or runtime APIs. [Release evidence](validation/part-1911/README.md).

Part 1910 reuses the checked branch and operand planners, the pinned SSA failure and frame ordering, and generated BER runtime source. No new package or runtime export is used. [Release report](validation/part-1910/README.md).

Part 1909 reuses the C# checked-field, list dispatch, result register and type encoding paths. Pinned Apache-2.0 OTP Core, SSA and BEAM sources and the shared BER generator inputs determine the lowering. No additional package or runtime export. [Release report](validation/part-1909/README.md).

Part 1908 reuses checked record capture and projection, size operand facts, branch-local call frames and the existing native validation toolchain. Pinned Apache-2.0 OTP source and its generated ASN.1 inputs explain the complete raw checks. No new external dependency or runtime export is used. [Pinned evidence](validation/part-1908/README.md).

Part 1907 reuses the C# decode, typed operand, case dispatch and checked child-result emission. The pinned Apache-2.0 OTP SSA and generator schedules explain original binary SizeUnit, atom arm order and call lifetime. Raw replay evidence identifies a normalization limitation. No external package was added. [Native and raw evidence](validation/part-1907/README.md).

Part 1906 reuses the C# entry-binding, checked frame ownership and closure live-root machinery. Pinned Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen define constant substitution, guarded list continuation frames and closure allocation. No external package was added. [Linked proof](validation/part-1906/README.md).

Part 1905 reuses the C# atom selectors, BEAM compact operands, branch-owned frame helpers and ASN.1 checked decoder model. Pinned Apache-2.0 OTP SSA and assembler scheduling provide the reference. The original Windows tools serve as build inputs or diagnostic executors under the recorded profiles. No new package is needed. [Pinned evidence](validation/part-1905/README.md).

Part 1904 reuses the C# branch, register, numeric range and constructor readers. Pinned Apache-2.0 OTP v3_core, beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen establish bounds, frame placement and register lifetimes. The pinned ASN.1 generator provides checked release-source inputs. No extra package is required. [Source and native evidence](validation/part-1904/README.md).

Part 1902 reuses the C# ownership graph, the original record operand decoder and first-use line table reconstruction. The pinned Apache-2.0 BEAM SSA code generator defines local tail line handling. The updated live-root proof admits typed sources and all record replacement values from the original syntax. Release path remaps follow the pinned Makefiles and native EPP. No new package is required. [Evidence](validation/part-1902/full-release/README.md).

Part 1898 reuses the existing C# BEAM writer and preprocessor for textual assembly and the optional abstract companion. It reuses the selected branch allocator, documentation writers and record expansion model. Pinned Apache-2.0 OTP beam_asm, erl_expand_records, v3_core, beam_ssa_pre_codegen, beam_ssa_codegen and Windows release Makefiles define the observed behavior. No new package is required. [Implementation and evidence](validation/part-1898/full-release/README.md).

Part 1875 reuses operand liveness, symbolic argument scheduling and the existing core EPP path abstraction. Pinned Apache-2.0 OTP beam_validator, SSA call setup and Stdlib release makefiles establish the call inputs and bootstrap order. No additional packages or registered exports. [Evidence](validation/part-1875/README.md).

Part 1874 reuses BEAM operand decoding, compact writing and source-owned terminal lifetimes. Pinned Apache-2.0 OTP SSA pre-codegen and native execution confirm initialized X roots, selector/projection order and direct tail construction. CLR and LLVM registers lack these BEAM live-root operands. The independent byte model serves only as a diagnostic. [Evidence](validation/part-1874/README.md).

Part 1873 preserves existing argument-copy origins, branch guards and EPP resolution. Pinned Apache-2.0 OTP SSA and release Makefiles establish live call prefixes and include precedence. No external implementation or dependency is added. [Primary evidence](validation/part-1873/README.md).

Part 1872 derives strict generator mismatch and bad_generator paths from pinned Apache-2.0 OTP v3_core and its SSA helper schedule. The C# recursive comprehension and operand flow are reused. The CLR collection lowering cannot preserve Erlang generator reasons, evaluation order and local helper frames. No external dependency was added. [Evidence](validation/part-1872/README.md).

Parts 1870 and 1871 reuse decoded copy origins, operand flow, initialized root analysis, existing pattern planning and the EPP provenance model. Pinned Apache-2.0 OTP SSA codegen, beam_validator, beam_trim, v3_core and the Windows release makefiles supply the checked order and data contracts. CLR and LLVM register allocation target different frame and operand conventions. No external implementation or dependency is added. [Part 1870](validation/part-1870/full-uncached/README.md) · [Part 1871](validation/part-1871/README.md).

Part 1861 reuses the C# projection liveness flow, decoded operands, recursive list emitter and existing type entry registry. Pinned Apache-2.0 OTP SSA codegen, Core-to-SSA and call result facts supply the measured behavior. A CLR or LLVM allocator cannot supply initialized BEAM frame and register operand semantics. No implementation or dependency is added from those platforms. [Evidence](validation/part-1861/README.md).

Parts 1859 and 1860 reuse the C# argument planner, marker emission, checked branch lifetime evaluation, initialized root analysis and recursive list helper generation. Pinned Apache-2.0 OTP beam_ssa_codegen, beam_ssa_opt_sink, beam_core_to_ssa and beam_ssa_recv supply the measured order and state dependencies. Roslyn lowering and CLR or LLVM register allocation use different operand, checked-frame and collector models. No external implementation or package was imported. [Marker and list evidence](validation/part-1859/README.md) · [Projection and frame evidence](validation/part-1860/README.md).

Part 1858 reuses initialized X-root and interference analysis plus recursive comprehension emission and guard prefix planning. Pinned Apache-2.0 OTP Core and SSA codegen supply the frame and bad_generator contracts. CLR and LLVM allocate native or IL registers with different runtime conventions. No external implementation or dependency was imported. [Scope evidence](validation/part-1858/README.md).

Part 1857 reuses the C# closure-result destination rewrite, construction planner, entry frame proof and existing receive marker opcodes. Pinned Apache-2.0 OTP v3_core, beam_ssa_opt, beam_ssa_codegen and beam_ssa_recv supply the instruction and option contracts. Other .NET code generators target different register and collector models. No external implementation or package was imported. [Scoped evidence](validation/part-1857/README.md).

Part 1856 uses the existing C# entry frame planner, initialized X roots, closure capture collector, outgoing move order and cons construction helpers. Pinned Apache-2.0 OTP v3_core, beam_core_to_ssa, beam_ssa_codegen, beam_trim and beam_block define the verified decisions. .NET and LLVM register and construction helpers use different bytecode and GC operand contracts. No external code or package was imported. [Scoped evidence](validation/part-1856/README.md).

Parts 1854 and 1855 reuse binary pattern emission, construction scheduling, tuple case dispatch and existing frame lifetime analysis. Pinned Apache-2.0 OTP Core, SSA and codegen establish binary range, live-root and frame rules. CLR/LLVM register allocation offers a different GC and instruction contract. No external implementation or dependency was imported. [Binary decisions](validation/part-1854/README.md) · [Call and frame decisions](validation/part-1855/README.md).

Parts 1849–1853 reuse the compiler's flat-clause binding counts, private caller join, argument-construction scheduling, guard emitters and register lifetime analysis. Pinned Apache-2.0 OTP Core and SSA determine the construction, masking, frame and projection behavior. The recorded include roots derive from the approved build profiles. CLR and LLVM register allocation do not provide the BEAM initialized-prefix and compact encoding contract. No external implementation or dependency was imported. [Linked evidence](validation/part-1853/README.md).

Parts 1846–1848 reuse the C# call-result root proof, compact operand writer, and leaf interference and initialized-register analysis. Apache-2.0 OTP 29.1.1 supplies the frame, trap, and conditional write rules. Roslyn and CLR IL allocation use a different call and GC root model. No external implementation or dependency was imported. [Map update](validation/part-1846/README.md) · [External tail](validation/part-1847/README.md) · [Guard BIF](validation/part-1848/README.md).

Part 1840 follows Apache-2.0 OTP beam_asm and beam_ssa_type for literal operand limits and singleton success results. Reuse the existing ETF writer and C# local function analysis. A CLR IL allocator supplies different operand and GC contracts. No external code or dependency was imported. [Evidence](validation/part-1840/README.md).

Parts 1838 and 1839 reuse the C# pair-result analysis and direct call planner. Apache-2.0 OTP 29.1.1 supplies the source contract for joined SSA parameter types and call scheduling. CLR allocation targets a different GC root contract. No external implementation or dependency was imported. [Evidence](validation/part-1839/README.md).

Parts 1836 and 1837 reuse C# constructor operand liveness and the existing terminal-local-call setup. The pinned OTP compiler supplies output-order evidence. No external dependency or public runtime MFA was added. [Evidence](validation/part-1837/README.md).

Part 1835 reuses existing C# entry liveness and frame ownership. The pinned Apache-2.0 OTP compiler defines the SSA call-type and alias contract. The optional diagnostic reuses the release disassembler and SHA-256. No external implementation or dependency was added. [Evidence](validation/part-1835/README.md).

Part 1834 extends existing C# call selection, shape proofs and liveness. The Apache-2.0 OTP compiler supplies the pinned alias, SSA, call-result and block-layout algorithm contracts. External CLR or LLVM allocators target different GC and register layouts. No implementation code or dependency was imported. [Evidence](validation/part-1834/README.md).

Part 1833 keeps the existing C# source scope, call planner, branch liveness and instruction writer. Pinned OTP 29.1.1 `beam_core_to_ssa`, `beam_ssa_type`, `beam_call_types`, `beam_ssa_pre_codegen`, `beam_ssa_codegen`, `beam_trim` and `beam_validator` define the lowering and validity checks. The .NET BCL stopwatch records corpus timings. CLR code generation uses a different register and GC model. No external code or dependency was added. [Evidence](validation/part-1833/README.md).

Part 1831 reuses the compiler's existing BEAM emitter and initialized-register and stack liveness analysis. The pinned reference is OTP 29.1.1 `beam_core_to_ssa`, `beam_ssa_pre_codegen`, `beam_ssa_codegen`, `beam_validator` and `beam_asm`. The existing .NET BCL data structures cover these compiler paths. Roslyn and LLVM target different instruction and garbage-collection contracts, so they do not supply reusable layout algorithms for this package. No external code or dependency is included. The upstream OTP reference is Apache-2.0. [Evidence](validation/part-1831/README.md).

Part 1830 reuses the compiler leaf register analysis and its arithmetic operator catalog. Pinned OTP GC BIF validator and register pruning define the behavior. Roslyn and System.Reflection.Emit target CLR register and GC semantics. No dependency was added. [Evidence](validation/part-1830/README.md).

Part 1829 reuses the compiler instruction reader, leaf register allocator, and heap placement for tuple fields. Pinned OTP tuple element and interval behavior supplies the reference. No dependency was added. [Evidence](validation/part-1829/README.md).

Part 1828 uses the established C# leaf frame and root analysis for local tail arguments. Pinned OTP build_call and cg_alloc define the equivalent forms. No dependency was added. [Evidence](validation/part-1828/README.md).

Part 1827 extends the C# projection graph with a single-predecessor proof and exact operand comparisons. Pinned OTP SSA common-subexpression elimination supplies the reference. No dependency was added. [Evidence](validation/part-1827/README.md).

Part 1826 extends the existing C# leaf register allocator with BCL BigInteger and Queue. The pinned BEAM code generator and validator establish the initialized root prefix. CLR locals from Roslyn or System.Reflection.Emit use a different collector and stack model. No dependency was added. [Evidence](validation/part-1826/README.md).

Part 1825 extends the existing closed-atom C# emitter and ordinary call binding. The pinned compiler supplies the switch layout reference. No dependency was added. [Evidence](validation/part-1825/README.md).

Part 1824 reuses existing entry frame discovery and leaf register analysis. The corpus tool uses BCL Parallel.For with deterministic indexed results. No dependency was added. [Evidence](validation/part-1824/README.md).

Part 1823 reuses the existing C# branch liveness and BCL BigInteger interference masks. `System.Reflection.Emit` and Roslyn allocate CLR locals with a different frame model. Pinned OTP `live_intervals` and `overlap_status` supply the interval-boundary rule. No dependency was added. [Evidence](validation/part-1823/README.md).

The BEAM corpus uses the pinned Windows OTP 29.1.1 release as the byte comparison reference. The C# ASN.1 generator supplies the input for ELDAPv3. [Checkpoint evidence](validation/part-1820/README.md).

## Native resource/magic32 and atomic64 storage — 2026-11-05

Reuse the existing NativeMemory allocator, serialized ownership/refcount graph,
GCHandle payload owners and BCL Interlocked atomic64 operations (MIT/BCL).
A second allocator, atomic emulation package or collector would duplicate
existing ownership boundaries. Inspect pinned OTP29.1.1 erl_binary.h,
global.h, erl_term.h and erl_bif_atomics/counters.c: native-word refcounts and
lengths, separate aligned/unaligned magic data and ARCH_32 resource padding.
Keep C as the ABI fixture. Test actual pointer4 CLR alignment/concurrency,
physical resource retirement and original32/64-bit ERTS observations before
target acceptance. Existing unsupported regex/search and other OS/CPU gates
remain explicit. Preserve upstream Apache-2.0 notices; no new package.


## Native-word32 storage - 2026-11-05

Reuse NativeMemory, GCHandle roots and the existing explicit heap/frame/GC graph.
Use pinned OTP29.1.1 erl_term.h float/reference/external-identifier layouts,
big.h native ErtsDigit width and erl_binary.h native refcounter/aligned bytes.
No new allocation package or collector replaces ownership. Keep little-endian
32/64 profiles explicit and retain independent header/bounds/lifetime checks.
Microsoft/BCL remains the existing MIT dependency; OTP notices are retained.


## Windows x86 NIF ABI preparation — 2026-11-05

Consume pinned OTP29.1.1 public headers and execute MSVC x86 sizeof/offsetof
probes. Use official Microsoft CLR 10.0.14 x86, verified against SHA512 release
metadata in windows-x86-runtime.json; keep SDK 10.0.400 as the managed build
compiler. Reuse BCL NativeLibrary, current callback implementations and the C
varargs adapter, with a separate win-x86 native asset. No new managed package,
vendored third-party implementation or changed guest module is introduced.
.NET is the existing MIT dependency; preserve OTP/Ericsson notices.

The underlying runtime native-cell and physical-resource source profiles remain
64-bit. ABI-only checks and raw native entry initialization do not authorize
full 32-bit VM admission. Retain the guards and report the actual failed image
attempt. This checkpoint changes width-aware ABI metadata and adds identity
narrowing guards; it does not port the underlying heap/GC representations.


## FreeBSD managed NIF execution - 2026-11-05

Keep SDK 10.0.400 as the managed build toolchain. The FreeBSD ports default and
development bootstrap do not provide that SDK. Execute the portable assemblies
in a FreeBSD 15 amd64 VM using the pinned MIT-licensed community .NET10 archive
from Thefrank/dotnet-freebsd-crossbuild (tag, source commit and SHA256 in
freebsd-runtime.json). This is a measured community CLR profile, not Microsoft
FreeBSD support. Rebuild native boundaries on the target, retain runtime identity
and compare actual NIF images with pinned OTP there. No new production package
or change to global.json is introduced.


## NIF target ABI and macOS process host — 2026-11-05

Reuse the existing C# NIF implementations, term/environment ownership and native
export/varargs adapters. OTP29.1.1 public headers and Unix/Windows dynamic loader
sources define the reference ABI; configure integer sizes on the target. BCL
NativeLibrary provides ordinary host loading, but RTLD constants and variadic
argument reading belong to target-compiled C. Another FFI package does not solve
Erlang ownership or Mach-O executable-ordinal imports.

For unchanged macOS OTP bundles, reuse the official SDK hostfxr.h API
(hostfxr_main_startupinfo) to launch the existing CLR from a native main
executable exporting the existing bridge functions. The SDK header is consumed
from the installed host pack, not copied into this repository. No ERTS, new
managed package, vendored implementation or new runtime semantics is introduced.
.NET runtime/hosting is the existing Microsoft MIT-licensed dependency; preserve
OTP/Ericsson Apache-2.0 notices. This is a host ABI boundary, not a replacement
actor runtime. See [target evidence and limits](validation/nif-platform-ci-20261105/README.md).


## Managed unicode_util — 2026-11-04

The user requests a C# unicode_util alternative and an Erlang-free managed
Unicode dependency closure. Preserve both original modules/images. Use the exact
OTP29.1.1 generator and Unicode17.0 inputs at
ad05823719d77c8faee87348ea39513d4e2f99c5; generate immutable C# data and port lazy
traversal, grapheme, normalization and case algorithms. .NET StringInfo,
Normalize, CharUnicodeInfo and casing APIs use runtime-dependent Unicode versions
and do not preserve OTP chardata/error/tail contracts; do not use them for these
semantics. Reuse existing Terms, strict Rune decoding, source frames and explicit
module selection. No new package or production Erlang dependency. Preserve OTP
Apache-2.0 and Unicode data notices. Exhaustive table/domain validation and pinned
conformance corpora are required; API counts do not close compatibility.


## Earlier decisions

Part584 — The user explicitly requests a manual C# gen_event alternative while keeping original Erlang selectable. Reuse the existing term/process/module/BEAM runtime and original gen/proc_lib/sys/io/Unicode dependencies. BCL events and actor frameworks do not preserve the OTP handler, mailbox, callback and link contract, so they are not substituted. No new package or external C# library is introduced. Pin OTP29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5; preserve Apache-2.0 notices in the retained source/fixtures and derived implementation. Semantic catalogs separate equal strings/numbers by contract. Finite Windows comparisons and the retained timing failure do not certify universal parity. [Evidence](validation/part-584/README.md).

Part568 draft - Adapt pinned OTP-29.1.1 erl_map.c/utils.c bulk sort/adjacent-EQ compaction in C# runtime. Reuse existing map hash provider, owner admission/close, hash leases and native materialization; inspect signed fun comparison/hash, source guards and physical copy order. Retain Apache-2.0 notices; no new package or production ERTS dependency. Actual-address C replay is limited source evidence, not a context-independent golden or21/21 proof. [Draft evidence](validation/part-568/ordsets-bulk/README.md).

Part533 — Reuse the existing typed backing/root, guest-frame, native environment and provider collectors. Distinguish recipient completion from shared origin lifetime; external Host custody is explicit. Runtime-owned cleanup must not inherit a retiring actor scheduler or its private authority. Use existing .NET10 ForceYielding/context suppression and explicit own-VM atom scope for exit construction; await only the specific ETS queue observation fence before mailbox capture. No new dependency/package, alternate production BEAM VM, license header or package publication. Finite foundation evidence does not promote whole API contracts.

Part532 — Reuse the existing NativeMemory-backed atomics allocation, shared off-heap chain, typed resource registry, owned heap/transfer protocols and genuine original-image/provider collector. Inspected pinned erl_bif_atomics.c, erl_bif_unique magic-reference layout and current atomics/store shutdown paths. Atomics remain a distinct magic destructor family, not a fabricated NIF resource type. No new dependency/package or alternate production BEAM VM. Host finalizers release only explicit external-host custody; guest GC owns actual process headers. Preserve preloaded and file-loaded original metadata as separate execution profiles, with raw full evidence and no license-header or package-publication change. Whole P2/24-contract completion is not claimed.

Part485 — Keep original re.erl and the existing admitted PCRE2 provider. BCL Regex has different matching, error, capture and stack semantics and is not substituted. Reuse BitString backing pin/slice machinery and the existing38 native bootstrap providers through explicit typed calls. No new package or production BEAM VM. The ordinary driver services are exact existing C sources, now rebuilt by the catalog verifier with admitted headers. Preserve notices and keep LICENSE.local.txt uncommitted. Finite176 outcomes and1321 preparations are separate from full module/application/native/platform/performance parity.

Part399 — Keep original prim_eval.S/os.erl and the selected 180-module closure as original Erlang/BEAM library inputs. Extend the existing C# mailbox and Windows native port launcher; introduce no package or alternate BEAM engine. BCL linked-list nodes support the source save-link protocol, but optimistic selector retries and stable-node leases cannot preserve effectful nested/priority receive behavior, so callback mode owns a shared save cursor while pre-activation pure selection keeps its existing route. Use actual Windows QueryPerformanceCounter through Stopwatch, per-call UTC wall time and process PID for OS primitives. Dictionary/OrdinalIgnoreCase and ProcessStartInfo.Environment cannot preserve the pinned Windows environment comparator, red-black traversal order and leading drive-variable keys; use a VM-owned tree, immutable owned CRT C locale and the existing raw CreateProcessW launcher. Do not mutate the host environment or global CRT locale. Existing source notices and the uncommitted local license file remain; these implementation choices do not imply full native/import closure, Unix signal support or performance superiority. Final-source tests and exact original outcomes are acceptance gates, not source review alone.

Part369 — Port all31 binary exports using the pinned OTP algorithms and existing cooperative runtime, source-frame scopes and typed reference-resource registry. Reuse BCL spans, byte arrays, BigInteger and an immutable byte trie; add no package or production BEAM engine. Real backing descriptors retain immutable logical views, actual allocated capacity and writer ownership. Pin/sharing effects follow named source events; compiler allocation optimization, physical heap addresses, absolute resource ceilings and performance identity remain separate platform/compiler obligations. No captured sizes, original reference IDs or projected stacks are injected into production. GitHub original-only fixtures and passive evidence tools remain development infrastructure. Preserve upstream notices; add no source banners and keep LICENSE.local.txt uncommitted.

Part367 — Reuse the prepared source-guided queue core and existing immutable Erlang tuple/list terms. BCL Queue<T> is mutable and ImmutableQueue<T> hides a different representation; neither preserves OTP's observable {Rear,Front}, exact half-split shapes or clause-specific acceptance of manually constructed improper spines. Use BCL buffers only during traversal, with cooperative ProcessContext reductions and the existing source/exception continuation infrastructure. No new package or production BEAM dependency. Baseline remains OTP-29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Preserve the existing upstream queue.erl notice, add no own-source license banners and leave the local license file uncommitted. Historical isolated checks are not original/full-contract acceptance.

Part356 — Reuse the existing BCL/runtime loader and explicit image-review policy; add no package dependency or new third-party installation. Match native entry module/function declarations to actual loaded code rather than fixture names. The Windows fixture builder uses the existing MSVC installation, pinned OTP headers with an explicit LLP64 size configuration, and owned kill-on-close process jobs. These fixture binaries remain outside the repository. The final runtime closure has 127 reviewed source guards; preserve the two native plan seals and all older Verified evidence. .NET 10.0.11 already selects altered-search-path loading, so do not characterize the explicit Win32 loader as repairing an absent runtime flag. Compatibility counts remain unchanged.


Part 352 — Preserve all 74 published runtime source bindings and add only ErlangBasicRegistrations.cs, ErlangBasicBifNames.cs and AutoImportNames.cs, for 77 total. Raw Erlang fixtures and C# catalogs are evidence rather than runtime guards. This increment delivers no package, runtime source, test expectation, loader or scheduler-affinity change.

Part351 — Reuse runtime/BCL scheduling and existing tests without packages. Preserve all older Verified evidence, bind74 current runtime dependencies, and refine unsupported spawn options truthfully. Archive exact source and declared raw proof subsets; no SDK/runtime/package binaries.

Part350 — Reuse existing C#/Erlang fixture infrastructure and packages. Keep pending1250 raw unchanged; change only the existing .gitattributes row in reallocation1275 and seal its strict LF bytes. Publish lean text/ETF receipts, not runtime binaries, ZIP or nupkg outputs.

Part349 — Reporting/evidence only: no new SDK build or runtime dependency. Reuse the built348 readiness tool; extend current-source guard union35→59. Publish explicit lean raw original/CI subsets plus full hash manifests. Keep XML/solution EOL exceptions separate from C# and returned-value equality; preserve archived348 incident chronology.

Part348 — Use C# Stack/IEnumerator/HashCode and existing immutable term layouts; add no package or production BEAM dependency. Preserve CS1061 harness history, lifecycle-capture source finding and package raw-byte preflight refusal separately. Publish exact25source snapshots and lean text receipts, not runtime/ZIP/nupkg binaries. Keep inherited registry custom Limits and5/19/563 statuses.

Part347 — Reporting/source-audit correction only: use existing345Tool for readiness, no SDK/full rerun and no runtime package. Physical accounting needs an explicit ownership model rather than invented numbers or node-wide GC substitutions. Preserve raw proof bytes through one attribute row and corresponding reallocation workflow seal.

Part346 — Reuse the existing original-only collector, owned-process controls and passive typed reader; add no runtime package or BEAM dependency. Preserve pending1246 unchanged, update only attributes in reallocation1271 plus its workflow seal, and retain byte-exact controller/payload/workflow sources.

Part345 — Reuse the existing parser, source module, scheduler and registry; add no framework, package or production BEAM dependency. Reuse existing module-name validation for imports. Preserve full/focused/preparation histories and custom Limits; archive exact34source snapshots plus lean text receipts, excluding runtime/ZIP/nupkg binaries. Keep346collector fixes outside345source.

Part344 changes original-observation tooling only. Four procfs discovery handlers now tolerate a disappearing process; ownership, generation, permission and normal cleanup requirements remain enforced. Exact six-file source and deterministic controls pass independent review. The previous eight-case original run remains failed/incomplete, with seven partial acquisitions; no fresh original result or full SDK run is claimed. Runtime baseline343 remains7224 tests/11 integrations,587 APIs and5/17/565 compatibility counts. A new original eight-case capture requires the reviewed manifest61E52EC3EEE23FD4084772C0E383470C7FD09DAC6A6F16D7BD50AD3A6CB85229. Historical syscall and peer-crash/cleanup ordering are unproven. [Evidence](validation/part-344/).

Part343 — Reuse existing C# scheduler, mailbox, module and pattern infrastructure without a production BEAM dependency or new package. Publish exact43 tested snapshots and lean textual receipts. Preserve actual342 CI success and real-peer collector failure separately; exclude ZIPs/runtime binaries/package binaries and leave LICENSE.local.txt uncommitted.

Part342 — Reuse C# module/image ownership, read-only per-module dictionaries and ConditionalWeakTable capture plans; add no framework, package or production BEAM dependency. Standalone original tooling builds pinned OTP with owned private EPMD/TCP peers. Preserve Main unowned EOL bytes, recorded failure history, notices and uncommitted LICENSE.local.txt; no NuGet publication.

Part341 — Reuse the existing C# readiness generator, System.Text.Json and BCL SHA256 with no new third-party or production BEAM dependency. The test project references the existing Tool project for direct admission/generator controls. Preserve upstream notices and leave LICENSE.local.txt uncommitted.

Part340 — Reuse owned distribution controllers, existing process/mailbox/monitor/alias/trace channels, real registry apply dispatch and process-info requests. Add only rpc:call/4,5 and erpc:call/4,5,execute_call/4 needed for remote proc_lib metadata. Node enumeration reads actual connection entries; no fake registry or local substitute for remote labels. No third-party package or actor framework is added.

Part338 — Reuse process monitors, dictionaries, mailbox queries, runtime standard streams and immutable term/map iterators. Port only the pinned logger/environment/limiter dependency paths required by real crash reports; introduce no new package or actor framework. Physical per-process BEAM allocation is unavailable in CLR and is never simulated with guessed counts. Keep existing third-party notices and the owner-local license proposal uncommitted.

Part337 — Inspect pinned proc_lib, io_lib_format, io_lib_pretty, erl_error, string and Unicode generator/data. Reuse the existing terms, runtime identity/float/function-information facilities, System.Text.Rune/strict UTF8, and current BCL grapheme measurement with its Unicode-version gap explicit. A general .NET text/JSON serializer cannot preserve Erlang raw report lists or source depth/budget rules; no external formatter, actor framework or new package is introduced. Preserve existing third-party notices and keep the owner-local public-license proposal uncommitted.

Part336 — Inspected the existing differential workflow and source-capture observer tools. Reuse their pinned OTP build/configuration, Python standard-library process and hashing facilities, with fresh erlc/VM percase. Python is development observation infrastructure only; production/runtime formatter remains C#. No package or public license decision changes; existing third-party notices and owner-local uncommitted license are preserved.

Part335 — Pinned OTP29.1.1 proc_lib.erl stop, sys.erl system messages and gen.erl call/reply/name resolution guide the adaptation. Existing project/runtime/BCL primitives supply actual monitors, aliases, sends, ownership and cancellation. No third-party framework, production BEAM dependency or new license header is added; existing notices and license decisions remain. Global registry implementation and complete system protocol are separate dependencies.

Part334 — Pinned OTP29.1.1 proc_lib.erl and c.erl guide raw_initial_call, initial_call, translate_initial_call and process labels. Existing C# runtime/BCL facilities are reused; separate actor or logging libraries would not supply these source contracts. Existing OTP notices and the repository license decision remain unchanged; no license headers or new third-party dependency are introduced.

Part333 — Source/license/reuse: pinned OTP29.1.1 proc_lib.erl supplies sync_start_monitor and VERIFY_NO_MONITOR_OPT contracts. Existing project C# process, monitor, mailbox, option parser, sequence descriptions and BCL mechanisms remain the implementation; existing licensing decisions apply and no dependency is added. A separate actor framework would duplicate ownership and alter mailbox/failure semantics. Native tuning options unsupported by the current parser remain unsupported, rather than reporting fabricated heap/scheduler effects.

Part332 — Local proc_lib startup and receive ordering. Reviewed pinned OTP29.1.1 proc_lib.erl and VM receive instructions. Reuse the project's existing C# ProcessRuntime, monitor/link machinery, immutable terms, Mailbox and BCL timing/cancellation; their source and licensing decisions remain unchanged. A new actor framework would require adapting its mailbox and failure semantics and is unnecessary for this slice. No new third-party component or license header is introduced. Source review and bounded tests do not establish native scheduling, full module compatibility or performance.

Part331 reuses existing ProcessRuntime.SpawnTraced, ModuleRegistry, immutable terms and mailbox behavior rather than introducing an actor framework or scheduler. Narrow existing friend-assembly declarations grant the OTP assembly access to the internal spawn path, preserving atomic link and trace descriptions without exporting hidden init_p APIs. Pinned proc_lib.erl guides the adaptation; no new external package or license decision. Crash reporting is explicitly deferred.

Part330 reuses existing public GeneratedModuleCompiler, CompiledModuleExecution, CompiledModuleProtocol and OracleResultProtocol helpers through binary references to the separately identified329 subject. No new NuGet package, runtime dependency or production BEAM dependency is introduced. Pinned OTP remains a development oracle only; third-party notices and uncommitted owner-license choice remain unchanged.

Part 329: the CLR source evaluator checks physical stack availability at named and anonymous function entries and yields on a low-stack result without charging guest reductions; halt/cancellation and the existing source-image lease/owner flow remain in force. Actual bounded compiled4096, retained original input, module-null interpreted and lifecycle controls, fresh Main6747/11, post-full SDK native roles and readiness509 total/351 erlang are mandatory evidence for this slice. Registered MFA rows and all thirty prior custom Limits remain unchanged. This does not establish arbitrary AST/term/pattern or all host-context/completion/unwind stack safety, nor native physical layout, scheduler or performance parity. The existing BCL mechanism is reused without a new third-party component; selected prior328 all-five typed proofs remain separate from future original329 observations.

Part 328: deferred compiler-source and unresolved restored local fun invocation selects the executing runtime and its actual undefined_lambda/3 with the original restored wrapper and evaluated arguments only when no CURRENT defining code can resolve the fun. Stable per-key immutable publications, Volatile validation and typed retry retain existing lock order and normal source leases; named/anonymous and module-null factory paths validate before invocation. The public six-argument source admission preserves old undef. Actual focused eight generated fixtures/twelve HOST selectors (seven feature controls plus five unchanged legacy regression groups), historical327 public and generated undef, Main6738/6738 and eleven integrations, three fresh post-full Windows SDK roles and readiness CLI exit0 against immutable327 are required and bound by this entry. Initial first-fixture stack-overflow is retained; a tail-recursive fixture helper is not a generic production stack-safety fix. Fresh CURRENT without maker factory, direct foreign captured-image funs, default autoload, raw BEAM, full native continuation/stack parity and performance remain incomplete; original328 comparison remains pending. Registry509/previous509/delta0 and351erlang is presence only. Published327 all five typed scopes pass, including5925/fd8 with a separate strict map-stdout refusal and no raw normalization.
 First actual Main1 failed6733/6738 on five old legacy factory timing assertions, reproduced using its exact captured Runtime; a narrow public Register HOST-factory eager Restore split preserves exact legacy return objects outside Functions gate while compiler source factories remain deferred. Compiler source factories never construct during decode. Legacy public HOST factories retain existing selected decode or owner-preparation timing outside gates; no new ingress path or test weakening is introduced. First failed full and same-DLL RED remain historical; only newly bound corrected Main gates are publication authority.

Audit date: 2026-10-09. Reuse is accepted for specific primitives, never as an assertion that a CLR library reproduces the entire Erlang contract.

| Candidate | Source/license evidence | Decision and validation |
|---|---|---|
| BigInteger | [runtime source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Runtime.Numerics/src/System/Numerics/BigInteger.cs), .NET MIT license | Reuse arbitrary precision arithmetic, explicit sign/endianness for ETF. Local boundary and 200 deterministic integer roundtrip cases. Numeric comparison has an Erlang-specific rational implementation. |
| CLR async/Tasks | SDK/runtime APIs, installed .NET license/third-party notices | Reuse continuation scheduling and wakeups; explicit ProcessContext models lifecycle. 1,000 suspended processes tested. No assertion of BEAM fairness or preemptive execution. |
| Channels | [official API](https://learn.microsoft.com/dotnet/api/system.threading.channels) | FIFO consumption does not implement selective receive. Not used as mailbox storage. Custom scanning and preservation are tested. |
| Roslyn | Pinned SDK's Roslyn/bincore assemblies, product 5.9.0-1.26379.115; [upstream MIT license](https://github.com/dotnet/roslyn/blob/main/License.txt), installed SDK library license/notices | Reuse C# lexical boundaries. Erlang grammar and semantics use dedicated C# parser/analyzer. Tested raw strings, comments, ordinary fun calls and C# switch coexistence. SDK direct references are provisional until independently versioned compiler packaging. |
| Akka.NET | [ActorCell source](https://github.com/akkadotnet/akka.net/blob/dev/src/core/Akka/Actor/ActorCell.cs), [mailbox docs](https://github.com/akkadotnet/akka.net/blob/dev/docs/articles/actors/mailboxes.md), [Apache-2.0 notice](https://github.com/akkadotnet/akka.net/blob/dev/LICENSE) | Not adopted as Erlang runtime. Default mailbox/unhandled-message and parental-supervision contracts do not establish Erlang selective receive, links or monitors. Inspected upstream material; no pinned adaptation or differential compatibility evidence. |
| saleyn/otp.net | [upstream repository](https://github.com/saleyn/otp.net) | Investigated as transport/term candidate. README says it is being phased out toward NFX.Erlang. Exact source/license retrieval was incomplete; modern OTP 29 protocol and signed-zero/map contracts not verified. No code copied; retain as a candidate for distribution audit. |
| takayuki/Erlang.NET | [upstream repository](https://github.com/takayuki/Erlang.NET) | Historical jinterface-derived implementation; repository has EPLICENSE and no published release visible in inspected snapshot. Source/maintenance/OTP29 contract audit incomplete. Not imported; do not infer current compatibility from historical README. |
| Orleans, Pipelines, Immutable collections | No component-level audit yet | Not adopted. Investigate only when an applicable component is next, then record source/license and behavioural tests. |

No third-party actor or ETF code was incorporated. New implementations were written against the observable contracts of the pinned reference. Existing candidates still need a deeper source and maintenance audit before future reuse. There is no live differential verification of any candidate at this checkpoint.

Part 004 map-source audit: reused the existing MapTerm exact-key equality/order and BCL Dictionary storage, whose primitive reuse is already recorded above. Inspected MapTerm/Pattern source and the pinned OTP expressions manual plus lib/compiler/test/map_SUITE.erl. General .NET dictionaries do not supply Erlang syntax, key-binding scope, duplicate pattern clauses or guard-failure semantics; these were implemented in the existing C# parser/analyzer/evaluator. No new package or third-party implementation was imported, and no reference code was copied. Local regressions establish the tested subset; exact-version oracle comparison remains unrun.

Part 005 map-BIF audit: inspected pinned erts/emulator/beam/erl_map.c (map_size_1, map_get_2/maps_get_2, is_map_key_2/maps_is_key_2) and lib/stdlib/src/erl_internal.erl guard/type-test declarations. Reused MapTerm.Get/TryGet/Entries and CoreModules.Boolean. No external package is necessary for these existing term operations; no code was copied. The compiler guard whitelist exposes only the audited erlang functions, not arbitrary maps module calls.

Part 006 bit-construction audit: reused immutable BitString and BCL BigInteger bit operations. Inspected the pinned Bit Syntax Expressions manual, lib/stdlib/src/erl_bits.erl default/merge rules and HOWTO/INSTALL.md headless dependency guidance. No external serializer implements the source size/unit/evaluation contract directly, so construction was implemented in the existing compiler/evaluator. No new package or copied source; no performance equivalence claim. BCL shifts implement low-bit truncation explicitly, with Erlang sizes/byte order validated separately.

Part 007 bit-BIF audit: inspected pinned erts/emulator/beam/erl_bif_guard.c bit_size_1/byte_size_1, erl_bif_op.c is_bitstring_1 and erl_internal guard declarations. Reused BitString.BitLength and type identity; byte-size arithmetic uses a long intermediate to avoid overflow when rounding. No new dependency or copied implementation; current int-sized representation remains narrower than all BEAM resource limits.

Part 008 oracle-transport audit: inspected pinned erts/preloaded/src/init.erl native argument decoding, lib/stdlib/src/unicode.erl characters_to_list (UTF-8 binary decoding), erl_scan:string, erl_parse:parse_exprs and erl_eval:exprs/new_bindings. Reused BCL Encoding.UTF8/Base64 and the oracle's public scanner/evaluator; no dependency or copied source. Unicode source is encoded separately from the ASCII native command, so locale/native-name decoding cannot corrupt it. This code is development test infrastructure only; production remains independent of Erlang/BEAM.

Part 009 bit-pattern audit: inspected pinned expressions.md bit syntax value/guard-size/unit rules and lib/compiler/test/bs_match_SUITE.erl size_shadow_1/2/3. Reused immutable BitString, BigInteger, existing transactional Pattern.Match and synchronous guard evaluation. External actor/serialization candidates do not implement source-pattern binding rules, so matching extends the current C# compiler. No package or copied implementation. Binary slices currently copy and integer extraction shifts per bit; no performance equivalence claim. General pattern scope and all reference-suite cases remain unverified.

Part 010 fun-scope audit: inspected pinned expressions.md Fun Expressions shadow/local-binding contract, existing clause validation, transactional selection and closure capture. Reused those C# components with a fresh captured scope per attempted clause. The old union of every clause's head names removed captures needed by a different clause. No package, copied implementation or new MFA; full named/external fun and scope/oracle coverage remain pending.

Part 011 bit-size grammar audit: pinned lib/stdlib/src/erl_parse.yrl permits prefix_op expr_max for segment values, but only expr_max for segment sizes. Reused existing primary-expression parser and diagnostics; unparenthesized prefix sizes now fail compilation, while parenthesized unary sizes retain runtime validation. No dependency or copied grammar implementation. Real remote report establishes 52 tested comparisons only; later size BIFs, patterns and capture regressions were not reached.

Part 013 float-segment audit: inspected pinned system/doc/reference_manual/expressions.md, lib/stdlib/src/erl_bits.erl, erts/emulator/beam/erl_bits.c (erts_bs_put_float/erts_bs_get_float_2 and binary16 rounding), erts/emulator/beam/big.c (big_to_double), lib/compiler/src/v3_core.erl (integer literal coercion), erts/emulator/test/bs_construct_SUITE.erl fp16/coerce_to_float and bs_match_misc_SUITE.erl. Sizes are 16/32/64 for construction; the matcher additionally accepts zero-width positive zero. Nonfinite decoded values fail matching. Narrowing overflow may produce infinity bits in a binary, as demonstrated by the pinned fp16 test, while term floats remain finite. Integer coercion rounds to nearest, ties to even; a raw .NET BigInteger cast truncates and is unsuitable here.

Reused BCL BitConverter/BinaryPrimitives and System.Half. Inspected the actual [v10.0.0 Half source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Half.cs): the double operator rounds directly with a sticky bit, avoiding double-to-single-to-half double rounding. .NET MIT notices already apply; no new package or copied implementation. Added explicit integer rounding using existing BigInteger primitives and Math.ScaleB. Permanent checks include all 63,488 finite half encodings, direct-rounding traps, integer ties/sticky bits and the largest finite double boundary. Current bit extraction copies/shifts; no performance equivalence claim. Selected remote float comparisons are pending at this implementation checkpoint.

Part 014 UTF-segment audit: inspected pinned expressions.md Unicode segments/string sugar, erl_bits.erl check_size_unit_1, erl_bits.c UTF8/UTF16 construction and matching helpers, and erts/emulator/test/bs_utf_SUITE.erl roundtrip/illegal-sequence/unaligned contracts. Valid values are integers 0..D7FF/E000..10FFFF, including noncharacters; surrogates, negative/oversized values and nonintegers are invalid. UTF8 ignores endian, UTF16/32 obey it, and explicit sizes/units are prohibited. Reuse [System.Text.Rune](https://learn.microsoft.com/en-us/dotnet/api/system.text.rune?view=net-10.0) scalar validation, EncodeToUtf8 and status-based DecodeFromUtf8/DecodeFromUtf16, plus audited BinaryPrimitives for byte order. BCL MIT licensing/notices already apply; no package or copied decoder. Accept only OperationStatus.Done, never the replacement value returned on invalid/incomplete decoding. Compiler binding/rollback and bit offsets remain custom Erlang logic. This audit precedes the implementation; actual regression/oracle scope is recorded in the part checkpoint.

Part 015 shared numeric-coercion audit: before implementation inspected pinned erl_arith.c mixed plus/minus/times/division and big.c big_to_double. Mixed arithmetic and integer / convert each operand to a finite double first, using nearest-even rounding; a nonrepresentable operand raises badarith even when the final mathematical result would be zero. CoreModules still used raw BigInteger casts, independently of the part 013 bit-segment fix. Reused that already audited rounding algorithm in Integer.TryToDouble and applied it to both runtime arithmetic and compiler float segments/literals. Failure returns false; call sites keep their own badarith/badarg/compile-diagnostic contract. No new package/license/copied implementation; exact numeric comparison remains rational and is not changed to rounded comparison. Six source/error/guard/direct boundary regressions and six oracle additions test this specific gap; complete arithmetic still needs full input/error/stack coverage.

Part 016 UTF-size audit correction: exact run 37953748714 stopped at explicit :undefined UTF size. Pinned erl_lint.erl bit_size/pat_bit_size and erl_eval.erl check_command reject it before evaluation: noninteger explicit expressions become unknown, which erl_bits rejects for UTF. The undefined forms accepted by the lower-level erl_bits helper are internal default/compiler representations, not authorization to accept this source form. Removed the parser normalization, replaced the invalid positive test with construction/pattern diagnostics for all three UTF types and corrected the corpus. No dependency or copied source. Earlier part 014/015 entries remain dated history; current docs use the corrected source contract.

Part 018 readability/reuse audit: reused the installed .NET SDK Roslyn whitespace formatter and existing Roslyn assemblies for a transient source-token/value comparison. No new package, copied implementation or license change; existing .NET/Roslyn MIT notices apply. Solution-mode formatting encountered a sandbox MSBuild named-pipe permission error; folder-mode whitespace formatting avoided workspace loading and passed, followed by verify-no-changes. Reviewed constant replacements by domain meaning, including equal-value contracts kept distinct. The transient audit evaluates the actual compiled const fields and compares normalized token streams against parent 2e1997abfed427c03e73d672364371b94fd3afe1; comments/whitespace are ignored. It is value-preservation evidence, not full semantic/reference compatibility proof. The native-Erlang hybrid Program.cs was excluded from the C# formatter and validated through the existing build pipeline.

Part 019 compiler-constant audit: inspected existing lexer/parser/semantics/bit-pattern/hybrid diagnostics and their literal fixture expectations. Reused existing C# const fields, unchanged interpolation and the installed SDK Roslyn formatter/token parser. No new semantic algorithm, dependency, copied source or license change. The transient token audit expands actual compiled values on both baseline/current sides and inlines ten diagnostic builders with original argument syntax; four existing implementation token streams match. BitSyntaxConstants additions and new diagnostic/token catalog definitions are separately reviewed, not claimed as matched baseline files. Grammar, source specifier values, diagnostic codes/text/offsets and source-unit limits remain unchanged; no pinned OTP semantic re-audit or oracle run is required for this organization-only change.

Part 020 file-layout audit: reused installed SDK Roslyn to identify namespace-level declarations and preserve their original syntax rather than split with textual brace searches. No new dependency/copied implementation/license change; existing MIT Roslyn audit applies. The transient splitter checks target paths/collisions, copies original imports, leaves nested types intact and preserves top-level statements. An initial Windows separator mismatch in its same-file collision check stopped at the unchanged CSharpFeatures original; the three task-generated helper outputs were removed, the path comparison corrected to absolute normalized paths and the splitter rerun. Final verification reparses the Git baseline and all current ordinary source files after formatting, matching namespace/type keys and declaration token SHA256 values. Native-Erlang Program.cs has no namespace-level type and remains handled by the hybrid pipeline. No semantic algorithm or OTP contract changes; reference semantic re-audit was not required.

Part 021 tooling/reuse audit: reviewed installed pinned SDK Roslyn compiler/workspace/formatter assemblies and reused AdhocWorkspace, MefHostServices and Formatter.Format without MSBuild workspace loading. The development-only Erlang.Style project references SDK DotnetTools/dotnet-format assemblies and their System.Composition dependencies; no external package, copied implementation or production runtime dependency. Existing Roslyn/.NET MIT notices apply. Added syntax-aware trivia edits for repository rules and indentation seeds for wrapped lists; standard folder CLI formatting did not indent those newly wrapped lists correctly. The style tool reaches a fixed point and checks it; an independent malformed fixture fails before formatting and passes afterwards. .gitattributes fixes C# LF checkout endings. Only the pinned SDK was validated.

Process/OTP/ETF/compiler/tool/oracle constant replacements reuse existing domain contracts and preserve compiled string values; no semantic algorithm change or new pinned-source claim. A transient token audit reads Git stdout/stderr concurrently to avoid pipe backpressure from numerous CRLF warnings; the blocked prior read was interrupted and corrected. The final audit covers 71 existing C# files, expands 74 additional constant references and substitutes diagnostic builder arguments, with zero mismatches. Added error-reason catalog fields and new tool/catalog definitions are reviewed separately. Historical changelog migration is verified by reverse-link rebasing and exact part-body/order comparison. Full local build/integration and style probes provide current evidence; historical oracle scope is unchanged.

Part 022 ETF numeric audit: inspected pinned OTP-29.1.1 erts/emulator/beam/external.h before extracting tags; verified all 27 actually used tag constants plus VERSION_MAGIC against the macro values. Reused existing BinaryPrimitives, BigInteger, Encoding and ZLibStream implementation unchanged; no package, copied implementation or license change. Semantic constants separate wire tags/header/field layout from local resource bounds and compression buffer tuning. Actual compiled values expand to the identical original token stream across ExternalTermFormat.cs (97 extra references); existing literal ETF vectors/random roundtrips/invalid-input tests remain independent. No new semantic algorithm or reference-suite claim. Initial package consumer build stopped when the packaged tool child exited 1; a separate concurrent PowerShell startup reported CoreCLR GC initialization failure. Exact cause was not established; the full script retry passed without source changes. Saved initial-failure metadata separately from the successful reports.


Part 023 layout audit: reused the existing SDK Roslyn SwitchExpressionSyntax, trivia insertion and Formatter.Format pipeline; no new library, copied implementation, production dependency or license change. Existing .NET/Roslyn MIT notices apply. Reviewed all three compact switch expressions and kept their token streams unchanged. An independent guarded-pattern fixture demonstrates check failure, formatting repair and fixed-point success without changing string literals. A transient SDK token audit separately confirms three files against 90cfc50; the intentional style-tool rule is excluded from token equality and covered by the probe. Its first concurrent dotnet run build exited 1 without compiler diagnostics; sequential dotnet build -m:1 and no-build audit succeeded without edits. Cause was not established. Full local validation passed on its first run; no oracle rerun or pinned-source semantic claim is needed for whitespace changes.


Part 024 string segment audit (2026-10-10): inspected pinned OTP-29.1.1 lib/stdlib/src/eval_bits.erl eval_field/make_bit_type/eval_exp_field and erl_lint.erl good_string_size_type. Size is evaluated once, reused for each codepoint, and an empty string validates scalar zero but emits no bits. Non-default non-UTF strings are disallowed in patterns. Reuse existing C# Cons/BigInteger, BitConstruction integer packing and BitFloat IEEE encoders; BCL byte/float primitives cannot replace Erlang string evaluation and pattern contracts. No new dependency/copied source/license change. SDK Roslyn stays the existing development/compiler tooling. Add string-origin metadata to preserve the AST distinction and generated code; keep ordinary list-valued expressions scalar and invalid as numeric segments. Pattern errors remain explicit. Local and pinned-oracle validation are recorded at the checkpoint.

Part 025 correction audit: exact-version run 37998319734 built OTP successfully and matched 174 cases, then aborted before evaluation on static <<"":all>>. Re-read pinned erl_lint bit_size/bit_size_check: literal all is legal only for binary type; variable sizes resolving to all remain runtime checks. Reuse existing parser literal/type classification, with a domain-owned size atom and diagnostic; no copied source/new library/license change. Preserve initial artifact/head/counts and replace the illegal runtime fixture with a dynamic-size fixture. This is a concrete lint mismatch correction, not an oracle infrastructure success or completed 183-case result.

Part 026 evidence audit: reused the existing pinned development-only workflow and SDK Roslyn syntax parser for corpus/layout provenance, with no production/runtime changes, package or copied implementation/license change. Downloaded raw oracle/CI artifacts; verified source build, exact heads, reported baseline/version, completeness, counts and ZIP hashes. The first transient corpus helper build lacked the Microsoft.CodeAnalysis extension-method import; fixed before final audit. A transient layout dotnet run build exited 1 without diagnostics; explicit sequential dotnet build -m:1 and no-build run passed without source edits, cause not established. Final audit confirms previous 160 sources plus 23 current additions and 117 individually named namespace types. Broad compatibility stays partial despite selected oracle success.


Part 027 lists/report audit (2026-10-10): inspected pinned lib/stdlib/src/lists.erl nth/nthtail/seq clauses and current CoreModules/Cons/registry plus explicit-export/BIF inventory. Enumerable.ElementAt/Skip/Range are unsuitable for arbitrary BigInteger indices, improper-list prefix/tail rules and OTP-specific function_clause versus badarg errors. Reuse existing immutable Cons and BCL BigInteger primitives; implement guarded traversal/sequence construction in original C#, no OTP implementation text copied or new dependency/license change. Sequence length is limited to int.MaxValue in this CLR implementation; larger requests give system_limit and full resource equivalence remains pending. Readiness uses actual registered MFAs/direct passed tests joined to pinned explicit exports plus BIF declarations, with source-inventory limitations exposed. API presence ratios are distinct from semantic compatibility and component milestones; do not invent a weighted module completion percentage.

Part 028 reuses the existing pinned workflow, BCL artifact/hash tools and SDK Roslyn corpus parser to verify the complete 219-case/same-head CI evidence. No executable implementation, library, production dependency, copied reference implementation, public package or license change.

## Part 029 — Lists reverse/key-search source and reuse audit

Read pinned lib/stdlib/src/lists.erl reverse/1 clauses and reverse/2/keyfind/keymember/keysearch BIF declarations, erts/emulator/beam/erl_bif_lists.c keyfind and erl_term.h SMALL_BITS/MAX_SMALL. reverse/2 already exists; reverse/1 has a short-invalid-input reason mismatch. Key search skips non-tuples/short tuples, stops before an improper suffix after a match, validates positive small-integer position first and otherwise reports badarg. The 64-bit reference uses 60 signed small bits (maximum 2^59-1). Its small-integer Key/float-element fast path compares the rounded double, whereas other numeric terms use general comparison; preserve that deliberate path separately from exact membership/map keys.

Considered existing LINQ Reverse/Any and BCL collection searching: these do not preserve reverse/1 clauses, tuple-position checks, early improper-tail termination or the native key comparison path. Reuse immutable Cons/TupleTerm, existing numeric comparator and audited Integer.TryToDouble with original iterative C#. Microsoft BCL/SDK are existing dependencies; no new library, copied OTP implementation, production BEAM dependency or license change. The position bound is explicitly the pinned 64-bit reference contract, not a general .NET collection limit. Permanent tests and live selected reference cases will verify both numeric directions and boundaries.

Part 030 reuses existing pinned workflows, SDK Roslyn corpus parsing and BCL JSON/hash tools for complete 249-case/same-head CI provenance. No new library, copied implementation, production dependency or license change. Reviewed existing OracleProtocol/Parser module entry points for the next separate compiled-reference-module track; no implementation or result is claimed for that track.

## Part 031 — Compiled-module oracle and Roslyn reuse audit

Inspected pinned compiler compile:forms/2 (binary output, return_errors/return_warnings) and kernel code:load_binary/3, existing OracleProtocol Unicode/Base64 transport, CodeGeneration.CompileModule and ModuleDefinition.Register. Current .NET SDK/Roslyn is already used by the compiler/style tools (Roslyn open-source MIT license; installed Microsoft .NET library terms are separate, existing notice scope unchanged). Reuse those SDK assemblies and BCL collectible AssemblyLoadContext rather than introduce a scripting/compiler package, shell temp-source quoting or a production BEAM dependency. Compile source forms to a reference BEAM binary with normal optimizations, load it in a fresh development oracle process and invoke run/0; generate C#, emit an actual .NET assembly and retrieve its ModuleDefinition in an unloadable context. Original fixture modules and independent expected values remain test data, not copied OTP implementation. Report expression and compiled-module tracks separately, with source/generated hashes and compile failure infrastructure evidence; preserve all 249 expression cases. Default compiler optimizations are tested only on selected fixtures, not claimed fully equivalent.

Part 031 local SDK/style and restore initially failed with OutOfMemoryException before new code compilation. Successful retry used only process-local processor/node-reuse settings; cause was not established and unrelated host processes were not stopped. Permanent generated-assembly tests and full validation passed; remote checks remain pending.

Part 031 license/version evidence: installed CSharp Roslyn file version 5.900.26.38015, product 5.9.0-1.26379.115+14fbf8d5271c98133561eb55185fdb05b286f578. Read C:/Program Files/dotnet/LICENSE.txt (Microsoft .NET library terms) and the [official Roslyn project license](https://github.com/dotnet/roslyn/blob/main/License.txt) (MIT). An exact product-source SHA license fetch was unavailable; repository license and installed-binary version evidence are kept distinct. Internal SDK reuse adds no new production distribution or library license choice.

Part 032 reuses the existing pinned workflows, SDK Roslyn syntax parsing/code generation and BCL JSON/SHA tools to preserve 249-expression/14-module/same-head 361-test evidence. No new dependency, copied reference implementation, production BEAM requirement or license change.

## Part 033 — Bounded immutable atom reuse and protocol constants

Inspected Atom.Name (read-only string), TermOrder name equality/hash, parser and ETF factory calls, and pinned OTP-29.1.1 erts/emulator/beam/atom.c: erts_atom_put_index uses atom-table lookup/insertion and erts_atom_put returns its identity. No OTP implementation is copied. The CLR representation continues to compare atom names, not object identity; it does not implement the full BEAM atom table or its resource limits.

Reuse the installed .NET BCL FrozenDictionary with ordinal string keys for ten explicitly selected common names. Fixed initialization and read-only access provide concurrent sharing without locks or retaining arbitrary application input. String.Intern or an unbounded ConcurrentDictionary would retain every encountered name and is rejected for this scope. Weak/global LRU interning adds unnecessary policy/overhead for the requested common values. No new dependency, license choice or public package; existing BCL/SDK license decisions above apply. CommonAtomNames describes value spellings only; independent domain constants (I/O success, evaluator empty sequence, oracle outcome) retain their distinct semantic names. Selected object identity/allocation checks are correctness evidence, not a measured throughput claim.

The SDK-backed style formatter also needed a documentation-trivia fix: insertion uses the full comment boundary including ///. Reuse existing Roslyn APIs; the development test harness references the existing style executable for permanent comment-preservation/idempotence regressions. No production dependency on the style tool or BEAM is introduced.

## Part 034 — Compiled bit evaluation and closure fixture expansion

Inspected pinned OTP-29.1.1 lib/stdlib/src/eval_bits.erl expr_grp/expr_grp1/eval_field: field value and size expressions are evaluated in source order before binary creation/type validation; modified string sizes share this staged path. Also inspected lib/compiler/test/bs_construct_SUITE.erl side_effect and bad-size sections, and local Execution/BitConstruction/Semantics closure handling. Fixtures are original small modules, not copies of the OTP suite. Compare actual generated C# Release assemblies with default-optimized compiled BEAM, since erl_eval evidence alone cannot establish compiled outcomes.

Reuse existing parser/evaluator, process dictionaries for observable order, immutable terms, SDK Roslyn compilation and fixed-baseline oracle protocol. No candidate external runtime library improves this focused semantic comparison; .NET expression/JIT evaluation order is not substituted for the Erlang contract. No new dependency, copied implementation or license choice; existing SDK/BCL license evidence applies. Independent expected payloads remain literal fixture data; success/failure wrappers reuse their own domain constants. Resource/stack/optimizer equivalence beyond selected inputs remains unverified.

## Part 035 — Construction binding scope correction from aborted oracle

The part034 reference run38014541956 atc9ca96a confirms249 expressions and19 modules, then aborts compiling the invalid sibling binding fixture with erl_lint unbound_var S. Complete=false,268 executed; this is not275/275 proof. Read pinned erl_lint.erl expr_bin/bin_element: every field value and size is checked against the same incoming variable table, then bindings are merged/exported after the binary. Local Semantics had incorrectly propagated bindings from one field into sibling expressions.

Reuse HashSet scope snapshots and existing ERL006 diagnostic for independent value/size checking, merge exports afterward. Keep runtime evaluation order separate from compile-time visibility; pattern segment binding order remains unchanged. Move the invalid fixture into a dedicated compiler-diagnostic track and use a valid exported-after-binary module plus independent-binding/prebound positive cases. Reference compile errors return normalized reason terms; scanner/parser/process failures still abort as infrastructure. Compare specific OTP unbound_var reasons and independent C# code/message expectations, not merely any rejection. Existing SDK/BCL/compiler infrastructure suffices; no new dependency, copied code, production BEAM requirement or license choice.

Part036 reuses the existing pinned three-track workflow, BCL JSON/SHA/artifact tools and independent fixtures for complete282/282 corrected-head proof and same-head389-test CI. No executable source, external dependency, copied implementation, production BEAM requirement, public package or license choice changes in this evidence checkpoint.

## Part 037 — Audited last and split list traversal

Read OTP-29.1.1 lib/stdlib/src/lists.erl last/1, last/2 and split/2, split/3. Reuse existing immutable Cons/Nil, arbitrary-precision Integer and ListOperations.Reverse; implement iterative traversal. BCL LINQ Last/Take/Skip are candidates but cannot preserve Erlang badarg versus function_clause, arbitrary improper tails or original suffix identity without a semantic adapter. Existing traversal primitives suffice; no external package, copied reference code, production BEAM dependency or license change. The reference is the contract, not a source transplant. Big indices are not narrowed; list length bounds traversal. Resource exhaustion and reference stack/annotation equivalence remain outside this part.

Part038 reuses pinned workflow, SDK Roslyn source/hash/layout audits and BCL JSON/SHA artifact tools for complete304/304 reference and same-head414-test CI. No new library, copied reference implementation, production BEAM dependency, public package publication or license choice. A direct dotnet run build of the optional layout helper failed without useful captured diagnostics; explicit serialized build -m:1 -nr:false then --no-build execution passed, with136 types and no violations. Root cause remains unconfirmed; mandatory production pipeline and remote CI passed.

Additional existing C# reuse audit: src/Runtime/Erlang.Terms/Collections/Lists/Cons.cs exposes immutable Head/Tail, but Cons.Items enforces proper termination with badarg. Using it for last would change function_clause, and enumerating a suffix for split would destroy the intended arbitrary-tail boundary. Dedicated traversal therefore reuses the term representation and Reverse, not the proper-list-only enumerator. Integer.Value is BigInteger and retains unrestricted count arithmetic.

## Part 039 — append/1 and existing member/2 contract audit

Inspected pinned lists.erl append/1 singleton/general/empty clauses and erts/emulator/beam/erl_bif_lists.c lists_member_2. member/2 already exists in CoreModules as Cons.Items(...).Any(x => x.Equals(key)); Term.Equals delegates to exact TermOrder comparison. Existing lazy enumeration preserves early match before an improper tail and badarg on exhausted malformed input. Retain that implementation and add nested exact-equality/early-match regressions instead of counting an existing MFA as new.

For append/1, reuse immutable Cons/Nil and existing Cons.From/Items as the append/2 operation; collect outer prefixes first, then fold right to left with the last element untouched. This preserves recursive reference error ordering without CLR recursion. Cons.Items alone is unsuitable for the outer spine because its malformed-tail badarg differs from required function_clause; flattening via LINQ SelectMany also rejects or flattens arbitrary final tails. No new dependency, copied reference code, production BEAM or license change. Resource/reduction fairness and error stacks remain unfinished. Names for append/member move into their list-domain catalog without conflating atom meanings.

Part040 reuses the pinned oracle/Windows CI workflows, SDK source/generated/layout audits and BCL JSON/SHA artifacts for complete330/330 and same-head442 tests. Existing member/2 remains unchanged apart from named export spelling; append/1 is the sole new MFA. No external dependency, copied reference implementation, production BEAM, public NuGet or license change. Source representation/resource/reduction/stack limitations remain explicit. Optional audit helpers built explicitly with -m:1 -nr:false before --no-build execution; no transient helper failure in this checkpoint.

## Part 041 — Duplicate and nested flatten contracts

Read pinned OTP-29.1.1 lists.erl duplicate/2, duplicate/3, flatten/1, flatten/2 and do_flatten/2. Reuse immutable Cons/Nil, Integer/BigInteger and BCL Stack/List representation. Inspected existing Cons.From/Items: proper-list-only enumeration raises badarg and cannot preserve flatten function_clause; LINQ Repeat requires int count and recursive SelectMany neither models nested term lists nor preserves arbitrary opaque leaves and unflattened final tail. Independent iterative constructors and explicit list-spine frames are appropriate; no external package, copied reference implementation, production BEAM or license change.

Flatten uses tail-first explicit traversal to match reference recursion while avoiding CLR recursion; only Cons/Nil heads are flattened, opaque terms remain shared, and flatten/2 accepts a Cons or Nil tail (including improper Cons) without traversing it. Duplicate retains the original element objects. ListDuplicateLimits.MaximumLength=int.MaxValue is a separately owned local allocation bound, not shared with ListSequenceLimits just because values coincide. Counts above it raise local system_limit before narrowing/allocation; this is not a claim about pinned OTP resource equivalence. Do not execute huge positive reference allocations. Resource exhaustion below that bound, reductions/fairness and error stacks remain unfinished.

Part042 reuses pinned workflows, SDK source/generated/layout audits and BCL JSON/SHA artifact tools for complete355/355 and same-head472 tests. No dependency, copied reference implementation, production BEAM, public package or license change. Duplicate local length/resource guard is not promoted to reference compatibility. Explicit serialized audit builds and --no-build execution passed;137 namespace-level types have no filename/multiple-type violations.

## Part 043 — Constant catalog extraction

Reuse existing SDK Roslyn syntax APIs (previously audited MIT) and BCL JSON/file/process helpers for a development-only token/value audit. No candidate implementation/package is needed for semantic names; no new dependency, copied OTP implementation, production BEAM, public NuGet or license change. Catalog ownership is reviewed per call/pattern/grammar context rather than merging by equal text. Full472-test integration and unchanged322/28/5 corpus/generated hashes support this representation-only change; historical pinned proof remains scoped to3c138b2. An ignored audit helper initially lacked the Microsoft.CodeAnalysis extension-method import; repaired helper build/audit passed, production build/tests did not fail.

## Part 044 — If expression implementation audit

Read pinned OTP-29.1.1 erl_eval.erl if_clauses/guard/guard0/guard1 and erl_lint.erl if/icrt_clauses/icrt_clause/icrt_export, plus erl_parse.yrl if_clauses grammar. Reuse existing C# Clause (empty pattern list), guard alternatives, ordered Execution.Select and branch scope merge/tail-call machinery. No actor/parser package reproduces these contracts; existing SDK Roslyn is only a C# lexical/code-generation primitive (previously audited MIT), not Erlang semantics. Keep production independent of BEAM; use exact pinned development oracle for values, errors and compiled behavior. No external dependency/copied implementation/license change. New Expr.If owns its AST identity; error/diagnostic text belongs in existing domain catalogs. C# if statements must retain their syntax; hybrid detection inspects candidate guard arrows at top-level before lowering.
Part045 reuses pinned oracle/CI workflows, SDK audits and BCL JSON/SHA provenance tools for392/392 and same-head516 tests/full integration. No external dependency, copied reference implementation, production BEAM, public package or license change. Preserve original corpus and independently specified new outcomes rather than treating oracle/implementation agreement alone as fixture correctness. Local part044 full validation remains separately scoped.

## Part 046 — Begin and expression operators audit

Read pinned OTP-29.1.1 erl_parse.yrl ordinary prefix/mult/add/comparison/list/catch operator grammar and inop_prec/preop_prec; erl_eval.erl block/catch/operator evaluation, short-circuit values and independent strict operand bindings; erl_lint.erl block/catch/short-circuit unsafe/export rules; erts/emulator/beam/erl_arith.c integer bitwise and signed/large shifts. Reuse existing AST/evaluator, BigInteger infinite signed bitwise primitives and arithmetic right shift (BCL/.NET MIT previously audited). No parser/actor package models these language contracts; SDK Roslyn remains only lexical/codegen infrastructure. No external dependency/copied OTP implementation/production BEAM/license change. Named precedence and CLR bit-index resource bounds have separate owners. Implement ordinary expression operators; record access/construction, generators and maybe ?= are construct-specific grammar, not standalone ordinary operators. Catch logical stack frames retain actual operation/call arguments but are not full OTP stack/source annotations; exact error reason/class and stack shape are separately tested. Avoid huge positive allocation oracle cases; enormous bignum shifts with guaranteed reference early bounds are safe.
Part047 reuses existing pinned oracle/CI, SDK/BCL source/hash/JSON provenance and readiness tools.484 selected comparisons and same-head614 tests pass; no new dependency/copied implementation/production BEAM/public package/license change. Preserve old contracts and independent expected new outcomes. Catch logical stacks/local shift resource bounds are explicitly outside full OTP trace/allocation proof; local full pipeline remains part046.

Part 048: accept a source-directed Apache-2.0 adaptation of pinned erl_eval expr_list/cons/ordered-dictionary merge and erl_lint independent expression-list walk. CLR Dictionary/HashSet/ValueTask are storage/execution primitives, not replacements for Erlang scope semantics. No compatible drop-in parser/actor library was established by prior candidate audits; use the authoritative baseline rather than adding a package. Preserve Ericsson copyright/SPDX and modification notices; OTP-PORTS.md accompanies both local packages. No production BEAM or public package publication. Name-only lint state and full traces remain explicit deviations.

Part050: inspect pinned v3_core safe_list/iexprs/known-variable group and uexprs match lowering after the observed interpreted-versus-compiled tuple conflict. Reuse BCL/ported exact binding helper with a separate compiled subset adapter; do not change correct erl_eval behavior. Independent closure environments are retained. No complete Core IR/optimizer port is claimed. Keep Apache notices for erl_eval/v3_core and modification/subset labels, include updated register in packages. Fixture correction is dictated by retained reference output, not fitted to current C# behavior.

Part051 reuses existing exact source-built OTP/CI, SDK/BCL hashes and readiness tooling.522/522 and same-head652/full CI verify the selected split binding policies, preserving failed part049 data and an explicit compiled fixture correction. No executable/dependency/license change here. Full Core/lint/grammar/stacks/resources remain unported; existing source notices/port register retained.

Part052: audited pinned erl_eval map update/eval_map_fields, erl_lint map_fields/vtupd_export_expr_list and v3_core expr_map/map_build_pairs_1. Reuse BCL Dictionary/ValueTask and existing source-directed binding adapters; no drop-in package established by previous candidate audits, no new dependency. Retain the privately owned exact-key dictionary already built by MapTerm instead of throwing it away and scanning sorted entries on lookup. The index is not exposed; owned sorted read-only entries still define ordering/printing/hash. Tradeoff: retained dictionary memory per map. This original C# storage optimization is separate from Apache-2.0 source-derived map scope adaptation. Preserve source notices and package register. Cross-runtime performance remains unmeasured; local before/after lookup measurements cannot establish superiority to BEAM.

Part 053 reuses exact pinned source-built oracle/CI, SDK/BCL provenance and readiness tools.543/543 selected comparisons and same-head 676/full CI verify selected map scopes/errors/keys. No new executable dependency/license change or full Core/runtime/OTP/performance claim. Local lookup microbenchmark remains separately scoped part052 evidence.

Part054: inspect pinned eval_bits expr_grp/expr_grp1/eval_field/create_binary, erl_lint expr_bin/bin_element/bit_size, v3_core expr_bin/expr_bin_1/bitstr and emulator i_bs_create_bin/erts_bs_put_float. Reuse existing SDK/BCL Dictionary, ValueTask, BigInteger and bit encoder; no new dependency/drop-in parser or runtime package. Adapt the eval_bits evaluation-before-materialization control flow with Ericsson AB1999-2025 Apache-2.0 notice; compiled path remains the v3_core-guided existing Core subset adapter. Interpreter materializes fields in order, while BEAM bs_create_bin can check sizes before float encoding. Preserve that distinction and avoid enormous allocation probes. Independent function captures require compiled child scopes; full Core known-variable states and JIT/error-info/resource parity remain unported. No performance superiority claim for this semantic increment.

Part056 correction: retained exact part055 output proves binary compiled pre-expressions are sequential (v3_core expr_bin_1 concatenates Eps; bitstr appends value and size pre-expressions). The safe_list independent-child adapter is inappropriate for binaries. Reuse the eval_bits sequential C# loop for both modes; preserve distinct float materialization order. Correct exactly the four newly added compiled expectations to official badmatch99/4/2/99; keep all69 source/generated hashes and all prior63 fixture expectations. No new dependency/copy/license change. Static expr_bin independent incoming Vt must not be generalized to runtime function capture scopes. Preserve failed561/565 evidence and verify a new head.

Part056 extends the correction to compiled maps after pinned expr_map/map_build_pairs_1 audit: sequential base/key/value pre-expressions, unlike safe_list sibling groups. Reuse existing map builder/sequential callback loop; four new independent compiled capture fixtures, existing static/interpreter scopes unchanged. No new dependency/license change.

Part058: inspect pinned v3_core bitstr empty-string branch and eval_bits evaluation/materialization; reuse existing ValueTask, List, BigInteger, AST and bit construction helpers, no new package. Port the dynamic integer/nonnegative precheck and elimination for empty integer/float string segments with full source notices. Preserve independent expectations and historical corpora; validate huge unused size without allocating. Full Core/constant-folding/diagnostic metadata remains partial.

Part060: audit pinned v3_core safe_list, force_safe, ulinearize_exprs and uexprs imatch/known-variable transitions alongside erl_eval expr_list/merge_bindings. Reuse BCL Dictionary, existing transactional Pattern.Match, Semantics.Variables and ValueTask callbacks; no new package/backend. Keep lexical child bindings independent from sibling match constraints to preserve closure capture. Check structural patterns immediately and retain whole RHS failure values; full known-state/FUV/lint/optimizer transformation stays incomplete. Exact prior-source fixture repro and fresh pinned comparison required before promoting proof.

Part062: inspect exact OTP-29.1.1 erl_parse try_expr/try_clause, erl_eval try_clauses/check_stacktrace_vars, erl_lint try exports/catch_clause/taint_stack_var and v3_core try/try_after/try_exception. Reuse SDK/BCL ValueTask, Dictionary, existing AST/pattern/guard evaluator and ErlangException; no new dependency or parser/runtime package. BCL exception handling is an execution mechanism, not Erlang semantics: separate protected body from of/handler execution and put after in an outer finally. Adapt source-directed control flow with Apache-2.0 Ericsson notices. Preserve existing logical stack terms; complete OTP frames, typed lint states, Core lowering and resource parity remain incomplete. Independent fixtures and fresh pinned source-built comparison required.

Part064: reuse the existing Pratt parser/constant-pattern converter after rereading pinned erl_parse pat_expr unary +/- and try optional stack productions; no dependency/algorithm import. The qualifier stop boundary must propagate into prefix operands before :Stack, preserving ordinary module calls and existing bit syntax. Original part063 valid negative-reason probe fails ERL002; retain that source/log, add independent integer/float/parenthesized reason cases interpreted and compiled, preserve all653 reference contracts/generated hashes and verify a fresh head. Existing Apache Parser modification notice applies; no license/backend change.

Part066: exact pinned erl_lint catch_clause/taint_stack_var creates a tainted GuardVt for the catch guard, then checks handler body with untainted Vt2. Existing C# marker leaked into the body, rejecting valid nested guards and fun parameter shadowing. Reuse SDK/BCL HashSet snapshots and existing clause checker; no .NET parser/runtime package or new dependency. Isolate the marker to a temporary guard scope and retain freshness checks. Add independent accepted expression/module regressions plus normalized stacktrace_guard/stacktrace_bound rejection contracts; preserve all659 historical outcomes/hashes. Existing Ericsson AB1996-2026 Apache notice applies. Full typed lint/source frames remain incomplete.

## Part 068 — maybe implementation reuse decision (2026-10-10)

Before implementation, inspected pinned erl_parse maybe_expr/maybe_match_exprs productions, erl_eval maybe_match_exprs/4 and maybe expression clauses, erl_lint maybe/maybe_match checks, and v3_core maybe_match_exprs/3 plus failure continuation lowering. Exact blobs/ranges are retained in part067/next-maybe-source-audit.json and will be copied into the implementation checkpoint. Reuse the existing Pratt parser, immutable Pattern matchers, compiled constraint scopes, async CLR evaluator and generated C# AST representation. BCL Dictionary copies provide explicit private body/else scopes and transactional conditional matching; Roslyn remains the existing hybrid lexical boundary/formatting dependency. No actor/parser package supplies these Erlang mismatch, unsafe binding or compiled pre-expression contracts; no new dependency is needed. Port the source routine's sequence/success/failure control flow, not an exception-catching approximation. Preserve upstream Apache notices for adaptations; original public code license is still unselected. Full Core lowering and annotations/warnings are outside this increment.

## Part 070 — Alias and literal list-prefix pattern reuse decision (2026-10-10)

Before implementation inspected pinned OTP-29.1.1 erl_parse pat_expr '=' and clause pattern productions, erl_eval match1 aliased patterns and '++' nil/cons(integer/char)/string forms, erl_lint independent alias pattern states and permitted prefix forms, v3_core alias consolidation and prefix-to-cons transformation, and the already-audited maybe_SUITE alias/string examples. Reuse Pattern's transactional match boundary and original key/size scope, existing immutable Cons/Pattern.List and parser AST; new AliasPattern is a separate runtime type. Do not export bindings from the left alias into the right's map keys/bit sizes; erl_lint checks both against the incoming scope. CLR collections and the existing Roslyn tools suffice; no new package or parser/runtime framework. Preserve full Apache notice for the source-directed alias matcher and existing parser/lint notices. Full compiler Core alias consolidation/warnings/records and pattern constant-expression folding remain separate work.

Part070 initial fixture correction: three new local failures came from writing Whole=<< or S=<< without whitespace. Erlang's longest-token rule reads =< then <; these are not valid alias/binary sources. Corrected only the two new source fixtures to use '= <<', preserving their intended value/scope contracts. No historical source or expectation and no lexer token rule was changed. Initial failed report/log retained in part070; final validation pending.

## Part 072 — List comprehension reuse decision (before execution implementation)

Pinned OTP-29.1.1 erl_parse.yrl list_comprehension/lc_exprs/lc_expr productions, erl_eval eval_lc/eval_lc1/eval_generator/eval_generate/eval_filter and erl_lint lc_quals/handle_generator/is_gexpr were inspected. v3_core lc_tq/lc_tq1/filter_tq/bad_generator were inspected to distinguish compiled semantics. Reuse the existing parser/AST, transactional Pattern.Match, immutable Cons and CLR Dictionary/List plus ValueTask; these are already licensed/project dependencies. LINQ SelectMany/Where alone does not provide Erlang generator shadowing, key/size input scopes, strict mismatch errors or guard versus ordinary filter failures. No external C# actor/interpreter dependency is selected. Port source control flow into an asynchronous evaluator, with a forward CLR result list instead of OTP's reverse accumulator. Generator traversal must be iterative to avoid stack growth with input length. Full Core optimization, binary/map/zip generators, comprehension assignment feature, warnings/source spans and resource/performance equivalence are outside this part.

## Part 074 — Binary comprehension reuse decision (before implementation)

Inspected pinned OTP-29.1.1 erl_parse binary_comprehension/lc_expr productions, erl_eval eval_bc1/eval_b_generate and eval_bits bin_gen/bin_gen_field1. Reuse existing immutable BitString, BitPattern decoding, BitConstruction and comprehension scope/filter traversal; BCL List/Dictionary/ValueTask and existing Roslyn suffice. No external parser/actor/package supplies the required consuming mismatch, strict remaining-tail errors or guard-filter distinction. Collect result chunks and materialize once, rather than copying a growing accumulator after every result; retain evaluation order and bit alignment. Shared bit-field scanner must preserve ordinary exact matching and distinguish consumed mismatch from exhaustion. Unsupported unsized generator fields are rejected as in erl_lint. Full Core/optimizer, zip/map/assignment forms, resource equivalence and BEAM speed are outside this increment. Consolidated upstream attribution remains in OTP-PORTS.md; do not add source license banners or commit LICENSE.local.txt.

## Part 076 — Map comprehension reuse decision (before implementation)

Inspected pinned OTP-29.1.1 erl_parse map_comprehension/map_field_exact/lc_expr, erl_eval eval_mc2/eval_m_generate, erl_lint comprehension_expr/comprehension_pattern and v3_core mc_pairs/mc_tuples/generator. maps iterator/next/foreach validation was inspected. Reuse transactional tuple patterns, private comprehension traversal, immutable exact-key MapTerm and BCL collections/ValueTask; no external package supplies these scope/error contracts. Templates evaluate each key/value pair with isolated incoming bindings; fields do not share new bindings. Accumulate key/value pairs in source order and materialize once (last exact key wins). Iterators use Erlang terms rather than opaque CLR handles. Default map traversal order is unspecified by maps API; large HAMT traversal/path encoding and custom comparison iterators need explicit boundaries. Existing CLR sorting/terms suffice for ordered/reversed iterators. No new dependency or production BEAM; existing consolidated copyright/register and Apache notice remain, LICENSE.local.txt must stay uncommitted.

## Part 077 — Compiled map template scheduling correction

Exact-source run38058777055 at59768e8 completed1066/1068: all687 expressions/73 diagnostics match; two compiled modules expose v3_core:mc_pairs value-before-key pre-expression scheduling. Retained original outputs are the independent authority for correcting only these two new compiled fixture expectations (sources/generated AST hashes unchanged). No historical631/252/67 contract changes. Inspect mc_pairs/mc_tuples/lc_tq2/is_safe/is_safe_same/uses_bound_vars/add_bound_vars before correction; reuse existing CompiledExpressionBindings constraints and semantic variable traversal. Implement a source-directed safe-template scheduling plan for the current AST, not full Core IR. Preserve reverse key scheduling while maps:from_keys remains eligible, value/key/reversed-prefix scheduling at the first fallback, then tuple order for remaining fields. No dependency/backend/license change; source provenance remains consolidated, draft uncommitted.

## Part 079 — Comparator sorting reuse decision (before implementation)

Inspect pinned OTP-29.1.1 lists:sort/2, fsplit_1/2, fsplit_1_1/2_1, fmergel/rfmergel and fmerge2/rfmerge2 plus maps:iterator/2. BCL Array.Sort/List.Sort cannot preserve async Erlang comparator invocation order, exact case_clause/error propagation or stable tie handling. Adapt the original natural-run split and alternating merge schedule using immutable Cons and ValueTask; use loops instead of tail recursion to protect CLR stack depth. Register lists:sort/2 and reuse it for function-ordered map iterators. No dependency or production BEAM. Comparator traces on large maps remain dependent on the unspecified maps:keys traversal; do not claim HAMT-order equivalence. Preserve consolidated upstream copyright/license notices, omit source license banners and leave LICENSE.local.txt uncommitted.

## Part 081 — Zip generator reuse decision (before implementation)

Inspect pinned OTP-29.1.1 erl_parse lc_exprs/zc_exprs, erl_lint filter_generators/handle_generators, erl_eval convert_gen_values/check_bad_generators/bind_all_generators1/zip_add_bindings and v3_core preprocess_quals/preprocess_zip_generators/zip_tq/get_strict_patterns. LINQ Zip truncates to shortest source and cannot preserve shared strict-pattern bindings, remaining-source errors or async callbacks; reject it as semantic implementation. Reuse immutable Cons/MapTerm, transactional Pattern, BitPattern scanner, private comprehension traversal, ValueTask and ProcessContext reductions. Add grouped AST/iterative cursors; evaluate sources once from common incoming scope, validate map iterators before traversal, retain raw and normalized binary remainder distinctions. Adapt source state transitions; preserve explicit existing empty-pattern/zero-progress/typed-string limitations. No production BEAM/new package; consolidated copyright/modification register and exact upstream notice, no source banners, license draft uncommitted.

Part081 source audit extension: inspect erts_internal:mc_iterator/mc_refill and erts/emulator/beam/erl_map.c:erts_internal_map_next_3 before adapting compiled zip error payloads. Flat-map iteration eagerly returns key/value/continuation tuple chains terminated by none; compiled zip failures retain these iterator terms, while erl_eval reconstructs remaining maps. Preserve supplied tuple chains and reconstruct selected flat/ordered iterator batches for failure reporting. Reduction-dependent ordered batches/nonzero HAMT paths remain explicit limitations; no general large-map raw-state equivalence claim.

Part081 source-scope audit correction (2026-10-10): erl_lint:handle_generators calls sequential exprs/3, so source-expression bindings are visible to subsequent sources during linting. Its vtold boundary removes these bindings before patterns and the template. v3_core carries the source pre-expression bindings sequentially, while erl_eval:convert_gen_values evaluates each source against the original incoming bindings. Preserve that intentional interpreter/compiler difference and add an independently expected dependency case: interpreted {error,error,{unbound,'T'}}, compiled {ok,[2]}. This corrects the earlier common-input-source wording; no prior published fixture is changed.

Part082 original execution and order-contract correction (2026-10-10): original run38065560450 completed1245/1252 atabc1463, with seven differences in five new default atom-key map fixtures; same-head1423/full CI passed. Pinned erts/emulator/beam/erl_utils.h:erts_cmp_flatmap_keys compares atom keys by tagged internal atom IDs (key_a-key_b), not lexical atom order. erl_map.c:erts_internal_map_next_3 traverses that flatmap key array. maps.erl documents default iteration as undefined; ordered iterator/2 uses sorted map-key order. Therefore atom table creation/load history changes the compared default-order outputs/remainders between interpreter and compiled probes. Do not emulate this with global reverse lexical order or silently rewrite expected values. Change only those five new fixture inputs to explicit ordered iterators, retaining their independent expected values and all prior part080 contracts; add default numeric-key traversal/error cases separately. Production default map traversal stays documented CLR exact-key order, with no BEAM atom-table/HAMT order guarantee. Original mismatch evidence is immutable in part082; this is an explicit source-input correction, not a claim the original run passed. No new dependency/license/backend.

## Part 084 — Erlang behaviour callback adapter decision

Before implementation inspected exact OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 gen_server:init_it/try_handle_call/cast/info/continue/handle_msg/handle_common_reply/try_terminate and supervisor:init/init_children/check_flags/check_childspec/do_start_child_i/start_children. Also inspected gen call/stop and proc_lib startup acknowledgement. Reuse current ModuleRegistry, immutable Term/MapTerm, mailbox, process links/monitors, ValueTask and C# behaviour hosts. Actor frameworks do not provide these return-shape, throw-as-return, init failure, stop reply and child validation contracts; no additional package is warranted. Adapters remain C# and invoke registered compiled/interpreted Erlang functions in the owning process. Separate partial standard-module exports from full OTP behaviour equivalence. Source-directed modifications retain consolidated Ericsson/Apache attribution; no source license banners; LICENSE.local.txt uncommitted/unpublished/unpackaged. Full sys/debug/upgrade/hibernate/aliases/distribution/options/dynamic/significant semantics must remain explicit unfinished scope rather than approximated as complete.

## Part 087 — Dynamic supervisor child management reuse decision

Before implementation inspected pinned OTP-29.1.1 supervisor start_child/restart_child/terminate_child/delete_child, call/2, handle_call, do_start_child_i/result, handle_start_child, save_child/del_child and the child record layout. Existing C# actor hosts plus ordered List state, immutable Term exact equality, ValueTask and mailbox serialization are suitable; BCL collections supply storage only, not restart/error/shutdown semantics. No new dependency or production BEAM. Preserve permanent/transient inactive specifications, remove temporary children, validate before duplicate lookup, distinguish already_started/already_present/running/not_found, retain Extra and source-shaped failure records, and use gen_server call with infinity. Source-directed adaptation retains consolidated Ericsson/Apache notices without banners. Simple_one_for_one, significant/auto_shutdown, restart retry/restarting states and full signal/dead-child races remain incomplete; do not promote full supervisor compatibility.

## Part 089 — Automatic supervisor retry/source decision (before implementation)

Read pinned OTP-29.1.1 supervisor handle_cast/try_again_restart, restart(one_for_one/rest_for_one/one_for_all), restart_multiple_children, start_children/children_map, count_child and add_restart/can_restart; read prior exact-source dynamic proof. Adapt actor-owned restarting ID state and a per-supervisor tagged self-cast, not BCL timer/backoff or an inline retry loop: each failed attempt returns to mailbox dispatch and consumes restart intensity. Group retries stop/rebuild only the source-selected suffix/all children and abort startup at the first failure, preserving already-started and not-yet-started peer states. Keep manual restart failures inactive rather than restarting. Existing immutable terms/ValueTask/mailbox/BCL collections are sufficient; no package/production BEAM. Retain consolidated Ericsson Apache notices without banners; draft excluded. Simple_one_for_one/significant/sys and full clocks/signal/dead-child boundaries remain explicit partial scope. Coarse monotonic second buckets/inclusive expiration follow source counting; no full BEAM scheduling/resource equivalence claim.

## Part 091 — Retry cast rejection correction
Pinned supervisor handle_cast has no fallback clause: an invalid shape or wrong private tag raises function_clause, rather than being ignored. Only correctly tagged stale retry requests are ignored. Correct part089 implementation/independent malformed-cast expectation; retain the original published reports and first oracle run. Existing exception reason and runtime error tuple preserve the selected reason class; full source stack frames remain partial. No dependency, production BEAM or banners; draft excluded.

## Part 093 — Supervisor PID ownership and monitor shutdown decision (before implementation)

Read pinned OTP-29.1.1 supervisor do_start_child_i/result/start_children/handle_call restart/count_child/shutdown/unlink_flush. The source accepts any PID result without adding a link or testing liveness; the callback establishes links. Shutdown monitors before signalling, waits for DOWN (including already dead or self-unlinked children), then unlinks and removes the queued child EXIT. Existing C# runtime monitors/mailboxes/links, immutable PID terms and ValueTask are sufficient; no new dependency/production BEAM. Store a PID rather than requiring a live ProcessHandle in the Erlang adapter, invoke normalized StartResult during initial startup, and use selective monitor completion for shutdown. Preserve the existing C# host startup/live-handle and automatic-link convenience contract explicitly; it is a CLR API adaptation, not the Erlang callback path. The runtime serializes monitor/EXIT publication under its gate, so unlink then queued EXIT removal adapts the source signal-flush sequence; full priority/distributed queues, logging, resources and races remain unverified. Retain consolidated Ericsson Apache notices without source banners; draft excluded. Add independent compiled cases for unlinked/dead/linked-then-dead PID returns, Extra/manual/dynamic starts and shutdown completion/timeout before claiming selected compatibility.

## Part 095 — Significant children and automatic shutdown

Before implementation: inspect pinned supervisor.erl init_children/check_childspecs/check_childspecs1/check_startspec/validSignificant/do_restart/do_auto_shutdown and applicable supervisor_SUITE. Reuse the existing C# ProcessRuntime/ValueTask ordered supervision engine and immutable terms; generic actor frameworks do not provide source validation/error-order or significant-child shutdown contracts. No new dependency. Distinguish standalone undefined validation policy from startup never; only unrestarted significant exits trigger automatic shutdown, manual termination/deletion/ignore do not. Track remaining significant PID/restarting state without process-alive substitution. Preserve public positional constructors via init properties. CLR adaptation uses existing monitored ordered cleanup; full logging/sys/distribution/clock/races remain partial. Consolidated Ericsson Apache notices retained; no banners; license draft excluded.


## Part097 — Improper childspec list validation correction
Pinned supervisor.erl check_childspecs/2 uses the is_list cons/nil shape guard, then checks auto_shutdown. check_startspec/4 validates each head before recursing; a valid improper prefix reaches a missing clause and raises function_clause. Reuse immutable cons cells and existing exceptions; no dependency. Correct early proper-list traversal and error swallowing. One provisional new source assertion changes per original096 output plus pinned source; all prior778/491/79 and29 other new fixtures remain unchanged. Source startup stacks/full malformed init errors remain partial; draft excluded, notices retained.


## Part 099 — Simple supervisor and query/stop source/reuse decision (before promotion)

Inspected pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 lib/stdlib/src/supervisor.erl init_dynamic, handle_call start/terminate/restart/delete/which_child/get_childspec/count, find_child/find_dynamic_child/find_child_and_args, dyn_init/store/erase/map, simple restart, terminate_dynamic_children/monitor_children/shutdown, check_flags, save_child and child_to_spec; inspected supervisor_SUITE simple cases. The existing process/mailbox/link/monitor engine and gen_server stop protocol are reusable. BCL Dictionary stores PID/restarting identities, ValueTask invokes compiled Erlang MFA callbacks, Stopwatch supplies monotonic timeout budgets; no actor package provides these semantics or warrants a dependency. Extend existing StartChild normalization instead of duplicating exception/result handling. A one-template simple strategy starts no initial child, appends dynamic arguments and keeps them across retries, indexes dynamic children by PID, and shuts down all children concurrently using one timeout budget. Preserve ordinary strategy shutdown ordering. Expose which_child/get_childspec and delegate supervisor stop to existing gen_server stop. Temporary dynamic ordinary specs erase stored start arguments as source save_child does. Host simple configuration requires an Erlang MFA; a general CLR argument-factory API is not included. PID-key query order remains unspecified rather than pretending Dictionary insertion order equals BEAM map order. Full clocks/sys/upgrades/logging/distribution/stacks/resources/upstream suites/performance remain partial. Consolidated exact Ericsson Apache notices, no banners/new dependency/production BEAM; draft LICENSE.local.txt excluded. Isolated draft35/35 plus124/124 prior callback probes are preparation evidence, not original/full-product verification. Promote, style-check and run full product pipeline before publication; compare all35 independently expected new modules against exact-source OTP.

## Part 101 — Collections, timers, tuple records and runnable platform source decision (before promotion)

Inspected exact OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 maps.erl get/update_with/filter/filtermap/map/fold/foreach/with/without/try_next/is_iterator_valid and exported map BIF contracts; lists.erl foldl/foldr/all/any/partition/filtermap/foreach/mapfoldl/mapfoldr/takewhile/dropwhile; erts/emulator/beam/erl_hl_timer.c parse_timeout_pos/setup_bif_timer/access_bif_timer/bif_timer_timeout and recipient timer-tree cleanup; erl_parse.yrl record productions, erl_lint record definitions/fields/guards and erl_expand_records record_inits/pattern_fields/record_exprs/record_update/strict_get_record_field/record_info/bool_operand/strict_record_access. Reuse privately immutable exact-key MapTerm, FunctionTerm/ValueTask, MapIteration and mailbox/registry/link/monitor/gen_server/supervisor, generated AST and MSBuild integration. BCL Dictionary/Stack/List store state and preserve source-directed traversal; System.Threading.Timer only schedules callbacks under the runtime's existing shared gate, avoiding timer/process lock inversion. No external actor/scheduler/parser package implements these contracts or warrants a dependency; no production BEAM.

Maps callbacks preserve arity-before-source errors, update_with map-before-callback errors, exact keys, duplicate iterator replacement and malformed continuation versus callback errors; ordered iterators are explicit, default traversal remains unspecified. Lists distinguish foldl/all/any initial case_clause from recursive improper-tail function_clause, right-fold validation before callbacks, left-fold side effects, short circuit and predicate/mapped-tuple failures. Timers survive creator death, cancel on PID recipient death, resolve atom destinations at delivery, use independent reference identity and segmented long delays, and do not flush delivered messages. Only relative send/start/read/cancel basic arities are selected; absolute/async/info options, monotonic epoch/range limits, pause/distribution/ordering/races and full resource/performance equivalence remain unfinished.

Tuple records lower construction/defaults in declaration order, pattern omissions to wildcards, access with strict tag/arity, update non-simple values before base and preserve immutable tuple state, indexes and record_info. Guard checks follow source boolean operand boundaries, including false record tests in orelse; normalize immutable guard ASTs through weak caching, never callback results. Typed/native/imported records, macros/includes, forward record declarations, full lint warnings/span/default/guard/update corner cases remain partial. New independent cases target these selected contracts rather than whole-language compatibility. Existing C# compiler/runtime code is reused and modified; no claim of a complete erl_parse/Core/BEAM port or faster performance. Consolidated exact Ericsson Apache notices are retained, no banners; LICENSE.local.txt excluded/uncommitted/unpublished/unpackaged.

Isolated preparation passed41 map,24 list,20 timer,30 record and1 integrated source application cases, plus all558 prior compiled modules. Initial map probe had missing draft registration insertion; fixed before production promotion, independent expectations unchanged. Initial record guard probe exposed orelse suppression; corrected from bool_operand/strict_record_access, expectations unchanged. Preserve both initial logs. Full product build/packages/CI and new exact-source comparison are required before completing the requested early platform milestone.

## Part 105 — Complete maps export surface source/reuse audit (before implementation)

Inspect OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 maps.erl intersect/intersect_with/merge_with/error_type_merge_intersect/groups_from_list/to_list and maps_SUITE combiner, grouping, iterator and consistency contracts. Reuse the existing exact-key immutable MapTerm dictionary/index, FunctionTerm async callbacks, Cons validation and MapIteration; BCL Dictionary avoids rebuilding and sorting a MapTerm for every group/merge entry. System.Collections.Immutable is unnecessary; BCL map equality alone would not replace Erlang exact-key semantics. No external package/production BEAM/dependency. Inspect existing code, MIT/.NET BCL reuse and consolidated Ericsson Apache source notices; preserve all notices, no source banners, draft license excluded.

Port smaller-map traversal with original Map1/Map2 callback argument orientation, callback-arity-before-badmap errors, grouping full-list validation before callbacks, right-to-left key then value callbacks with left-to-right group results, and iterator to_list badmap wrapping. New reference fixtures are independently asserted; prior674 modules/778 expressions/84 diagnostics remain unchanged. All34 exports does not by itself establish HAMT traversal/resource/stacks/error_info or whole upstream-suite/performance parity.

### Maps iterator correction before implementation — part 107

Part106 retains the complete failed original report. Inspect pinned maps.erl:next/is_iterator_valid and erts/emulator/beam/erl_map.c:erts_internal_map_next_3: ordered keys are resolved into a tuple chain before returning, missing keys/improper tails raise badarg before callbacks. Port that chain construction using existing exact MapTerm lookup, Cons and immutable tuple terms. Native reduction-dependent batching/HAMT paths remain an explicit resource/internal-layout boundary. Correct the one provisional new source assertion from true to false and add five independently expected small-map batching/error-side-effect cases; preserve prior part104 corpus and the failed part106 source/outcome. No new dependency.

## Lists completion source/reuse plan — part 109 (2026-10-11)

Objective: complete all 91 OTP-29.1.1 lists exports, audit the existing 31, and compare independent functional/error/callback cases against original OTP before promotion. Baseline ad05823719d77c8faee87348ea39513d4e2f99c5; inspect lib/stdlib/src/lists.erl, lib/stdlib/test/lists_SUITE.erl and applicable emulator list BIFs. Preserve immutable part108 corpus 778 expressions/764 compiled modules/84 diagnostics and same-head 1869 validation.

Reuse candidates: existing immutable Cons/Term/TupleTerm, exact hash/equality versus NumericEquals/TermOrder, FunctionTerm and ProcessContext async reduction checkpoints, ComparatorSort's source-directed natural-run sort. BCL List/Stack/HashSet and stable Enumerable.OrderBy are already SDK dependencies; they can own temporary buffers, exact uniq membership and stable non-callback ordering, but .NET equality, comparer callback schedules and exception defaults cannot replace Erlang contracts. No new package or actor abstraction is needed. Callback unique sorting and merges follow pinned helper control flow; native recursion is adapted to loops/state to avoid CLR stack growth. List/tail/arity errors and short-circuit validation are ported per routine rather than globally normalized. Concat float rendering needs Erlang legacy scientific formatting rather than .NET default ToString.

Source-derived Ericsson Apache notices stay consolidated in OTP-PORTS and full OTP license/package notices; no file banners. LICENSE.local.txt remains uncommitted/unpublished/unpackaged. Native resource/reduction thresholds, all source stack/error_info annotations and complete upstream Common Test infrastructure are distinct runtime boundaries; no speed claim. Every export receives a direct permanent contract plus broader independent scenarios. Failed original comparisons will be preserved and fixed before a completion claim.

## Erlang completion source/reuse plan — part 111 (2026-10-11)

Target the union of pinned erlang.erl exports and emulator bif.tab declarations: 351 functions/arities, 44 currently registered. Complete functional implementations and independent reference contracts progressively; no generic badarg/undef stubs count as implemented. First port registered operator calls, numeric/predicate/tuple/list operations, apply and dictionary enumeration. Audit erlang.erl, erl_bif_guard.c, erl_bif_op.c, bif.c and erl_arith.c; preserve all part110 historical778/1016/84 sources, expected outcomes and generated hashes.

Reuse existing immutable term/order/exact equality, list helpers, FunctionTerm, ProcessContext and ModuleRegistry. Centralize existing compiler operator value semantics in a runtime helper while retaining compiler exception stack wrappers. BCL BigInteger and Math provide exact integer operations and explicit AwayFromZero rounding; .NET arrays own temporary immutable tuple copies. No package dependency is needed. Native badarg versus badarith, float overflow, numeric tie selection, tuple initialization ordering, arity checks and proper argument lists are explicit source contracts, not .NET defaults. Guard and runtime registration must be aligned.

Later increments must deliver binary/text/ETF/checksum/hash conversion, clocks/timers, process/alias/monitor/spawn options, runtime inspection/flags/GC, code lifecycle, ports/distribution and tracing/host lifecycle, including required underlying runtime state. These are not equivalent to superficial registration. Native records require a real representation before their positive is_record contracts can be claimed. Dynamic/resource/OS observations need relational original checks rather than invented fixed host values. No performance promotion without measurements. Consolidated notices remain in OTP-PORTS/OTP-LICENSE; no banners and no publication of LICENSE.local.txt or public NuGet packages.

## Erlang conversion/checksum completion plan — part113 (2026-10-11)

# Part113 source/reuse plan (draft, before production implementation)

Pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. Read erlang.erl integer/list/binary/iolist/float contracts, bif.c conversion wrappers, erl_unicode.c atom encodings/existing behavior, binary.c binary/list/bitstring slices, erl_bif_binary.c binary_part, erl_bif_guard.c admission, erl_iolist.c iterative traversal/512-byte iovec grouping, sys/unix/sys_float.c signed decimal/comma/exponent/NUL/underflow acceptance, erl_bif_chksum.c seed and length uint32 validation, zlib/adler32.c and crc32.c combination values. No reference checkout mutation.

Reuse existing immutable terms/arrays, exact error reasons, module dispatch and compiled-module independent oracle. SDK BigInteger/MemoryStream/Stack own integer conversion and iterative deep iodata traversal. Batch integer bytes up to the iovec copy threshold, reuse larger immutable binary segments, avoid recursive CLR stack growth, retain logical atom/domain constants separately. CRC uses a private standard reflected-polynomial table and GF(2) matrix powering rather than bundled zlib interleaving implementation; Adler combination adapted from audited source formula, SDK IncrementalHash MD5 consumes segments. No new dependency or production BEAM. No measured speed claim.

Zlib source-guided checksum adaptations must be explicitly marked as altered C# implementations in consolidated OTP-PORTS; preserve full zlib1.3.2 notice from pinned zlib.h (Gailly/Adler1995-2026, Mark Adler adler321995-2011,2016/crc321995-2026) in consolidated OTP-LICENSE without file banners. Part111/112 package notices remain unchanged; amend notices only after112 proof, before next validated packages.

Draft isolated baseline probe121/126: four real parser defects where string '+'/'-' is mistaken for a prefix operator and one unsupported local fun reference. Change iovec fixture to explicit fun(X)->is_binary(X) end (function-reference implementation remains future function/runtime work), not a changed expected value. Expanded probe200/204 retains four real token-kind parser failures. Fix token recognition for syntax only in Keyword/Symbol tokens; do not alter problem strings or independent {ok,done}. Add string/operator/keyword/delimiter and binary-part guard regressions, audit historical sources/generated hashes before original. No generic error stubs.

19 integer/io exports +2 float parsers +7 checksum/MD5 =28 missing MFAs. Positive, exact-byte, malformed/type/base/index, deep nested/tail/partial bits, default native optimization and error propagation cases are independently expected. Native storage offsets/iovec partition optimizations and resource limits must be reported explicitly; full erlang remains unfinished at133/351 API presence if this increment completes. Atom existing table/module literal lifecycle, complete float rendering, ETF/native identity/hash, clocks/options, processes/native records/code/ports/distribution/tracing/host support are later real implementations.

Additional part113 source/reuse audit before identity fix: the unchanged5000-deep iolist fixture reveals TermOrder recursion while merging an identical immutable binding, before iodata traversal. Pinned utils.c eq/erts_cmp_compound first use is_same (erl_term.h identity). Add CLR ReferenceEquals shortcut after existing rank/type validation; preserve exact/numeric ordering and all distinct-object paths. Keep depth unchanged, retain process exit/stack excerpt, add direct20000-deep identity regression and rerun full checks. Nonidentical arbitrary compound recursion remains a separate boundary.

# Part115 atom and float output source/reuse plan

Pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. Inspect erlang.erl conversion contracts, bif.c atom/list and sequential float options, erl_unicode.c binary encodings, atom.c/atom.h UTF8 length/error ordering and default table limit, atom.names primordial names, utils.c Unicode list validation, erl_scan.erl identifier/quoted atom observation, sys/common/erl_sys_common_misc.c fixed fast-path/fallback/compact rounding, sys/unix/sys_float.c scientific output, ryu/to_chars.h shortest presentation thresholds. Exact source is accessed through git show; reference checkout remains unchanged.

Reuse ConcurrentDictionary with an insertion lock for globally retained atom names, independently of the ten cached Atom objects; permanent names implement existing-name semantics and disappear only with the VM. Bootstrap exact ordinal primordial names plus erlang function names; observe created terms, scanned identifiers/quoted atoms and loaded module/function names. Capacity follows the native default1048576 names, but exhaustion raises local system_limit instead of crashing the host; configurable native capacity and fatal exhaustion behavior are explicit resource differences. Host Atom construction retains existing acceptance boundaries; conversion APIs enforce255 Unicode scalars,1020 UTF8 bytes,strict Latin1/UTF8 validation and source-specific precedence. SDK Rune/StringBuilder/strict UTF8Encoding own Unicode decoding. Existing conversions do not intern missing names.

Reuse the repository's exact binary-rational nearest-even scientific formatter with parameterized precision; preserve its20-digit lists formatting. Port fixed-mode source semantics using Math.Floor/Math.Round AwayFromZero for abs<=2^53 and precision<=18, SDK nearest-even fixed formatting otherwise. Bound the256-byte native output buffer before fallback compaction and after final output. Preserve compact fallback at zero precision, signed zero, last recognized format option, improper/options/type/small-integer errors. For short, use SDK round-trip digits and independent minimum-length fixed/scientific rendering with required .0, no positive exponent sign/padding, fixed tie preference and scientific at2^53. No Ryu/STL source body, tables or code are copied; inspect source thresholds as behavioral guidance rather than incorporate dual-licensed code. This choice requires native vectors and remains unverified until original comparison.

Consolidate Apache source credits in OTP-PORTS/OTP-LICENSE without banners. Primordial names are generated factual metadata from pinned atom.names; preserve its Ericsson1996–2026 credit. No new dependency, package publication or production BEAM. Mathematical/SDK reuse is not a measured speed claim.

Ignored initial probe100/100 and expanded174/174 use explicitly simulated atom-name observation; they establish draft conversion/format paths only, not production integration. The bootstrap audit detects case-insensitive PowerShell Sort-Object deduplication discarding EXIT when exit also exists; replace with SortedSet StringComparer.Ordinal before production (956 names instead of955), preserve audit and add permanent case-sensitive name regression. Additional175th case covers primordial EXIT/exit/DOWN without atom literals in its input. Full production tests and exact original/same-head CI remain required. Register9 atom+4 float output MFAs only after real implementation;133 to146/351 and218 to205 remaining if validated. Do not claim complete erlang.

# Part117 clocks/calendar/timer and oracle execution source/reuse plan

Pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5. Read erlang.erl units/clock/unique/calendar/timer contracts and convert_time_unit body, erl_time_sup.c clock/offset/timestamp/now/civil date and timezone code, erl_time.h native64 nano epoch/range, erl_bif_unique.c option sets/offset/counters, erl_hl_timer.c timeout/options/recipient/access/async replies; inspect time_SUITE.erl and timer BIF suite where applicable. No checkout changes.

SDK Stopwatch owns monotonic/performance sampling, BigInteger owns arbitrary unit conversion/floor arithmetic/counters, DateTimeOffset supplies initial POSIX wall time and DateTime/TimeZoneInfo supplies current local/UTC data and timezone rules. Port native64 nano initial monotonic epoch and timer internal limits, exact Gregorian civil conversion formulas and1600/1902/int32-year/int64-seconds gates. Unique values are guaranteed only per modifier set; native explicitly permits overlap across sets. Separate default/monotonic counters, positive mapping and native immediate lower bound with insertion lock; default may also increase monotonically. Timestamp returns system time; now adds a globally serialized strict microsecond increment. No scheduler-thread bit packing copied; actual numeric values/scheduler distribution and 64-bit exhaustion policy remain explicit boundaries. Clock uses a stable initial wall offset; full OS correction/time-warp/offset-monitor state remains future work.

Local calendar honors host TimeZoneInfo, forced/automatic DST and latest-rule no-DST handling, with400-year Gregorian future-year mapping outside SDK DateTime range. Exact native tzdb/libc/DST ambiguity/gap/historical/far-future/leap-second behavior requires further proof; do not claim it from UTC or Russian Standard Time probes. Universal/epoch conversion is independent of SDK year limits and follows audited native integer formulas. Native local conversions require1902+, UTC epoch conversion1600+, maximum input year int.MaxValue-1, input components native small integers; POSIX decoder accepts full int64.

Timer options are proper tuple lists, last duplicate wins: start/send accept abs only, read accepts async only, cancel accepts async/info. Source runtime validates time before destination, distinguishes native monotonic bounds from Int64.MaxValue, accepts valid past absolute deadlines as immediate, supports recipient-owned cancellation and atom lookup at delivery. Read/cancel async replies carry operation-specific protocol tags/reference/result; async returns ok, info=false suppresses replies; synchronous info=false no-timer behavior distinguishes native ordinary local references from external/invalid scheduler references. Use actual C# timer/mailbox state and locked expiry/cancel access, no generic error stubs. Pause/distribution/full scheduler races and precise boundary races remain unfinished. All existing /3,/1 timer paths receive source-range validation as well.

Twenty clock/calendar MFAs plus four timer-option MFAs add24 exports if validated (146 to170/351,205 to181 missing). Ignored85-case clock/calendar probe passes against Russian Standard Time host only; native proof pending. Permanent independent /export, signed floor/bignum/custom units, monotonic/offset/system/timestamp brackets, unique options, UTC leap/extreme civil dates, local/DST/range/type and absolute/async/info timer cases are required.

Development oracle currently starts a fresh OTP VM per input and runs CLR comparisons/report writes sequentially. Reuse SDK Tasks/CancellationToken/Queue for bounded two-process prefetch of unchanged commands in independent fresh VMs; consume/report in original input order, assign active source immediately before awaiting that input, cancel/kill/reap pending children on abort/disposal, retain version gate/default compiler flags/exact source pin. Add meaningful ordering/concurrency/future-failure/disposal/starting-callback-failure tests. Cache immutable Roslyn PE metadata references for the fixed process platform/core assemblies rather than recreate them per fixture; generated code/hashes/runtime isolation remain unchanged and must be audited. No shared native VM, fake responses or relaxed optimizer flags. This is infrastructure reuse, not an Erlang-versus-OTP speed claim.

Source-guided C# adaptations are explicitly altered implementations under consolidated Ericsson Apache credits; SDK and new infrastructure are existing dependencies. No banners/new packages/production BEAM/public package publication. Finish116 proof before production mutation;117 rolls detailed English changelog to0017 if its whole entry exceeds0016's remaining budget, preserving closed0016 hash and all previous evidence.

## Part119 incremental MD5 and explicit raise-stack adaptation

# Next incremental MD5 source/reuse plan

Read pinned OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 erl_md5.c/h and erl_bif_chksum.c update/final/do_chksum. OTP29 has a new Ericsson2026 Apache implementation; no older RSA implementation or attribution is introduced. Carry consolidated altered-implementation/source credits rather than banners. Preserve LICENSE.local.txt unpublished. Runtime remains C#/.NET, no BEAM/dependencies.

Existing SDK MD5.HashData remains suitable for one-shot digest and independent development cross-checks; IncrementalHash lacks public clone/serializable internal context, so it cannot preserve immutable binary state branching. Port audited transform/update/padding using BinaryPrimitives and BitOperations.RotateLeft; use existing iterative iodata traversal to avoid source list recursion. Keep MD5 mathematical constants, binary context offsets and implementation policy in separate semantic owners.

Pinned native64 little-endian context is96 bytes: four uint32 states at0..15,total processed bytes uint64 at16,pending length size_t at24,buffer64 at32. Native keeps a pending block of exactly64 bytes when an update fills an existing fragment exactly; final pads that block into128 bytes and later nonempty updates flush it. Preserve stale buffer bytes, modulo uint32/uint64 arithmetic and zero-length updates. Copy state for both update and final; branch/repeated-final originals remain unchanged. Input context binary length/type checked before iodata; nonbyte bitstrings and invalid nested/improper data produce badarg.

Opaque context layout is pinned native64 ABI, not a portable on-wire contract. CLR rejects forged pending lengths greater64 for memory safety instead of reproducing native unsafe reads; no live oracle inputs with corrupted length. Exhaustive reduction/trapping/resource/malformed-context/other-endian/32-bit behavior remain explicit boundaries. Existing iodata integer batching may vary internal context bytes for large nested chunking while digest/immutable continuation semantics remain checked; only defined native64 initial/short binary contexts receive raw byte goldens.

Draft51/51 digest/options/boundary/branch/iodata cases passed before adding two independent native64 context goldens. Initial unaligned-binary fixture lacked whitespace between pattern assignment and binary opener, causing parser failure; repair draft source before integration, retain failed log. Permanent tests must include RFC abc digest, empty/block55/56/63/64/65/127/128/512 and100000-byte ranges,split updates,pending64,branch/repeated final,unaligned binaries,nested iodata,invalid type/length/data and byte context goldens. Proof for published clock117 remains in progress; do not integrate production until118 concludes.

# Future raised-exception source plan

Pinned OTP29.1.1 bif.c raise_3 validates error/exit/throw class and proper outer stack list. Invalid format returns badarg normally; it does not raise a badarg exception. MFA frames accept unvalidated Args/Arity field; old3-tuples gain empty location;2-tuples {Fun,Args} gain empty location;3-tuples {Fun,Args,Location} and4-tuples {M,F,ArgsOrArity,Location} require a list head or nil for Location, not a proper metadata list. Validate the entire outer list even past backtrace-depth truncation. Default backtrace depth8 from error.h, zero still retains one element for nonempty input. Future system_flag must control actual runtime setting.

Port normalization/validation and explicit stack propagation. Add an ErlangException ExplicitStackTrace flag, preserve it across evaluator/registry/caller propagation and suppress new synthetic frames only for explicitly raised stacks. Keep old automatic frame handling unchanged in this unit; do not claim full automatic physical-source/native stack parity. Source structs/unsafe allocation need not be copied. Existing immutable Term/Cons/Tuple infrastructure is reused, under consolidated altered Ericsson source credits. No dependencies/banner/BEAM/public package/draft license publication.

Other exception MFAs require follow-up source behavior: nif_error1/2 equal error1/2 at runtime (Dialyzer distinction only); error2 accepts arbitrary args without validating a proper list; error3 parses a proper sequence of {error_info,Map} and last valid map wins, invalid/options/improper fall back to error2 rather than raise badarg. Actual top logical caller/argument override/error_info ownership must be implemented, not represented by a generic throw with discarded metadata. Read beam_common.c EXF_ARGLIST and save/build_stacktrace before registering these. Preserve historical input/generated hashes and independently compare normalization/truncation/classes/invalid-format normal returns/nested rethrows against OTP.

Part119 integration began only after completed original2523/2523 and same-head2959/full CI118 were published as884f33f. The planning notes above were written while118 was pending. Only MD5_init/update/final and raise3 are registered in119; error2/3 and nif_error remain audited follow-ups. Process termination now preserves real supplied exception stacks and wraps uncaught throws as {nocatch,Reason}; permanent monitored-child cases cover all three exception classes. Native corrupted MD5 pending-length memory safety is deliberately a local-only check.

# Part119 local process/node/scheduling increment

Read pinned OTP29.1.1 bif.c processes0/bump_reductions1,dist.c node0/1,register.c registered0,erl_bif_info.c is_process_alive1,erl_vm.h CONTEXT_REDS4000 and erlang.erl yield0 contract. Existing ProcessRuntime gate-protected process/name tables and typed node containers are real state, not placeholders; expose immutable snapshots and source-directed queries. The default node already is nonode@nohost in the current repository; no identity default change needed. Named host runtimes keep their supplied identity; distribution/connectivity remains separate unfinished scope.

node1 accepts pid/port/reference containers and rejects other terms. is_process_alive validates pid/local node,returns actual registry state,old local creation false;foreign-node pid badarg. Current signal/termination locks provide local ordering,not full distributed queues/incarnation reference metadata. registered0 returns actual names; processes0 actual live runtime pids; background host service/port/native scheduler entities and exact native iteration/order/VM population are not invented. These exports do not count native processes iterator or ports as implemented.

bump_reductions requires native64 nonnegative small integer (max2^59-1),clamps charge at pinned CONTEXT_REDS4000 and returns true after charging the actual cooperative budget. yield awaits SDK Task.Yield and checks process cancellation. Keep source cap4000 separate from existing CLR cooperative slice2000; extract the latter resource-policy number into an owner constant instead of merging these distinct contracts. Exact native reduction-accounting/scheduler resource/throughput parity remains unclaimed. Reuse existing SDK collections/locks/Tasks; no dependencies/BEAM,banners/public NuGet or draft-license publication. Seven exports add to MD5/raise's four, giving eleven new real MFAs if checks pass. Permanent queries/lifecycle/name cleanup/invalid types/bump boundaries/yield fixtures and original comparison required.

Supplement: inspect lib/stdlib/src/erl_internal.erl and enable only node0/1 as guard BIFs; is_process_alive is not admitted as a guard. Three independent guard cases cover qualified/unqualified calls and bad-node-container guard failure. Runtime node0 reuses a readonly per-runtime Atom, observing a supplied host node name once without globally caching arbitrary Atom objects. All119 changes occur after completed118 proof; no published117 executable sources were modified during its original run.

## Part121 external-function identity and error argument/info support

Audit pinned OTP-29.1.1 bif.c function_exported/is_builtin/make_fun/error2/error3/nif_error1/2; beam_common.c erts_is_builtin and EXF_ARGLIST/save/build stack; utils.c external fun equality/order and erts_build_mfa_item; bif.tab native classification; erl_vm.h MAX_ARG and native64 small representation. Builtin metadata has553 factual bif.tab entries plus apply2/apply3/yield0 instruction special cases=556 distinct keys. Parse quoted operator atoms and slash-containing operator names correctly; initial ignored draft catalog parser omitted three slash names and kept quoted spellings, corrected before integration.

SDK Delegate.Equals compares targets/methods rather than Erlang module/function/arity and bound environments. MethodInfo/CLR reflection cannot report source Erlang export visibility. Reuse existing immutable Atom/FunctionTerm/TermOrder and ModuleRegistry; add readonly external MFA descriptor, typed catalogue and actual export lookup. Creating an external function does not require target loaded/exported; its call resolves through the invoking process's current registry, not captured runtime state. Exact equality/order/hash use external MFA; externals sort after locals. Keep legacy/local code-entry identity unchanged until full local metadata/free-capture support is ported. No global arbitrary function-object cache is required.

SDK Exception.StackTrace lacks source MFA/argument override/error_info. Reuse AsyncLocal execution-flow storage with disposable logical named/anonymous frames, including tail trampoline replacement and callback cleanup. ConditionalWeakTable stores weak per-AST anonymous frame identities instead of strongly retaining code trees; these CLR code-entry indexes are implementation-specific physical metadata, not native BEAM indexes. Add error2/3 actual arguments/error_info stack ownership. Cons or nil args appear verbatim, including improper cons tails; other args fall back to caller arity. error3 requires a proper ordered sequence of {error_info,Map}, last map wins; invalid/improper options discard metadata and fall back to error2. nif_error1/2 retain source error class/reason and builtin frame arguments. Finalized captures suppress duplicate automatic wrapper frames; explicit raise behavior remains unchanged. Full native physical locations, anonymous code identity/free environments, host-call frames/init/process-info/stack/error_info suites remain unfinished.

Ignored prototype50/50 function contracts passed after repairing incorrect draft expectations that integer_to_binary1 and universaltime_to_posixtime1 were wrappers: exact bif.tab shows native BIFs. First error draft had a receive without a timeout and was interrupted without a completed report; subsequent57/94 exposed illegal catch-stack patterns and binary assignment spacing in newly authored fixtures. OTP requires a variable after the second catch colon; use Stack and match its body. Fix before integration, preserve logs/source; do not change old corpus. Final ignored prototype94/94 passes (50external+44error metadata); original comparison is unrun. Consolidate altered Ericsson source credits in OTP-PORTS, without banners/new packages/production BEAM/public package publication/license draft inclusion.

Part123: SDK ConditionalWeakTable, MD5.HashData, BinaryPrimitives and private Queue/monitor locks are reused for weak canonical CLR code metadata and actual initialization work ownership. Existing SDK .NET MIT licensing applies; no new package. Delegate.Equals/MethodInfo do not represent Erlang code plus free variables, and a synthetic background PID would not establish an initialization process. Typed source scope traversal, immutable code/environment descriptors and a real registered mailbox actor implement the audited contracts. Canonical CLR module MD5/index allocation is backend-specific and is not native BEAM assembly identity. Local57 metadata fixtures and scope/ownership/rollback/hash/lifecycle drafts pass; original proof remains pending. Source-directed printer/info/free-variable contracts carry consolidated Ericsson/Richard Carlsson Apache credits in OTP-PORTS. Full SSA, unloaded code, local ETF and native init scripts/kernel state remain unfinished.

Part125: existing SDK Encoding.UTF8 plus immutable Cons implements pinned bif.c buf_to_intlist printer bytes. Term.String retains its general Unicode codepoint contract. No new dependency/license change. Original124 failures remain immutable;only three new fixtures corrected and one local Unicode regression added. Full original126 pending.

Part127: reuse SDK string.EnumerateRunes/LINQ and existing CompileException for source-directed module-name admission. Generic .NET identifier/Unicode-category validation cannot replace OTP exact Latin1,space/NBSP/soft-hyphen and C0/DEL/C1 rules; equal codepoint constants remain in a module-name domain catalog. Apache Ericsson1996-2026 adaptation receives consolidated OTP-PORTS credit;no new dependency. General Unicode atoms remain supported. First-error offset0 is a documented compiler annotation/aggregation boundary;four valid names/nine independent error contracts added;full original128 pending.

Part129: reuse SDK ZLibStream with exact -1..9 ZLibCompressionOptions, BinaryPrimitives, RandomNumberGenerator, spans, pooled Huffman arrays and counting/segmented Stream subclasses. BCL decompression validates actual data/checksum but read-ahead cannot provide binary_to_term used bytes; source-directed preflight and an RFC1950/1951 physical scanner cover that distinct contract. Delegate identity is not a serialized closure: per-runtime code factories reconstruct decoded free variables and actual invocation. Immutable BitString borrowing avoids copying large uncompressed non-local iovec payloads; local/compressed paths flatten and no benchmark advantage is claimed. Existing SDK MIT licensing/no new dependency; consolidated altered Ericsson Apache credits in OTP-PORTS, no banners or draft license publication. Native records/BEAM code loading/purge/large export arities and complete resource semantics remain separate work. Exact original verification pending after completed-part publication.

Part131: retain System.Numerics.BigInteger and the existing owned ETF reader; no new dependency. Pinned big.c/external.c require nonzero-sign normalization. Preserve the safe managed LOCAL function encoder rather than reproducing original size/hash defects; explicit oracle exclusions retain all managed tests and expose incomplete reference coverage.

Part133: existing SDK BigInteger,BitConverter,Encoding.UTF8,ReadOnlySpan and typed Stack frame values implement pinned portable hash algorithms;do not substitute randomized CLR GetHashCode or add a package. Source polynomial/mix arithmetic and actual function/reference identities retained. Owned binary spans eliminate whole payload copies;iterative state restores nested map-pair XOR contexts. Native scheduler trapping/record terms and BEAM-generated code identity remain explicit boundaries. Consolidated altered Ericsson notices extended before package validation.

Part135 plan: audit pinned bif.c alias_1/unalias_1/do_send/send_3, erl_bif_unique.c/h PID-reference creation and lookup, erl_term.h immediate PID tags, erl_proc_sig_queue.c handle_altact_msg, erlang.erl send_nosuspend wrappers and upstream alias/priority-message suites. Reuse SDK Dictionary plus the existing runtime gate for alias ownership and atomic admission/deactivation, immutable ReferenceTerm for ETF reconstruction, and LinkedList mailbox nodes for stable priority insertion/removal. No third-party actor framework or dependency: generic priority queues lose Erlang selective-receive ordering; delegate/GC identity is not an alias. Alias options are fully validated before allocation, last explicit_unalias/reply wins, priority is sticky; ordinary references accept sends but discard them. Reply aliases deactivate at signal admission rather than pattern selection; admitted messages survive unalias. Alias owner termination removes live entries. Five-word references preserve owner PID immediate payload with the pinned marker; CLR process allocation and lack of connected distribution remain explicit boundaries. send3 and send_nosuspend wrappers supply actual priority request, distinct from alias permission; local/no-connect behavior will be tested independently. Native ports, connected distribution, monitor-associated aliases and link/exit priority remain future prerequisites, never hidden by error stubs. Existing SDK/Apache consolidated notices apply, no banners or license-draft publication. Permanent compiled contracts and host mailbox/lifecycle checks precede full pipeline and original verification.

Part137 alias repair plan follows immutable failed original136 (ab94002 evidence,569cba8 executable). Audit erl_proc_sig_queue.c alt-action message enqueue/handle_altact_msg/priority insertion, bif.c unalias_1 and process signal handling at receive/yield. Reuse existing linked list with a nested value entry containing the immutable Term and an optional internal admission resolver;plain messages need no additional heap wrapper. Runtime gate owns alias state,mailbox gate owns queue;drain callbacks run outside mailbox locks and acquire runtime-before-mailbox in the same order as send,avoiding inverted locks. Pending placeholders preserve sender order among ordinary messages;admission checks live alias and only then consumes reply mode or promotes to priority prefix. Receive retries rather than missing a wakeup when a pending signal arrives between drain and scan. Inspection/remove/receive and cooperative yield provide managed processing boundaries;unalias itself never drains pending signals. Owner death discards pending resolver/payload ownership. Native reduction budgets/asynchronous scheduler timing remain partial. No package/dependency/banner needed;existing altered Ericsson signal-queue credit applies.

Retain exact failed136 compiled source and generated hash;correct only its provisional Expected from done to error/error/timeout using the preserved actual native result,with an explicit ledger. Add separate pending-drop/admitted-kept/FIFO/priority/reply/wakeup cases. Existing lifecycle host test also assumed immediate admission:establish actual admission by inspecting mailbox before unalias;record that test scaffolding repair. Do not exclude the valid native mismatch. Keep monitor/dynamic-trace prototype isolated until this repaired core passes full checks and original. Existing closed0019/0018,sibling and uncommitted LICENSE.local.txt must remain unchanged.

Part139 plan: audit pinned bif.c monitor/demonitor/monitor-options and exact !USE_VM_PROBES dt_* branches, erl_proc_sig_queue.c DOWN/reply admission, configure.ac default-no-probes and erlang.erl wrappers. Reuse existing runtime gate,reference identity and pending mailbox rather than new dependencies. Add real process monitor/3,demonitor/2 and seven exact default-disabled trace contracts. Port,time_offset,connected distribution and enabled-probe backends remain unfinished. Keep semantic send-option/send-result/alias/monitor/trace constants separate. Preserve137 sources/expectations/hashes and original138 before integrating draft. Require full3902 and pinned3398 original140; no source banners or license draft publication.

Part141 plan: follow pinned bif.c group-leader helpers/spawn_3/spawn_link_3,erl_process.c erl_create_process inheritance and atom/proper-list validation,erlang.erl wrappers,beam_common.c apply_fun/call_fun, and io.erl o_request/execute_request/io_request/conv_reason. Reuse the runtime gate,owned monitor/pending-signal mailbox and existing formatter. Implement actual per-process group leader and five real erlang exports;spawn/1 validates in the caller but applies its accepted value in the child,including tuple badfun. Existing io:format/2 must send monitored io_request/io_reply to the actual leader;managed initializer services default output. Preserve all 139 sources/expectations/hashes;port/connected distribution/full system graph/io_lib/input/file/error_info and physical scheduling remain unfinished. Fixed immutable I/O atom cache and separately named protocol/control constants;no dependency,banner,production BEAM or license draft publication. Require full3968,original3458 and same-head CI before promotion.

## Part143 - Exit signals, priority links and monitored-spawn inheritance

Inspect pinned bif.c send_exit_signal_bif/link_opt/erts_link_opts,erl_proc_sig_queue.c send_gen_exit_signal/handle_exit_signal,and erlang.erl wrappers at OTP-29.1.1/ad058237. Reuse actual C# runtime gate,per-owner links/aliases,selective pending mailbox and existing spawn/monitor core;no external dependency. Add four actual exports exit_signal/2,3,exit/3,link/2 and route existing exit/2 through its legacy self-normal path. Resolve alias/link permission at admission;exit signals do not consume reply aliases;priority requires alias permission or receiver-owned priority link. Missing local untrapped link raises error:noproc,not process-exit. Repair SpawnMonitor passing observer as parent. Make mailbox pending bookkeeping safe when admission terminates process and clears remaining nodes;recheck cancellation before scanning payloads. Normalize native compiled execution into a fresh monitored child matching SDK semantics;retain old initial-process command for five separate context diagnoses and raw framed outputs,not additional coverage. Preserve published2593 fixtures/six exclusions,run4052/full local and plan3537 comparable original. Connected distribution,real ports,physical scheduling/reductions/error_info and exhaustive suites remain unfinished. Consolidated altered Apache credits apply;no source banners,production BEAM,public package or draft-license commit.

## Part145 - Native compiler and startup-context investigation

Before this unit,read published144 full failure checkpoint and current index/journal/progress/compatibility/decisions. Inspect pinned proc_lib.erl sync_start/init_fail/start_link documentation,erlang.erl spawn wrappers,and beam_disasm.erl/beam_disasm.hrl public disassembly record layout. Source confirms native linked startup can terminate an untrapped caller;C# adapters currently link only after successful initialization,so an actual repair is required. Do not silently change four historical independent returned-error expectations:their old initial-process trap-exit context also needs explicit investigation. Source confirms spawn/1 accepts arbitrary fun/MFA pair and invokes apply in child;persistent PID outcomes remain unexplained. Reuse development-only pinned native oracle,framed ETF protocol and exact unchanged fixture sources. Add an investigation-only mode:36 native evaluations,six failures times three caller contexts times default/disabled compiler optimizations,with raw command/output and run/0 disassembly retained. These diagnostics are not additional corpus coverage or implementation completion. Production code/dependencies and all fixture hashes remain unchanged;no banner,public package or license-draft publication. Validate full local pipeline,commit/push tooling checkpoint,then dispatch exact pinned-source diagnostic workflow before designing runtime/context repairs. Clock/record drafts remain isolated.

## Part147 plan - Isolate the compiler pass before changing the reference policy

After preserving146,inspect pinned beam_call_types.erl spawn/1 and beam_ssa_type.erl call/result-type simplification. The pinned type table restricts spawn/1 to arity-zero fun even though erlang.erl accepts any fun and the historical MFA-pair wrapper. This is a plausible source of unreachable-continuation inference,not yet a proven pass diagnosis. Reuse existing investigation-only tooling with exact unchanged sources,raw outputs and disassembly;add no_copt,no_ssa_opt,no_postopt separately alongside the existing default/all-disabled modes.90 evaluations are diagnostic only and corpus counters remain zero. A permanent isolated-options transport check and full pipeline precede publication/native execution. No production implementation,fixture expectation/source/exclusion/global default change,dependency or banner. Preserve146/144 evidence and consolidate existing SDK/OTP notice policy. Startup repair and state-query drafts remain isolated until native pass policy is justified.

## Part149 implementation plan - Owned startup, process inspection, clock monitors and tuple-record predicates

Read current148/native90 proof and pinned proc_lib.erl start_link/sync_start/init_fail/flush_EXIT,gen.erl registration and normal failed-start exit;erl_bif_info.c process_info_bif/links/trap_exit/group_leader/registered_name; bifs/time-offset monitor backend and erts_internal flush;erl_bif_op.c is_record/2,3 and erl_expand_records record_test plus lint/guard rewrites. Reuse actual C# runtime gate,per-process link/group/name state,owned monitor/pending selective mailbox,immutable clock offset/terms,existing record declarations/AST/guard/codegen. No new dependency or actor framework. Adapt atomic link+monitor startup and actual ack/nack/DOWN waiting;unlink before flushing startup EXIT;preserve host facade exception handling. Register startup names atomically and reject collision with a normal child exit. process_info/2 covers four real state keys,proper-list/duplicate/wrapping/liveness rules;other native inspection fields and process_info/1 remain unsupported,not fabricated. Runtime gate-driven target signal admission adapts the managed scheduler.

Retain owned time_offset/clock_service monitors with actual fixed-offset no-time-warp clock and all/one flush behavior;cache separate immutable CHANGE/DOWN default options. Add tuple is_record/2,3,declared literal record sizing,guard/body/runtime evaluation order and literal nonpositive-size suppression after lint. Native-record terms/is_record/1/native-record positive branches remain unimplemented. External-fun literal grammar remains a known gap;new record fixtures explicitly use existing make_fun/3. No default/global optimizer alteration:148 establishes no_ssa_opt solely for two preserved spawn sources;store explicit per-fixture compiler policy and process trap context in reports. Historical OtpBehaviourCases Server/Supervisor builders use a trapped fresh caller on both engines,matching the error-return contract established before144,without any source/independent expectation/hash rewrite. Fresh untrapped remains all other cases. Add two permanent context/policy checks.

Isolated source-directed drafts now pass4168 combined tests (107 new module contracts,four compiler diagnostics,three exports);two final host checks and full production/CI/original validation remain required. Preserve initial startup9/14,post-link10/14,missing-inspection four failures,wrong boolean catalog build,initial record41/45 and clock27/28 premises,plus missing example-file scaffolding failure. Consolidated altered Ericsson notices/full Apache license in both local packages;no source banners,draft-license commit,production BEAM or public package. Maintain explicit ports/distribution/scheduler/resources/native-record/time-warp/full-inspection boundaries. Require all2672 prior fixture sources/expectations/generated hashes and six exclusions unchanged,full4170 local plus pinned3648 original and same-head CI after publication. Journal0021 will close before149 would exceed32KiB;verify working and canonical Git-blob digests and append149 only to0022.
# Part151 - 2026-10-12 - Repair the native record guard boundary

Before implementation, inspect150 immutable abort/149 ledger and pinned OTP-29.1.1 lib/stdlib/src/erl_lint.erl gexpr is_record clauses. Reuse existing C# AST literal types, guard validator and diagnostic corpus; no external library or production BEAM dependency. Native is_record/3 guard requires a literal atom name and literal integer or atom third argument; it does not require a positive integer (correct the provisional150 next-step wording). Keep weak dynamic body/apply BIF behavior unchanged. Reject dynamic guard operands with the existing IllegalGuard diagnostic and independent native illegal_guard_expr expectation. Preserve the published invalid positive source in150 and migrate that exact source into a rejection contract; replace its positive slot with a newly named literal guard source and record an explicit before/after ledger. Add separate local/remote dynamic-name/dynamic-size/nonliteral guard rejections and literal integer/atom guard positives. Do not add exclusions, change historical expectations or mask the native compilation abort. Validate locally then full source-built OTP and same-head CI before declaring repair verified.

## Part153 - 2026-10-12 - Record expansion and compiled tuple-test repair plan

Before implementation,read152 complete3654/3657 failure and pinned erl_expand_records.erl literal integer nonpositive clauses,sys_core_fold.erl simplify_apply/get_fixed_args,beam_core_to_ssa.erl call_type/is_guard_bif/internal_cg is_record,and erl_bif_op.c weak is_record3. Reuse C# AST,existing argument evaluation/bindings and immutable tuple terms;no dependency. Source suppression only applies to a literal integer node before Core folding;unary +/- nodes must execute operands. Native Core converts known literal atom tag/positive integer size (including big integers) into tuple/arity/tag checks after argument evaluation;literal proper apply3 can become that direct call. Actual weak dynamic BIF still requires small integer size or native-record atom. Adapt those selected compiler contracts without weakening runtime validation. Preserve152 failures/sources and explicitly correct only three invalid independent premises using source/actual native evidence,with a before/after ledger. Add positive big literal/side effects,unary zero/negative,proper-static-apply and genuinely dynamic weak-BIF cases. Keep historical sources/expectations/generated hashes unchanged outside the named ledger exceptions,no new exclusions/default optimizer policy. Full local/source-built native/CI proof required;identifier/character and HTTP packet drafts remain isolated until repair proof.

### Part153 execution decision - 2026-10-12

After publishing immutable152 failures and auditing their exact expansion/Core/weak-BIF paths,combine the repair with the independently tested identifier/character draft in one production checkpoint/full pinned run. This replaces the provisional isolation-until-repair-proof scheduling choice above;it does not change proof requirements or declare the repair verified. Draft4320/full passed118 new modules/17 scanner diagnoses/two host checks/four language exports,with2782 old source/hash/expectation contracts preserved. Integrate selected files only,retain main record/Execution repairs and explicit three-premise correction ledger,then run full combined production pipeline and new-head oracle/CI. This avoids a separate pinned compiler rebuild for the already tested draft. Packet75/75 framing/TLS remains entirely isolated until HTTP/reference validation;no packet export promotion.

Identifier/character reuse/source decisions were recorded before their isolated implementation in artifacts/identifier-text-prototype/implementation-plan.md. Pinned bif.c text/unsigned field rules,utils.c proper byte lists/64 and38 byte bounds/NUL validation,erl_printf_term.c reverse identity fields,erl_node_tables.c/channel atom retention/atom.names false index0,and erl_scan.erl Unicode/escape/scanner errors guide the port. Reuse actual C# term identities/bounded concurrent atom registry,SDK spans/unchecked arithmetic/Rune decoding;no dependency. Preserve Term.ToString/ETF debug behavior and common ten-Atom cache. Foreign channel indices are backend specific;only actual disconnected local parse is implemented,with no alive/OS port fabrication. Compile malformed lexical fixtures through an explicit erl_scan framed diagnostic route;all103 existing compiler diagnostic commands remain unchanged. Invalid UTF16 stays local-only;full scanner annotations/continuations/quoted-string escape expansion,connected distribution/ref magic identity/physical resources remain unsupported. Consolidated altered Ericsson notices required before the production package check.

## Part155 - 2026-10-12 - Packet decoding source/reuse plan

Read the isolated implementation-plan before promotion and exact pinned erl_bif_port.c decode_packet3/options/HTTP/TLS callbacks,packet_parser.c framing/HTTP catalogs/token normalization/URI/TLS,packet_parser.h body stripping/dispatch,and decode_packet_SUITE.erl bit offsets/prefixes/limits/neg/HTTP/IPv6/line/TLS cases. Reuse existing immutable BitString/terms/registry,SDK BinaryPrimitives/read-only spans and ordinal catalog lookups;no external parser/network library/production BEAM. Native HttpClient/Uri parsing would change permissive OTP request/version/URI/error and header continuation rules,so adapt original control flow. Cache only semantically owned immutable protocol/header/method atoms. All selectors and options are implemented together;no unsupported HTTP stub is promoted. Managed owned copies replace native subbinary views;entire raw input reuses its immutable binary. Resource/allocation/error-stack metadata and native unsafe overflow slices remain explicit limits. Before promotion standalone289 tests,then4619/full and expanded4650 tests pass;exact new-head original proof remains required. Preserve all old2909 source/independent expectations/generated hashes/caller policies and120 diagnostic contracts/six existing exclusions. Consolidated altered Ericsson Apache credits required;public-license draft excluded. No new source license banners,dependency,public NuGet or physical OS port claim.

## Part157 - Current-code and process-table source/reuse plan - 2026-10-12

# Module loading queries draft plan - 2026-10-12

Main155 b4db97e stays frozen for original4121/CI4650. Before implementation read pinned OTP-29.1.1/ad058237 beam_bif_load.c module_loaded1/loaded0 and erlang.erl loading docs,actual ModuleRegistry register/Apply rollback,ModuleDefinition.Register and OtpModules installer. Native module_loaded requires an atom and current code whose on_load is completed;loaded lists current or old code units. Implement actual owned CLR current module state,not a native-name whitelist or fabricated constant. Registered runtime/OTP callbacks publish real owned module code;compiled definitions publish even with zero user exports. ModuleDefinition registration becomes atomic;ModuleRegistry rollback restores both exports and module state. A copied immutable snapshot protects loaded-query concurrency. Current backend has no pending on_load/hot-code/old-version lifecycle;do not claim those paths or implement check_old_code via a constant. Reuse existing registry gate/sets/immutable result terms and compiler definition;no external loader/reflection/production BEAM. Read source/license before port;consolidated Ericsson beam_bif_load copyright/full Apache notice required before promotion. Add independent native modules for current/unknown/nonatom/list uniqueness/backend-variable module inventory and host zero-export/rollback/snapshot/concurrent publication tests. Preserve all3229 old fixtures/hashes/expectations,120 diagnoses,778 expressions/six exclusions. Full local then same-head exact original proof required. No whole module,physical code unload/NIF/default module_info metadata/performance claim.

Execution: initial draft4671/full passes,including18 independent native-source query cases/two direct MFAs/one host lifecycle check. Strengthen the host test to parse a real zero-export module and start a dedicated reader while a writer has published only one of two exports;observe that reader blocks before releasing the writer. Separate test deadline/observation constants;host probe passes. Optimize owned query snapshots with a dictionary retaining one immutable Atom per actually loaded module;fresh result cons cells are built directly under the gate without LINQ/intermediate arrays. Restore the same Atom objects on rollback;no global atom-object cache extension or native-speed claim. Main stillfrozen155 until156 original result. Full main pipeline/reference proof required after promotion.

Process-table extension plan before implementation:read pinned erlang.erl processes_iterator/processes_next wrappers,bif.c erts_internal_processes_next1,erl_ptab.c erts_ptab_processes_next and25 scanned indexes per reduction,and erl_process.h ERTS_DEFAULT_MAX_PROCESSES=(1<<20). Inspect actual ProcessRuntime creation/removal/monitor/link/initializer lifecycle. Add a real bounded owned sparse slot table with freed-slot reuse and distinct existing monotonic opaque Pid identities;include initializer in capacity,throw actual system_limit before starting excess work,and free slots atomically before completion notifications. Sparse sorted occupied indexes avoid allocating a million-entry array or repeatedly scanning absent slots;batch cursor/maximum result/scan window follows original structure,with an explicitly separate managed work budget instead of pretending native reductions. No snapshot-as-cursor facade. Preserve the wrapper's deliberately unvalidated cons-head/cursor/tail passthrough,empty-list private cursor checks,inclusive capacity endpoint and none termination. Cursor state is opaque and inventory/backend scheduling differs;do not claim native lock-free tables/pid bit-permutation/full reductions. Add independent original corpus plus meaningful host capacity/reuse/stale-Pid/teardown/buffered-dead-Pid checks. All inherited query/source/fixture contracts must remain unchanged;full local/native proof required before promotion. Consolidated source credits:erlang.erl/bif.c Ericsson1996-2026;erl_ptab.c Ericsson2012-2025;erl_process.h header credit to verify. No dependency,BEAM,source banners or public license publication.

## Part163 - 2026-10-12 - Owned module information plan

Read isolated implementation-plan before coding and pinned erl_bif_info.c query dispatch/default field ordering/current export/private code/NIF/HiPE contracts,erl_internal.erl real predefined functions and beam_asm.erl default version derived from code MD5. Reuse actual gated ModuleRegistry/Apply rollback,immutable terms,compiler IR/local identities and SDK FrozenDictionary/MD5/assembly identities;no new dependency or production BEAM. Cached immutable snapshots are a C# optimization that must invalidate on real publication and restore on failed transactions. Keep source-declared arrays separate so old generated constructor output remains stable. Bare module names without owned code provenance do not fabricate metadata. Actual C# metadata is backend specific;full hidden/anonymous/unused optimization,user attributes/hot code/options and native resource/performance contracts remain unfinished. The consolidated source notice must precede local package validation;owner license stays untracked.

## Part165 source-attribute plan

# Owned source attributes plan - 2026-10-12

Freeze published163f64c951 for1644311 native comparison/4855 CI. Read OTP-29.1.1 erl_parse.yrl build_attribute/attribute_farity/normalise/term,v3_core attribute proper-list preservation/scalar wrapping,beam_core_to_ssa attributes/include_attribute and beam_asm build_attributes/set_vsn/module_md5 essentials before code. Retain custom source attributes in exact declaration order including repeated names;proper-list values remain lists,scalar/improper lists wrap once. Explicit vsn stays unchanged;default version is prepended only if absent. Code MD5 excludes source metadata chunks;do not hash arbitrary attributes into local function identity or actual code fingerprints.

Reuse typed immutable terms/compiler AST/bit construction/backend canonical serialization and gated registry descriptors/cache. Normalise literal atoms/numbers/strings/list tails/tuples/maps/constant binaries and direct signed numeric literals;preserve farity-to-tuple rewriting inside attribute values but not map keys/binary expressions. Reject computations,variables,matching/effects and compile/import/on_load/NIF/type/spec/native-record control attributes that are not implemented,never silently pretend they are passive metadata. Current no_ssa_opt/records/module/export handling stays unchanged. Full remote fun literals/documentation/type annotations/compiler directives remain scoped rather than false broad normalise parity.

ModuleDefinition gets an optional immutable source-attribute list;generated C# constructor gains a fourth argument only for actual attributes,all3407 inherited hashes unchanged. A separate serialization option excludes metadata for canonical code identity/digest;all old identity digests stay unchanged. Runtime descriptor/snapshot includes real attributes and preserves source/default vsn rules under existing publication/rollback gate. General declaration APIs and complete user compile options/hot code/NIF/optimizer inventory remain unfinished.

Independent permanent source scenarios cover explicit vsn scalar/list/binary/map/string/negative,float,custom atom/list/improper/tuple/map/bits/function-arity values,repeated ordering and default vsn/list preservation. Host proof rejects executable attribute expressions/unsupported semantic controls without effects and verifies attribute-only edits do not change code/fun fingerprints. Whole isolated/main pipeline/notices/old corpus and diagnostic routes guard before promotion;native164 must be retained before promoting165. Preserve all old expectations/context/policy/exclusions and record every failure before correction. No new dependency/production BEAM/source banners/public owner-license or NuGet publication. Consolidated altered-source credits:erl_parse/beam_asm Ericsson1996-2026;v3_core Ericsson1999-2026;beam_core_to_ssa Ericsson2023-2026 (verify headers).

Part167:retained source-built OTP discrepancy proves v3_core.erl attribute/1 uses is_list/1 as a list-tag check,including improper cons. Reuse existing immutable Cons/Nil type checks; a proper-list walk is semantically incorrect. Correct Values and the single published wrong assertion with immutable before/after ledger;add four native boundary fixtures. No new dependency/license/package publication;owner license remains untracked.

Module deletion candidate audit:use existing ModuleRegistry gate,transaction rollback and immutable callback/descriptor snapshots;no additional package. AssemblyLoadContext unloading operates on assembly ownership and cannot implement Erlang per-module export deletion or retained local functions;do not use it as a substitute. Read exact pinned beam_bif_load.c current-to-old transitions and current/old loaded catalogue distinctions;per-process active code/purge requires separate ownership work.

Explicit same-module remote calls use the existing current registry dispatcher;source audit v3_core.erl expr/2 keeps remote icall distinct from local iapply. Remove the compiler's old self-qualified shortcut;add one permanent delete-then-explicit-call comparison. Existing unqualified local calls/closures retain old code. General remote tail/code-frame tracking remains pending before CPC/purge.

Source tail candidate audit:reuse typed source IR,actual per-entry owner registration and the existing loop/ValueTask backend. Reject reflective delegate-target guessing and actor frameworks as code provenance substitutes. Source-directed transfer matches pinned remote call_ext_only/local call_only intent;this CLR adaptation does not establish physical BEAM frame/resource or faster-than-OTP performance. NativeBuiltin/anonymous/local-function tail generalisation and execution version leases remain separate scope.

Canonical external ownership audit:reference identity in RuntimeFunctionEntries,not only equal ExternalFunctionIdentity metadata,proves the standard cached current-dispatch callback. Preserve arbitrary C# external callbacks even when metadata equals a canonical entry. Focused failed/passed evidence precedes full validation;no package/dependency change.

Part173 static runtime callback tail audit:read pinned beam_ssa_codegen build_call/build_fun_call separately. Reuse existing frame scopes/ValueTask/control transfer;no new dependency. Static qualified non-erlang callback transfer releases source frame;general fun call_fun retains continuation. Do not generalize canonical metadata into compiler lowering provenance. Actual image admission/CPC/purge pending;no native performance claim.

Part175 source-image foundation:reuse actual source callbacks/IR owners,registry gate,immutable old snapshots and separately locked active counts;AsyncLocal identifies the local owner but cannot serve as another process execution inventory. Carry exact image on local tails even when the same IR object is republished. Generic call_fun retains caller continuation;canonical external metadata does not prove static lowering. No new package/native code-resource/performance claim;CPC/purge admission and matching-code fun retarget remain separate scope.

Part177 CPC audit:reuse real current/old image counts and owned process pending-signal admission/selective mailbox. Each request has reference identity even for equal IDs;termination replies false before discarding pending signals. Preserve synchronous callback throws/caller AsyncLocal restoration while asynchronously held callback image counts remain live. Cache two bounded immutable protocol atoms. Native priority/dirty schedulers/physical stacks/literal GC/purge admission remain unfinished;no external framework/new package or fabricated false answers.

Part179 source fun audit:reuse canonical owned code descriptors,source publication owners/image handles and existing tail transfers. Inspect pinned erl_fun.c and beam_ssa_codegen.erl;matching metadata on arbitrary host callbacks does not prove compiler ownership. No new dependency. Native purge admission/resources remain separate scope.

Part181 purge audit:reuse immutable image identities,registry ownership gate,queued real CPC/monitor/termination and SDK SemaphoreSlim/TCS/CWT. Separate image reservations from AsyncLocal flow;keep local-tail reservations continuous;new old-fun waits never count as executing old code and still admit control signals. Source wrapper purge_module differs from inline BIF calls. Read pinned erts_code_purger/erlang/erl_fun/beam_bif_load;no new dependency. Owned cooperative workers are not native global actor/process capacity/kill concurrency/autoload/physical resources or uncooperative CLR preemption. Parent Git metadata is shared by isolated drafts:never commit while a draft pipeline is running;SDK SourceRevisionId changes invalidate incremental output.

Part183:reuse .NET10 Stream/ArrayBufferWriter/Rune and immutable BitString.WriteTo for actual raw bytes,not TextWriter transcoding. Preserve three-argument ProcessRuntime constructor ABI;new overloads borrow streams. Default Windows standard handles wrap borrowed unbuffered FileStream independently of Console.OutputEncoding;conditional Unix stdin uses real TTY ioctl,never exercised by development checks. Pinned erlang/bif/utils audited;no new package/source copying/production BEAM. Framework MIT notice remains. Native errno cause/resource/scheduler/partialwrite/realTTY verification unfinished. Raw oracle BaseStream capture verifies independent new outputhex;old sources/outcomes/hashes/contexts/policies unchanged.

Part185:reuse owned process registry/gate,mailbox control wakeups,SDK TCS/cancellation and actual timer handles. Pinned erlang/erl_process/erl_proc_sig_queue/erl_hl_timer audited;no new package or actor framework. Synchronous acknowledgment occurs only on actual cooperative pause;per-owner lifetime and receive/PID timer deadlines are retained. Native dirty scheduler/preemption/cross-owner signal races/cycle diagnostics/counter exhaustion/resource/performance unfinished.

Part187 prototype:source-guided iterative native term printer using SDK ArrayBufferWriter/Rune/UTF8/BigInteger/scientific formatting and actual owned streams. Reuse source-owned identity/channel fields;never approximate with general Term.ToString. Preserve raw Latin1 strings versus UTF8 atoms and ignored output write failures. No new dependency. Qualified literal fun syntax uses pinned v3_core make_fun lowering;dynamic syntax/guard folding and full native metadata/HAMT/platform/resource/upstream/performance contracts remain unfinished.

Part189 prototype:reuse owned runtime identity and actual decoded PID/port/reference nodes with SDK weak references/CWT;do not pin foreign containers or share registry across runtimes. Iterative traversal supports nested lists/maps/tuples/fun environments. Pinned type union/options validation and local/known metadata ported. Networking/dynamic naming/native GC timing/host imports remain explicit prerequisites;no fabricated connected entries/new package/performance claim.

Part191 prototype:reuse actual owned spawn/atomic monitor/link,group leader inheritance and termination/slot cleanup. Port pinned local shortcuts and unconnected crasher behavior instead of fabricated remote PIDs. Source spawn2 legacytuple dispatch retains apply2 badfun behavior;do not substitute directMFA invocation. No dependency. Real networking/remote code/handshakes/logger warnings/resources/upstream/performance remain unfinished.

Part195 draft:reuse actual bounded AtomNameRegistry indices,owned immutable maps and iterative printer;no package. Flatmap direct atoms use source internal identity order while language comparisons remain exact semantic order. Explicit bounded byte alternatives keep all original payloads and reject every other byte sequence;no normalization or erasure of failed192 proof.

Part195 combined draft also reuses actual auth name lookup and existing gen_server infinity protocol;four erlang cookie wrappers do not create fake auth state or read user cookie files. Automatic auth/distribution startup remains unfinished.46 cookie scenarios and5236/full separate cookie draft pass before combining with the5187/full display-order draft.

Part197 prototype:source-directed node monitor/disconnect/trap current unconnected-state port. Reuse actual runtime identity,mailbox/name registry,existing lists member short-circuit and real gen_server kernel infinity requests. No actor framework or dependency. Connected channel/monitor counts/automatic-connect/dynamic-naming/transport remain unfinished;do not fabricate a connected node or a successful disconnect flag. Reformat source-wrapper classification as semantic switch arms without changing historical signatures.

Part199 prototype:reuse actual owned process control admission/death cleanup,registry export dispatch and mailbox selection hooks. Port pinned saved-call ring replacement/chronological observation into a bounded SDK array with allocation-free disabled fast path. No package/framework/production BEAM. Record actual logical exports/send/receive/timeout events;native compiler/JIT internal MFA choices and physical scheduling/reduction/heap/resource equivalence remain explicit scope. Cross-owner flag updates must run via real control requests,not shared flag mutation.

Part201: source-directed C# adaptation of OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 erlang.erl port wrappers, erl_bif_port.c open/settings/data lookup, io.c port connect/exit/info/data signals, erl_port.h default information keys and erl_bif_info.c item construction. Copyright Ericsson AB 2001-2025, Apache-2.0; modified for CLR Process/Stream resources and the existing owned runtime/mailbox. The external-process backend has real handles, linked owners, registered names, actual byte pumps, EOF/exit-status and immutable data storage. Driver call/control callbacks are absent and return badarg as the original spawned driver does. Unported: native driver ABI/fd/stdio drivers, all options/metadata, exact busy watermarks/async scheduling/platform errno and distribution; incoming packets have an explicit managed16MiB resource cap. No production BEAM, new package, source banners or owner-license publication.

Part203 prototype: altered source-directed C# adaptation of OTP-29.1.1/ad058237 io.c read_linebuf/flush_linebuf and erl_bif_port.c line/packet settings. Preserve the original Main/Full/CR-inside/CR-after transitions, byte boundaries, CRLF stripping, exact-capacity newline and two-stage deferred-CR EOF flush. SDK StreamReader.ReadLineAsync cannot preserve raw bytes or noeol chunk boundaries;reuse existing Process/Stream and a bounded byte accumulator,no package or actor framework.20 new source cases and inherited28 port cases pass in focus. Managed line buffers have an explicit16MiB limit,separate from packet limits. Native driver/fd/stdio/busy/platform/resource/upstream/performance remain incomplete. Correction:Unix sys_drivers.c spawn_control has a private forker/SIGCHLD callback;the selected ordinary guest control operations return badarg. The managed backend does not reproduce that private native memory protocol;Windows spawn driver has no control callback.

Part203 final draft adds a21st source case proving that explicit port_close discards a buffered partial line. The first draft incorrectly flushed that tail on close;io.c only flushes it for EOF before soft EOF/termination. Preserve the failed focused scenario and corrected source control flow. Correct source-wrapper arity classification for open_port2/port_connect2/port_control3 and the earlier generic no-control-callback comment;host asserts wrong arities remain unclassified. No inherited fixture,expectation,compiler policy or exclusion changes.

Part205 prototype: altered source-directed port of OTP-29.1.1/ad058237 bif.c monitor(port,...),link/unlink/send_exit_signal_bif and io.c erts_deliver_port_exit/port monitor termination. Reuse actual port table,shared process monitor/reference/alias ownership,mailbox admission/priority and death cleanup;no new dependency. Port monitors accept local identity/name/local name tuple;remote port/name rejects badarg. DOWN reports port kind and original target,custom tags/priority/alias modes preserved;demonitor and observer death use actual shared entries. Explicit exit/exit_signal normal also closes non-owner's port;kill becomes killed. Owner/link death normal-drop remains separate. Priority port links and dead local link failures follow pinned source. Actual monitored_by client entries and absence of driver process monitors are queryable. Native ABI/fd/stdio/physical scheduling/busy/distribution/resource/full upstream/performance remain incomplete.

Part207 prototype: altered source-directed adaptation of OTP-29.1.1/ad058237 Unix sys_drivers.c output and Windows sys.c output,with io.c call_driver_output. Packet1/2 output exceeding255/65535 is accepted as a driver command then closes the actual port with einval;it is not invalid iodata/badarg and must notify real links/monitors. The corrected backend emits original-shaped EXIT/DOWN and removes the resource;no OS bytes are written. Reuse current real port cleanup/notifications,SDK immutable bytes and independent protocol width.12 source cases cover inclusive maxima,one-byte overflow through command2/3 and Port ! command,empty packets and malformed iodata preserving a live port. Incoming managed16MiB packet/line policies are separate and unchanged. No new package/framework/production BEAM;native ABI/fd/busy/full scheduling/platform resources/performance remain unfinished.
Part209: source-directed adaptation of OTP-29.1.1/ad058237 erl_bif_port.c option parser, erl_driver.h watermark range, Unix sys_drivers.c outputv/ready_output hysteresis. Reuse SDK Process pipes and async writes; no package or actor framework. A real byte queue replaces semaphore ownership as the busy condition; accepted writes account bytes, high watermark suspends admissions, drain below low or empty wakes senders, nosuspend declines busy admission. Packet headers contribute to queued bytes. busy_limits_port accepts disabled and positive native-size pairs with low clamped to high; atom line selects512; parallelism selects queued worker versus immediate async write initiation. Completed task tracking is pruned. Physical OS partial-write queue measurements and BEAM scheduling remain distinct from managed pending async bytes; msgq watermarks/native fd/argv0/shared stderr/options remain subsequent work, not silently accepted.

Part211 prototype: reuse actual port table,shared byte queue,SDK async continuations and owned process cancellation for distinct process-to-port message pressure. Reference erl_port_task.c and bif.c;Apache-2.0 Ericsson source attribution in consolidated OTP-PORTS.md. No package/actor framework. Preserve generated module sources/hashes;Execution's async send branch and registered send wrappers await pressure while synchronous host-only helper retains enqueue behavior. Ports have real message bytes rather than synthetic result flags. Physical BEAM scheduling/memory and OS fd/argv0/shared stderr remain separate scope.

Part213 prototype: reuse SDK Process for ordinary ports and typed owned native children only for descriptor/argv0/overlapped options;no package/framework/production BEAM. ProcessStartInfo cannot share child stdout/stderr or replace argv0. Use actual Windows handles/CreateProcessW and Linux64 GNU libc posix_spawn file actions,with cancellation-safe nonblocking parent pipes and owned child reaping. Original sys.c/sys_drivers.c direction/stdio/exit/error differences are preserved rather than merging independent readers. System API/ABI documentation consulted: https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw ; https://learn.microsoft.com/en-us/windows/win32/procthread/creating-processes ; https://raw.githubusercontent.com/bminor/glibc/master/posix/spawn.h ; https://man7.org/linux/man-pages/man3/posix_spawn.3.html . No glibc implementation copied or redistributed;system dynamic interface use only. All remaining option spellings now have concrete parsing/backend behavior in this prototype;full native driver/fd formats/platform/resource/errno/signal/performance scope remains partial. Sandbox named-pipe connection denial is recorded separately from repaired compile/quoting/search/backend defects.

Part215: fd ports borrow existing OS resources rather than launching Process. Audit pinned erl_bif_port.c descriptor/small-integer/name/settings parsing and sys/unix/sys_drivers.c fd_start/fd_stop/control plus sys/win32/sys.c translate_fd/fd_start/threaded_reader. Reuse Stream/Task, SafeFileHandle, runtime ownership/monitors, line/packet/pressure queues and generated module compiler; no package or production BEAM. Linux readiness uses libc poll with zero timeout and cancellation-aware delays, blocking writes use workers as the original async fd writer does, and close does not close caller descriptors or alter flags. Windows handles0/1/2 translate to standard handles, other values to handles; ReadFile/WriteFile use worker threads with CancelSynchronousIo, THREAD_TERMINATE access and cancellation retries to cover the pre-call race. Per-read CR/CRLF translation follows the Windows source, separately from Unix byte-preserving reads. System interfaces consulted: https://man7.org/linux/man-pages/man2/poll.2.html ; https://learn.microsoft.com/en-us/windows/win32/api/ioapiset/nf-ioapiset-cancelsynchronousio . No system implementation code copied/bundled. Concurrent external descriptor close/reuse/read, TTY reopening/flags/window-size control, native ABI and complete resource/scheduling contracts remain explicit limitations; selected OS pipe/file and inherited descriptor tests do not prove those contracts.

Part216: direct original comparison corrected fd metadata/settings: erl_bif_info.c/erl_port.h return the os_pid tuple with undefined in singleton and default info; erl_bif_port.c rejects exit_status for non-spawn drivers. Reuse the same borrowed OS streams and lifecycle;no resource identity/byte normalization or new dependency. The independently expected done outcomes and all prior4033 sources/generated hashes are preserved;five new Part215 source assertions and five independent IO templates are corrected explicitly. The oracle reporter now checkpoints every64 accumulated cases plus every new failure,final completion and caught infrastructure abort,avoiding a full growing JSON rewrite after each success while retaining every final row and unmodified comparison logic. Hard process termination can lose up to63 recent progress rows;it cannot produce a completed/successful report. Unit regression and the existing unavailable-oracle full-pipeline check guard final/failure/abort saves. This accelerates development reporting;it is not an Erlang execution benchmark.

Part218: source-guided spawn_opt/2,3,4,5 selected creation contracts. Audit erlang.erl forwarding/tuple-function guards and local/remote crasher behavior,bif.c spawn_opt_4 option/type failures,and erl_process.c erts_parse_spawn_opts/erl_create_process monitor/link installation. Reuse real ProcessRuntime process table/group leader/source callbacks,Monitor/alias/tag/priority delivery infrastructure and error-info capture. SpawnWithOptions holds the existing runtime gate through creation,link flags and monitor registration,so child termination cannot precede monitor installation. No actor framework/package/production BEAM. Link/monitor option sequences overwrite flags exactly as inspected;tuple callbacks intentionally create a child which fails badfun through apply/2,as the baseline does. Connected distribution and non-link/monitor spawn options (CPU priority,heap/GC/message-queue allocation hints,async_dist/scheduler) remain unfinished rather than being silently accepted as effective. No physical scheduling/resource/full module compatibility claim.

Part220: source-guided hibernate/0,3 and delay_trap/2 adapt OTP-29.1.1 erlang.erl, bif.c and erl_hl_timer.c. Reuse the existing runtime mailbox, cancellation, module registry and immutable terms; no new package or production BEAM dependency. Hibernate/3 discards the old language catch/after stack and resumes its MFA after a message without consuming it; hibernate/0 retains continuation. Delay uses selective receive and original unsigned32 timer limit, with segmented CLR waits. CLR cannot reproduce per-process BEAM heap shrinking or physical scheduling; those contracts remain partial.

Part221: original5033/5034 exposed one hibernate256 mismatch. Reinspect bif.c courtesy loop and beam_common.c apply export-stub resolution:MAX_ARG255 bounds courtesy scanning,not wake apply registers. Remove incorrect wake cap and let existing module registry resolve missing arity256 as undef;rename owner constant MaximumCourtesyArity. Preserve independent done outcome,explicitly correct only that new220 source expectation and add255/256 dormant-before-undef checks. No dependency/exclusion change;initialraw5033/5034+fd8/8 retained.

Part223: source-guided pure format_cpu_topology/1 adapts pinned erlang.erl cput_i2e consecutive grouping/order/unspecified levels/logical leaf/error contracts. Actual garbage_collect/0,1,2 adapts erlang.erl,bif.c,erl_process.c options and system-task/result protocols,using real global CLR System.GC major/minor and existing owner admission/termination. Distinct request identity preserves duplicate equal async IDs. Original exported garbage_collect_message_area/0 is nif_error(undefined),with no BIF;preserve its error without dummy collection. Inspect/reuse existing mailbox,process/runtime,immutable term/registry and .NET libraries;no external package/framework/production BEAM. CLR global heap differs from BEAM private per-process heap/root scanning/reductions/dirty tasks/max_heap/scheduler/resource semantics;do not claim those. See OTP-GARBAGE-COLLECTION.md for source audit.


Process-info prototype: before implementation audit pinned erl_bif_info.c pi_1_keys/process_info_bif/pi_args/process_info_aux/current_function/current_stacktrace and erlang.erl declarations; inspect .NET ProcessContext AsyncLocal frames, Mailbox pending signals/waits, ProcessRuntime dictionaries/monitors/suspension/death. Reuse existing immutable terms, queues, reference correlation and Task cancellation; no package/actor/production BEAM. Actual managed observable fields are appropriate; BEAM heap/reduction/resource default vector is unavailable, so process_info/1 remains pending. Source/notice/limitations: docs/OTP-PROCESS-INFO.md.

Sequence tracing prototype (2026-10-13): inspected existing C# ProcessRuntime,Mailbox,ProcessContext,ErlangOperatorValues,spawn/monitor/alias helpers and ErlangClockState as reuse candidates. Reuse immutable Terms,actual contexts,shared runtime gate,selective mailbox matching,reference ownership and real wall/monotonic/unique clocks;no actor framework,external tracing package or production BEAM. Native source control flow cited in OTP-PORTS.md defines token and default tracer protocol. Mailbox carries opaque token snapshots plus a separate preserve sentinel;the receive hook runs after releasing mailbox lock to avoid inversion with runtime-gate sends,and existing saved-call callbacks remain separate. Trace delivery is an actual message to the configured alive local PID,with atomic tracer switching,dead-tracer clearing and self suppression. Synchronous spawn descriptors expose the actual Erlang callback/MFA/options/args and share the monitor ref;only actual matching messages update receive clocks. Preserve all inherited compiler policies/contracts except root's separately evidenced hibernate256 correction and two appended boundary cases. Port/NIF tracer support,connected distribution,async spawn reply integration,all exit/DOWN/control flows,sensitive/reset operations and native scheduler/resources remain unimplemented rather than producing fake events or unused-option success. Existing system_flag/system_info dispatch must be composed with other agents at integration;these registrations implement only sequential_tracer. Owner license draft remains absent from archive/prototype/packages;source notice banners are not introduced.

Async spawn-request/sequential-trace integration adapts pinned OTP-29.1.1 erl_process.c erts_send_local_spawn_reply and local spawn token handling,bif.c send_error,under retained Ericsson AB Apache-2.0 notices. See OTP-SPAWN-REQUEST-SEQUENCE-INTEGRATION.md. Actual child reply tokens travel with pending success messages;parent clocks change at actual matching receipt. Error replies carry no token. Existing immutable terms and process/mailbox/monitor/alias lifecycle reused;no dependency or physical scheduler/distribution claim.

Integrated spawn/native/compiler slice reuse audit: inspect pinned erlang.erl,bif.c,erl_process.c,dist.c for spawn_request;erl_record.c/h,records.erl,erl_bif_op.c,external.c/h,utils.c,erl_term.h,erl_term_hashing.c for native immutable values/ETF/order/hash;erl_parse.yrl,erl_expand_records.erl,erl_eval.erl,erl_lint.erl,erl_internal.erl for syntax/types/defaults and diagnostics. Reuse existing .NET BigInteger,immutable term tables,actual process/mailbox/monitor/alias/module lifecycle,compiled metadata,Roslyn code generation and parser/token owner types;no dependency/actor framework/production BEAM. Exact record headers/notices appear in native-records-prototype.md,native-record-syntax-prototype.md,native-record-completion-prototype.md and OTP-PORTS.md. Two numeric foundation hash assertions are SDK-derived pending original proof;no independent-native claim or exclusion. Partial per-process heaps,complete lint/warnings/code staging,connected distribution and full native resources remain gaps.


Async error-token source correction: pinned erl_message.c erts_queue_message uses am_undefined,not NIL;matched receive in emu/msg_instrs.tab preserves the prior sequence token. This is the actual child-null error path from erl_process.c. Adapt preserved-token mailbox sentinel accordingly;one unpublished fixture label assertion/name is corrected without changing its independent done outcome. Prior successful local assertions are retained as historical evidence;no published4186 contract or exclusion changes.


System-reply sequential token integration adapts pinned OTP-29.1.1 erl_process.c system-task replies,erl_proc_sig_queue.c process-info/RPC/suspension/DOWN replies,erl_hl_timer.c timer messages and erl_message.c/am_undefined receive semantics in msg_instrs.tab. Retained Ericsson AB/contributor Apache-2.0 notices/full license apply. Reuse actual recipient lookup/mailboxes/correlation/priority/timers with preserved-token sentinel;ordinary sends and EXIT remain distinct.20 appended source contracts and precise producer audit in sequence-system-message-audit.md;full validation/original comparison pending. No new dependency/native heap/scheduler claim.


Part 227 repair adapts pinned OTP-29.1.1 erlang.erl spawn_request overload redispatch and bif.c/dist.c terminal request validation; erl_record.c local/qualified field access (Copyright Ericsson AB 2024-2026), emu/ops.tab atom-ID dispatch (Ericsson AB 1997-2026), beam_core_to_ssa.erl field lowering (Ericsson AB 2023-2026), beam_ssa_codegen.erl construction/update lowering (Ericsson AB 2018-2026), and beam_validator.erl constructor-only underscore rejection (Ericsson AB 2004-2026). Retain the complete Apache-2.0 license and existing notices. Reuse actual managed lifecycle, module/list/error metadata, immutable native fields and compiler semantics; no new dependency or production BEAM. Three explicit published source corrections retain valid independent done outcomes; the exact rejected constructor source is preserved as a measured diagnostic. No exclusions or harness weakening. See spawn-request-wrapper-repair-audit.md, native-anonymous-access-repair-audit.md and quoted-underscore-validator-repair.md.

Part229 raw-oracle failure diagnostics reuse the existing process capture and report checkpoint. Retain exact native stdout/stderr, exit code and fixture/stage before ETF decoding; decoder, independent outcomes, exclusions and failure exit code remain unchanged. This is development tooling, not a production BEAM dependency or evidence of native compatibility. Existing source/license decisions remain applicable; no new package.

## Combined match-spec/process tracing integration
Reuse the frozen12-file managed match compiler/evaluator once, production tracing callbacks and actual runtime/immutable terms/mailbox/process-info infrastructure. No package or production BEAM. Source from OTP-29.1.1 erl_db_util.c, erl_bif_trace.c, erl_trace.c and signal queue code defines real matching, event flags and test-only fake destructive mode. Production RunMode is Production; caller/mutation effects without real adapters are rejected. Admission-trace suppression is independent of seq preserve sentinel, and callbacks execute outside mailbox lock. Controls/admitted count/snapshots, GC/request death fanouts, logical process-info frames and async spawn token protocol remain inherited.

Process display adapts selected OTP-29.1.1 erlang.erl5477-5505 (public error/RPC wrapper), erl_bif_info.c4117-4155 (type-first/self/owner validation), erl_proc_sig_queue.c3368-3431,3564-3616 (real owner RPC/reference/undefined-token reply), and erl_process.c14896-14999 (current-first diagnostic intent). Copyright Ericsson AB 1996-2026. All Rights Reserved. applies to erlang.erl/erl_process.c; Copyright Ericsson AB 1999-2026. All Rights Reserved. applies to erl_bif_info.c; Copyright Ericsson AB 2018-2026. All Rights Reserved. applies to erl_proc_sig_queue.c. SPDX-License-Identifier: Apache-2.0. Existing retained license/notices apply. Native stack/address/register formatting is not copied or fabricated; the real managed logical Erlang frame chain is printed to actual standard error, before self/owner success. Type/pid/death/original argument metadata and preserved-token reply are selected native contracts. No dependency/source banner; physical BEAM stack, NIF tracers, sensitive-process flag and scheduling/resource costs remain explicit gaps.

Linked EXIT sequence-token propagation adapts pinned OTP-29.1.1 erl_process.c:14080-14081 (death link producer), erl_proc_sig_queue.c:1627-1865 (serial advancement, immutable token copy and live-target send event),4633-4782 (trap/control admission), bif.c:1763-1764 (explicit EXIT passes NIL), erl_trace.c seq_trace_update_serial and emu/msg_instrs.tab:161-179. Retained Ericsson AB/contributor Apache-2.0 notices and full license apply. Existing immutable record/term ownership, process gate, pending mailbox and matched receive protocol are reused; no dependency or source-file banner is added. Explicit exit/2/3 and exit_signal keep NIL clearing rather than fabricated token propagation.24 independent native-ready module fixtures and64 asynchronous linked-death host snapshots; original comparison remains root-owned. Ports/distribution, NIF tracers, physical scheduler/heap and general process-trace events remain bounded gaps.

Statistics prototype source attribution: altered C# adaptation of OTP-29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 erts/emulator/beam/erl_bif_info.c statistics_1 and erl_time_sup.c elapsed/previous-call accounting (Copyright Ericsson AB1999-2026), plus erts/preloaded/src/erlang.erl declarations (Ericsson AB1996-2026). Retained Apache-2.0 notices/full OTP-LICENSE.txt apply. Actual BCL monotonic uptime and ambient process USER CPU replace selected native time queries; physical scheduler/reduction/GC/allocator/IO statistics remain explicitly unsupported. No source banners/private license/new package/production BEAM. See OTP-STATISTICS.md and statistics-branch-design.md for scope and source distinctions.

Integrated CPU topology adapts pinned erlang.erl cput_e2i/set_cpu_topology (Copyright Ericsson AB1996-2026), erl_cpu_topology.c validation/sorting/set/get (Ericsson AB2010-2025), bif.c dispatch (Ericsson AB1996-2026) and erl_bif_info.c query (Ericsson AB1999-2026). Apache-2.0 full license/notices retained. See cpu-topology-state-prototype.md and CPU-TOPOLOGY-COMPOSITION.md for selected logical configuration scope and physical affinity gaps.

Integrated system monitor adapts pinned queue threshold/hysteresis and real notification delivery: erlang.erl Ericsson AB1996-2026; erl_bif_trace.c/erl_trace.c Ericsson AB1999-2026; erl_proc_sig_queue.h Ericsson AB2018-2025; erl_proc_sig_queue.c Ericsson AB2018-2026. Altered C# adaptation under Apache-2.0; full terms in OTP-LICENSE.txt. Real ordinary mailbox admission/removal and preserved system-reply sentinel are reused; unsupported physical/resource events are not fabricated.

Repaired all-feature composition reuses existing immutable terms, actual runtime gates/mailbox/monitor/alias lifecycle, owner RPC, standard streams and one shared12-file match-spec engine. No external dependency/actor framework/production BEAM or private LICENSE.local.txt. Six joint source cases and one actual host audit the real composed protocols; no physical BEAM display formatting or native scheduling/resource completeness claim. See platform-repaired-composition.md.

Bounded system_profile adaptation: pinned OTP-29.1.1 erl_bif_trace.c3709-3850 and erl_trace.c406-445/2550-2564, Copyright Ericsson AB1999-2026, Apache-2.0, retained licenses/OTP-LICENSE.txt. Actual per-VM controls/timestamp-only PID/port ownership/previous state/death cleanup; recognized physical enabled effects explicit notsup, no fake profiling events. Existing immutable terms/live lifecycle/shared gate reused, no new .NET dependency. Detailed audit/scope/tests in system-profile-prototype.md. No original proof or whole-module claim.


2026-10-14 priority permission candidate: reuse existing immutable terms, Runtime gate, invisible Mailbox pending controls, real alias/monitor/port identities and .NET dictionaries/tasks. No external actor library or duplicate permission cache: neither would provide native signal ordering. Pinned OTP branches guide newly written C# local LINK/UNLINK/ACK admission; distribution wire ids, physical BEAM queue layout and process_info/1 remain pending. Source freeze only; build/reference execution unrun.

Internal match-spec flatmap entry ordering reuses canonical AtomNameRegistry and exact TermOrder comparison. A ConditionalWeakTable caches immutable sorted read-only entries, avoiding repeated evaluation sorting; no new external dependency. Controlled atom creation is tested independently, without resetting native/managed tables. Native HAMT ordering and absolute index identity are outside this bounded slice.
Halt lifecycle foundation adapts selected immediate nonreturn/VM status intent from pinned OTP-29.1.1 erlang.erl3357-3502 and bif.c4309-4410 (Copyright Ericsson AB1996-2026, All Rights Reserved; SPDX-License-Identifier: Apache-2.0). Retained full license/notices apply. Altered CLR implementation is logical-runtime scoped, uses real gate/cancellation/module/mailbox/timer callback lifecycle and preserves embedding host/independent runtimes. No erlang halt exports yet; live ports/flush/options/subprocess/dump/abort remain pending. Reuse .NET Tasks/Timer.DisposeAsync and existing compiler/runtime/port probe; no package/dependency/source banner/private LICENSE.local.txt. See halt-lifecycle-foundation.md and parent repaired-halt-runtime-design.md.

Halt live-port prerequisite, 2026-10-14: numeric managed host selection and flush/deadline coordination adapt the pinned OTP-29.1.1 bif.c halt_2, big.c term_to_Uint_mask, erl_process.c erts_halt and erl_init.c halt timeout control flow. The library reports logical runtime outcomes and joins its actual owned port tasks; it does not invoke native process-wide exit. Erlang halt exports, abort/core dump, Unicode slogan parsing, connected distribution and native physical scheduling remain unimplemented in this prerequisite.

Actual bounded BEAM host execution reuses existing immutable terms, serialization, ProcessContext cooperative checkpoints and preloaded CoreModules registry; it requires no native BEAM production dependency, dynamic compiler, actor framework or simulated heap. Own bytes/read-only decoded models avoid caller mutation. BCL BigInteger/ZLibStream/BinaryPrimitives implement actual supported data transformations. ModuleRegistry publication and truthful generated metadata stay deferred to a separate transaction; InputSha256 is provenance, never native module MD5.

Actual bounded BEAM receive reuses Mailbox.ReceiveAsync for atomic exact-node consumption, controls/priority, tracing/token callbacks and segmented cancellation/suspension waits. No async selector under mailbox lock. Static valid timeout/pure matcher/zero frames are explicit bounded support; dynamic lazy validation and general save-pointer scheduling remain future cohesive APIs. No native runtime/package dependency.

## Based integer scanner prerequisite, 2026-10-14

No new dependency is introduced. Existing System.Numerics.BigInteger holds the selected based integer value; OTP-29.1.1 erl_scan source guides radix/digit/separator/error semantics with existing third-party attribution retained. Independent source fixtures and scanner error terms are declared separately from production conversion/diagnostics. Based floats, full scanner continuation and physical native resource limits are not promoted as complete. See OTP-BASED-INTEGER-SCANNER.md.

Captured closure host extension: immutable captures and known-target call_fun2 execute the verified original239 closure; original six/five provenance uses two retained batches. Runtime publication, generic fun execution, on_load, native function ETF and full frame/lease parity remain outside this subset. Source notices: Ericsson AB beam_file.c2020-2026, erl_fun.h2000-2026, erl_term.h2000-2026, beam_asm.erl1996-2026, beam_dict.erl1998-2026, jit/x86/instr_fun.cpp2021-2026, jit/asm_load.c2020-2026, emu/ops.tab1997-2026, Apache-2.0.

## Dedicated halt publication composition, 2026-10-14

Reuse the existing runtime gate, owned lifecycle/ports/cancellation, real Unicode io_request/io_reply mailbox/monitor protocol, immutable terms, compiler and OTP adapters. Optional runner installs three halt and two IO bindings; default484 Core/OTP bindings remain unchanged. No package dependency is added. Source/license attribution for altered OTP-29.1.1 selected halt/IO/dump-producer behavior is appended to OTP-PORTS.md with full retained OTP-LICENSE.txt.

A separate executable owns OS exit/abort and actual MDMP/ELF dump endpoints, preserving the reusable library and independent runtimes. Linux authorizes only its owned createdump child PID and resets permission, without host-wide security changes. A separate manual workflow builds the exact pinned original and executes predeclared fresh-process contracts, without ETF encoding or ordinary exclusions/normalizers. All24 raw strict contracts precede original observation;22 comparable contracts and2 physical format gaps have separate counts, with format-equivalence always false. Parent source-build verification and actual original execution remain necessary. See OTP-HALT-NATIVE-TRACK.md.

Mailbox callback isolation reuses BCL linked-list node identity, immutable entry snapshots, TaskCompletionSource signals and existing runtime-controlled admission. No actor package, spin timeout substitute, reflection mutation or native production dependency. Separate precedence/mutation epochs validate actual removal atomically; source/performance/concurrency gates remain independently required.



Halt original247 repair adapts pinned OTP29.1.1 big.c term_to_Uint32 (ETERM8 nonnegative native small with32-bit cast), erl_term.h small bounds, beam_common.c BIF formatter metadata, and erl_process.c/erl_init.c halt timer ordering into owned C# semantics. Reuse is source-guided adaptation, with existing OTP notices retained and no new dependency. The64-bit native small bound is2^59-1; native physical timer/run-queue races and BEAM crash-dump format remain explicit differences. Failed original24 evidence is immutable; corrected28 contracts require a fresh original run. Default Core remains484.


Part249 source-only default halt registration candidate: reuse the already adapted pinned OTP29.1.1 halt wrapper/BIF protocol through actual existing C# logical-VM/subprocess behavior. No new dependency/source adaptation is introduced. Planned default registration487 requires genuine repaired28 native proof and full exact-head gates; failed24724 remains immutable. Three typed owned-child MFA tests are distinct from ordinary returned-Term contracts; physical dump format equality remains unsupported.



Host prepared BEAM publication reuses existing C# ExternalTermFormat, immutable terms, native-significant-chunk BeamChecksumReader and ModuleRegistry image leases/rollback under its gate. IncrementalHash is actual .NET BCL MD5 for the native ordered input, not a whole-file fingerprint. Whole-batch preflight precedes registry mutation and purge-state changes are excluded. No production Erlang/BEAM dependency or extra package. On-load/native records/lambda resources and Erlang magic-reference wire restoration remain unsupported.


Prepared metadata first-term parsing reuses actual ExternalTermFormat.DecodeOne and immutable terms, with no extra native dependency. Used/trailing byte provenance stays distinct from native MD5 and whole-file source provenance. Existing descriptor default-version policy remains unchanged. Non-BIF function table order is preserved; native global export-index history requires separate real observations.

On-load HOST candidate remains pure managed code with existing BCL/runtime facilities; actual callback execution, registry tickets and Y locals do not add a package or Erlang NIF ABI. Source-only draft, old prepared/reader/oracle evidence retained; no default export or native reference capability claim.



Owned reference resource foundation is source-guided adaptation of pinned OTP29.1.1 external.c3644/4845-4854, erl_bif_unique.c198-291/295 onward and bif.c4792-4798 live magic-reference serialization/text lookup, with beam_bif_load.c loader-resource validation guiding the typed prepared payload. It introduces no native dependency, source banners or loading MFAs. Per-runtime weak lookup/live strong terms and typed leases are real managed ownership; exact3word/local creation0, physical native destructor/ABI, broader reference encodings and whole loading semantics remain explicit gaps. Source-only unbuilt foundation; existing notices retained.

## Native loader contrast exporter source proposal (2026-10-14)

Standalone tools/Compiler/Erlang.LoaderContrasts adapts control-flow guidance from pinned OTP-29.1.1 beam_bif_load.c (Ericsson AB1999-2026), beam_load.c (Ericsson AB1996-2026), external.c (Ericsson AB1996-2026), erl_bif_unique.h (Ericsson AB2014-2025), erlang.erl and code_server.erl (Ericsson AB1998-2026), under Apache-2.0. Original notices and pinned source provenance are consolidated here; no source banners or private license are copied. Ten independent source-declared loader contrasts (eleven disposable VMs) are unobserved until a future authorized original workflow. No runtime, registered MFA, corpus, exclusion or physical compatibility promotion is made.

Part265: inspect pinned sys_core_fold.erl simplify_apply/get_fixed_args and genuine257 direct-vs260 generic call disassembly before routing a literal loader target. Reuse existing compiler AST, argument evaluator, module dispatch and loader callback/code-lease implementation; no new package or native production dependency. Named syntax arities preserve distinct argument counts/indexes. This narrow route does not port general constant propagation or no_auto_import policy and does not establish full native stack parity. Existing C#/.NET licensing and notices remain unchanged.

Part266: reuse existing ErlangIoData flattening and BeamZlibMemberBoundary RFC1951 scanner, extracting its unchanged lexical DEFLATE body behind the unchanged RFC1950 header/adler contract. Inspect pinned erlang.erl prepare_loading/load_module and zlib.erl gunzip/reset with zlib_nif inflateEnd EOS/queue validation. Reuse BCL GZipStream for actual gzip CRC/ISIZE/FHCRC validation after strict physical-member preflight. Actual valid/invalid checksum and optional-header controls pass; no package or external production dependency, license/banner change or native allocation/performance claim. New semantic gzip header and resource-name constants retain distinct roles; value expansion matches previous passed tokens. Broader local boundaries are separate from the sixteen original observations.

Part267: reuse existing ProcessRuntime, ProcessContext cancellation/completion, system mailbox delivery and immutable BitString snapshots for an explicit HOST-only distribution queue. Inspect pinned dist.c controller/get_size/notification and gen_tcp_dist example before designing ownership; the unexecuted two-node probe is not evidence. Use BCL locked Queue/Dictionary and RunContinuationsAsynchronously-aware completion retirement; no actor framework, native production dependency or package addition. A separate bounded static protocol Atom reuses the genuine dist_data meaning and preserves source-domain ownership; 64 actual notifications share its object. Resource kinds, wire codec/authentication, node migration and atomic runtime ownership remain prerequisites. Existing licensing/notices unchanged.

## Part283 original TT8 tooling reuse (2026-10-15)

Reuse the eight unchanged published signal collector process-capture helpers as compile-time C# source links, with exact source/assembly bindings. Use BCL process, hashing and JSON facilities; no new package or production BEAM dependency. Inspect pinned OTP29.1.1 dist.c and seq_trace token delivery; preserve the original eight-scenario probe and plan. Existing third-party notices remain; no source banners, private license publication or public NuGet upload. Capture structural completion separately from native semantic/LP64/optimized-build attestation.

Part284 (2026-10-15): source-guided dist.c SEND_SENDER22/23; reuse existing C# ETF/admission/mailbox/helper primitives, no package/native production dependency. Preserve pinned source provenance and existing notices; public license remains undecided/private file excluded. Actual Werror cleanup correction changes ignored catch syntax only; no original outcome normalization.

Part285 (2026-10-15): adapt pinned dist.c/erl_proc_sig_queue incoming payload exit order using existing C# ETF/mailbox/epoch primitives plus BCL AsyncLocal/TCS. Actual source eligibility and deferred constructor work replace eager parsing; no external dependency or production BEAM. HOST constructor nested foreign-owner wait cycle is an explicit private boundary. Native resource accounting/outbound protocols remain incomplete; existing notices/private license policy unchanged.

Part286 (2026-10-15): standalone original payload11 collector reuses eight byte-exact existing BCL process-capture helpers and pinned OTP development compiler; production runtime unchanged, no new package or production BEAM. Canonical trapped trace contracts reuse public nonmutating info queries and native284 observations. No source license banners/private license publication.

Part287 (2026-10-15): deferred incoming monitor28 reuses actual285 ordered owner drain/epoch machinery; independent original monitor3 collector reuses exact BCL capture helpers and pinned OTP development compiler, no new package or production BEAM. Live watcher reason decode precedes monitor-reference lookup per pinned sources; physical/native results remain separate. No source license banners/private license publication.

Part288 (2026-10-15): lazy capacity observer reuses BCL TaskCompletionSource under the existing queue gate; no new dependency, queue budget or production BEAM. Native payload14 and CI287 evidence independently archived; original286 raw-hash refusal remains separate. Async all-writer admission/NIF proposals remain source-only. No source license banner/private license publication.

Part289 (2026-10-15): register existing managed input adapter and preserve target exception frames across apply dispatch; no added dependency/production BEAM/source license banner/private license publication. All-writer async pressure and real NIF ABI remain separate unfinished prerequisites.

Part290: standalone trusted fixture host uses existing runtime and BCL NativeMemory/NativeLibrary; no new dependency, generic NIF registration, license banner, public package release or LICENSE.local.txt publication. Pinned OTP headers and attribution remain consolidated.

Part294: standalone C# pressure observer reuses13 existing source files and BCL; no new NuGet dependency. Erlang original-VM test input and workflow Python build-provenance fragment are test-infrastructure exceptions, not production runtime implementations. No solution/public package/license-local publication.

## Part302 — original-only observation tooling reuse

Reuse the existing repository-owned process_capture.execute implementation (exact collector/function provenance retained), published SHA-bound original13 receipt helpers and metadata decoder baseline. The passive diagnostic decoder extension keeps an explicit diff/provenance, strict term/byte/depth budgets and raw fun spans; it never evaluates Erlang terms. Python standard-library orchestration, original Erlang fixtures and the passive reviewer are test/oracle infrastructure allowed by work.md section2.1, not a new production-language or package dependency. No external actor/ETF implementation, package or native ABI dependency is imported. Reviewed original source/license evidence remains in the pinned OTP checkout/register and the byte-preserved part302 source-proposal manifests; no file banners or LICENSE.local.txt are published. Bounded local35 decoder/report controls validate this reuse only; the new nine original observations and any SDK comparison remain unproved.

Part304: reuse the existing passive Python ETF decoder, receipt/process helper and byte-preserved original302 archive. Python remains test/oracle infrastructure under work.md2.1, not a production dependency. The schema-only function-stack correction is source-guided by pinned erlang.erl stacktrace(), validated by16 malformed/valid controls and independent same-raw9 review; no third-party parser/runtime code or new package is imported. Existing source/license records remain referenced, with no source banners or LICENSE.local.txt publication.

## Part357 runtime and native adapters

Reuse existing BCL/compiler projects; add no package. Pinned OTP contracts and CLR adaptation boundaries are recorded in [part357 source attribution](validation/part-357/source-attribution.md). Keep existing packaged notices byte-exact to the canonical local package inputs; no source license headers or LICENSE.local.txt are added.

## Part359 fixed Windows callbacks and original-driven monitor semantics

Reuse existing BCL/guest ownership/compiler projects without another package. [Source and adaptation record](validation/part-359/source-attribution.md) records pinned OTP contracts, LLP64 limits and selected native scope. Leave six canonical package resources exact, source headers absent and LICENSE.local.txt unpublished.

## Part360 text, binary and LP64 native adapters

Reuse existing BCL and guest ownership/compiler projects without a new dependency. [Source and adaptation record](validation/part-360/source-attribution.md) distinguishes managed Linux support, Windows owned native acquisition and pending original comparison. Preserve six canonical package resources and leave LICENSE.local.txt unpublished.

## Part364 — source-directed generated frames and private observers

Review candidate .NET facilities before this component: retain the existing C# compiler/interpreter and ProcessContext frame scopes, immutable term/function identity model, BCL Stack/Dictionary/List and TaskCompletionSource, and repository-owned bounded process/capture/ETF tools. No third-party actor/BEAM/ETF implementation is imported and no package is added. The development oracle is the unchanged OTP-29.1.1 source/BEAM build; Python and Erlang fixtures remain test infrastructure. Compiler lowering follows pinned v3_core/sys_core_fold/beam_ssa_type behavior only where a conservative proof exists; no fixture-specific stack rewriting is accepted. Actual local callback code fingerprints and initialization PIDs belong to their respective runtime and are observed independently. Existing source/license records and notices are preserved; no file banners or LICENSE.local.txt publication. Private implementation/source-directed reviews and exact observation evidence remain distinct from integration/full-contract acceptance.


Part365 — Integrate the existing source-directed proplists family and generic frame/continuation corrections. Reuse BCL collections, current term comparison/exact key semantics, process reductions, source compiler and established original-only GitHubCI tools. No new external dependency, production BEAM engine, public diagnostics or generated replacement is introduced. The prior unchanged-Erlang reuse gate and its unsupported moduledoc observation remain in the family planning document; this integration retains the reviewed C# adaptation. Preserve third-party notices and keep the local owner-license draft uncommitted.

## Part368 — Complete queue exports

Retain the part367 immutable {Rear,Front} representation. System.Collections.Generic.Queue and ImmutableQueue do not expose exact native tuple shapes, clause-specific improper-list behavior, end aliases or helper/callback frames. LINQ filtering/folding does not preserve OTP callback evaluation order, numeric-versus-exact equality or errors after a lazy branch. Port the pinned algorithms into cooperative C# operations, reusing current term/function/continuation infrastructure and native allocation-path reverse snapshots. Existing original-only GitHub CI tooling remains development test infrastructure; no new package or production BEAM dependency. Preserve all third-party notices and the uncommitted owner-license draft.

The independent original comparison also requires a conservative existing-compiler correction: pinned sys_core_fold.erl simplify_apply1010–1026 folds known apply/3 argument lists to ordinary calls. Reuse Expr.Call evaluation and its existing source/tail/loader handling for literal module/function plus a syntactically proper list; preserve SourceLine and left-to-right argument effects. Do not introduce fixture-aware stack filtering or a second dispatch engine. Runtime apply/2 wrong-arity errors use the existing actual source-frame capture and exact FunctionTerm/argument values, following pinned beam_common.c1667–1674; proper-list validation still precedes the arity check. These dependencies require prior-contract and full final-source regression checks.

Part370 — Reuse the current compiler tail-transfer loop, ProcessContext source frames, immutable terms and bounded oracle capture. Pinned beam_common.c apply/save-trace and emu/instrs.tab i_apply_last validate apply/3 before discarding its caller; error/1,2,3, exit/1 and throw/1 deliberately retain that source continuation. Implement a conservative resolved-tail transfer for fully valid dynamic apply targets, retaining current dispatch for invalid argument lists and exception BIFs. No framework substitution, third-party package or production BEAM engine. Preserve exact-vs-numeric FUN identity and existing explicit-stack comparisons.


## Part449 — incoming distribution/restart validation

Reuse BCL TcpListener/TcpClient, cryptographic RNG/MD5/fixed-time comparison for the documented distribution cookie protocol, bounded existing process/capture helpers, current ETF/immutable reference model and authenticated native driver package. Existing original Erlang/BEAM libraries remain unchanged. No external dependency or production handshake backend is imported: the new accepting socket/EPMD adapter is explicit evidence infrastructure exercising actual runtime queues. Read exact pinned dist_util/erl_epmd/net_kernel and native reference/DDLL routines; use assigned EPMD creation and actual original process restart. Preserve third-party notices and the uncommitted owner-license draft. Do not equate this scoped fresh incoming handshake with standard managed net_kernel boot or all status/race/TLS profiles.


## Part450 — pending collision, alive and owned fatal peer evidence

Reuse the existing BCL/ETF/native adapters and the repository-owned Halt437 Toolhelp process-entry/PInvoke layout for a test-only owned-family snapshot. Retain handles/start times before Process.Kill(entireProcessTree:true), then join every captured process; actual Python creator independently verifies the designated nonzero exit. This is not a Windows Job or future-child containment claim. No package, production Erlang engine or C# net_kernel replacement is added. Actual original net_kernel chooses both lexical pending branches and drives alive/wait_pending; the explicit host adapter validates statuses and uses existing production controller/queue primitives. Preserve original Erlang libraries, third-party notices and uncommitted owner-license draft.


## Part451 — original discovery and duplicate candidate evidence

Part451 scoped local acceptance: genuine check_pending discovery takeover in both lexical orders and already_pending silent refusal pass424/424 observations (376paired+48aux;368whole typed/raw+56own-reference protocols). Eight actual checker PIDs exit remarked and original connect waiters return true;24 actual kernel reply-trace groups verify ok_pending/up_pending/already_pending and recipients. Sixteen extra candidates close with zero status bytes, preserving full original up_pending rows/first pending owner and whole managed live snapshots; first false and valid true continuations retain real data/DDLL behavior.24 authenticated channels settle;8 designated fatal peer exits/8 captured family handles,16 normal oracle/replacement exits and2 private EPMDs settle. Final RuntimeA261E976/package1FE86D4E passes590/590 affected,retained36/native8,boot79/cleanup and one new concurrent adoption/queued-delivery group. No production algorithm/source-guard change:1621/default708/full118,API/full deltas0/0,catalog8827. Part450 mergeddf3cccb1; merge CI39960005038 green8826/packages. Original-only configured discovery barrier and explicit evidence adapter are not full managed net_kernel boot or default-DNS proof. Evidence:docs/validation/part-451/ddll-check-pending-and-already-pending. LICENSE.local.txt excluded.

Discovery is an explicit original-only kernel epmd_module callback barrier after normal boot; all unheld lookups delegate to erl_epmd. The actual kernel owns sys_dist/checker/acceptors; no direct state insertion or new public CheckPending enum. first alive candidate/old channel survive extra zero-byte EOF/reset and proceed false or valid true. Existing raw monitor/ref/frame/native cleanup is retained. The source/test/dependency/scheduler future plan remains unchanged and unimplemented by this slice.


## Part452 — late discovery, old timers and deferred adoption

Part452 scoped acceptance: 24/24 delayed-discovery/timer/owner scenarios across depths0/1/2/8 and both lexical orders;1272 observations=1128 paired+144 auxiliary,1104 whole typed/raw+168 own-reference protocols. Sixteen real queued late discovery success/error results and8 naturally fired old-checker timers after actual alive handoff preserve the new owner and actual data.72 authenticated channels,48 already_pending refusals,24 expected fatal old peers,48 normal oracle/replacement VMs,32 captured killed-family handles and5 normal private EPMDs settle. Accepted matrix is a five-batch composite; one readiness sharing failure is preserved and replaced by a complete fresh scenario. Runtime18AE9106/package6B4CE923 unchanged by final test guards. Affected591 passed before two stronger non-vacuity assertions; retain590 unchanged cases plus final strengthened case1/1. Native8/retained36 and boot79/cleanup pass. Exact452 full CI/packages tracked in PR, catalog8828. Default708/full118/source1621 unchanged, API/full deltas0/0. Parent451 PR12 remains open at green d4430b63,CI39963573865 passes8827/packages. Original-only configured discovery/scheduling and explicit managed queue adapter are not full managed net_kernel boot or default setup-time proof. Evidence:docs/validation/part-452/ddll-late-discovery-and-owner-races. LICENSE.local.txt excluded.

Actual original accept_pending precedes genuine setup_check success/error in the observed suspended-kernel mailbox; received messages retain exact checker/TimerRef/Res. The old send_after timer fires naturally after a real owner/controller/connection replacement; no synthetic kernel messages or direct sys_dist writes. Original-only instrumentation and explicit managed adapters remain separate. No production algorithm change was needed. Future source/test/dependency/scheduler architecture queue is unchanged.


## Part453 — original Unicode traps and named boot

Part453: Parts451/452 merged into main b161ea9b; exact merge CI39978960949 passes8828/8828 and both packages. Thirteen merged branches archived/verified and deleted locally/remotely; main and active ordsets worktree branch preserved. Original Unicode re ucompile/urun dispatch closes the observed named-kernel prerequisite:210 full observations,162 source-raw rows plus48 authenticated own-resource bijections. Four actual mid-conversion cancellation/owner-close profiles and substitute-binding refusals pass. Bootstrap filesystem recognition now retains exact current original-image canonical primitives. Original standard -sname boot with dist_listen=false/no_epmd passes144 full terms/stacks:138 strict source-raw rows and6 state-map-order-only rows; both whole-file strict byte mismatches remain explicit. Original repeat verifies all6427 provider files before/after. No TCP listener/EPMD/full net_kernel compatibility claim. Catalog8833 (+5 groups), default708/full118 unchanged, source guards1623 (+2); API/full deltas0/0. Final affected/native/boot gates and exact publication-head CI are recorded separately. LICENSE.local.txt excluded.

Read pinned erl_bif_re.c: Unicode compile traps every non-bitstring pattern to original ucompile/2; compiled-Unicode run traps every non-bitstring subject to urun/3. Keep conversion/error construction in original re.erl/unicode.erl; refuse missing or non-BEAM wrapper owners. Original erts_internal71 plus original erts_code_purger are early dependencies; reuse existing internal-port/atomics/ETS inspection providers. Do not equate source ownership with native body identity: filesystem admission checks current image, exact captured primitive and exported wrapper. Preserve initial registration behavior and refusal of unrelated stand-ins. Unchanged original inet_drv.c and registry driver remain candidates for subsequent real transport implementation; no handwritten pure net_kernel replacement. Existing architecture/scheduler queue is unchanged.


## Part454 — native raw messages and actual-sender order

Part454 scoped acceptance: genuine native raw port bang/send/nosuspend routes actual caller separately from envelope From; shared sender-dependency scheduler covers command/control/call/close/info/exit. Registered-name pre-admission retry resolves the original name again; info is captured inside its queue entry; one incremental drain fence replaces per-admission aggregate construction. Original65 raw protocol profiles plus15 actual busy_port-monitored alias races compare entire outcomes/stacks under explicit5/6 role bijections, with physical cleanup. Unchanged original registry driver and win32reg read-only6 compare whole typed/raw. Original BEAM tuple_size receive guards including f0/no-fail run16 values in one permanent group. Final runtime55D918E9; catalog8834 (+1), default708/full118 unchanged, guards1627 (+4), API/full deltas0/0. Final affected/native/boot receipts are separate. Full native TCP/UDP child ports, listener/EPMD/original net_kernel peer startup, admitted WAIT_BUSY after selector races and general binary-context receive/try remain open. LICENSE.local.txt excluded.

The private driver_create_port extension must adopt supplied driver data without Start, retain exact creator image/entry/DDLL ownership, reserve/adopt/rollback real parent port identities and reciprocal owner links, and fence child callbacks/stop until creator initialization returns. Public WinDyn slots remain unchanged. No fake internal-PID tag arithmetic, missing-service nominal success or handwritten pure net_kernel replacement is admitted.

## Part472 — reuse original network application libraries

Reuse unchanged pinned OTP29.1.1 inets9.8,ftp1.2.6,tftp1.3,eldap1.3.1 sources and official BEAM images through the existing .NET interpreter. No external managed network/LDAP rewrite is introduced. Compare actual instructions/imports first, declare dbg and compose original calendar/io_lib/io_lib_format/inet_parse dependencies explicitly. Preserve Apache notices in the original HTTP/FTP/TFTP inputs and the complete MIT notice in eldap.erl; retain generated ELDAPv3.hrl release identity and the original ASN.1 schema. Existing runtime/native boundaries remain unchanged; finite parser/codec/helper equality does not certify live services, transfers or authentication.

## Part473 — original Diameter/SNMP and support assets

Reuse unchanged pinned OTP29.1.1 Diameter2.7.2/SNMP5.20.5 source/image identities through the existing .NET interpreter, retaining original Apache notices and package licenses. No managed protocol rewrite or native-provider placeholder is introduced. Preserve all137 images, including eight Diameter implementation images outside its application descriptor, six Diameter dictionaries, MIB sources/compiled data and launcher sources. Hash-bind release sources and ten relocated SNMP compiler inputs against pinned Git, identifying generated outputs separately. Original inet/inet_parse and stdlib dependencies close portable address/type paths. Keep PCRE-backed original re and raw Counter64 ASN.1 BER obligations explicit:18 reference-only profiles are not managed acceptance. Prepared TLV checks do not certify raw BER. Support readers never run launchers or install priv paths.

## Part474 — original Megaco images

Reuse all original Megaco4.9.2 images and source inputs unchanged, executing selected original timer/configuration/termination-ID paths through the shared .NET interpreter. Compose original lists explicitly, preserve upstream source notices and license, and distinguish16 generated release files. No native scanner/BER substitute, handwritten protocol implementation, backend fallback or automatic application startup is introduced. Full gateway/controller services, transport and native providers remain separate obligations.

## Part475 — original Common Test/Dialyzer and real bootstrap dependencies

Keep all original pure algorithms unchanged. Include both property-extension images outside Common Test ebin, original source/support bytes and notices. Compose original formatter, preprocessor/scanner/features, Core/set helpers and a real minimal original init/file_server startup with explicit existing native ETS/persistent-term/bootstrap-filesystem providers. Do not mock init arguments, seed private feature state or normalize error stacks. Cold consumer disambiguates its authored module-list constants from imported types. Whole-app import audit still names debugger i/dbg_iserver; full runner/analyzer/PLT/distributed/GUI closure remains separate. Inventory43 doc/example images separately from primary application packaging.

## Part476 — original OS monitoring/ODBC libraries

Reuse unchanged pinned original os_mon and odbc rather than translating their pure parameters,df parser or callbacks into C#. Preserve original C sources as source data and both package licenses;explicitly exclude producer nteventlog/win32sysinfo executables. Reuse existing genuine io:printable_range native binding through the original io image;no hand-written pure fallback or application startup. No external .NET monitoring/database dependency is introduced for image packaging. Live collection,drivers,connection lifecycle and full applications need separate acceptance. Keep complete identity-bearing error arguments and anonymous tail-apply discrepancy visible;do not call a reduced direct-MFA corpus full module compatibility.

## Part477 — dynamic apply is native VM control transfer

Follow pinned OTP emu/ops.tab,instrs.tab and beam_common.c apply/fixed_apply/apply_bif_error_adjustment. Reuse current code-image,canonical no-return,async-context and owner-lease infrastructure. Do not add an actor library or translate pure OTP algorithms. Unwrap only actual canonical apply registrations;defer caller transfer until real argument validation,retain special no-return and source-load-NIF behavior,and preserve selected host bindings. Bind native function-apply error metadata to the original preloaded erlang source/image. Compare entire observations rather than stripping caller/comprehension frames.

## Part478 — remaining original GUI/tool libraries

Reuse unchanged pinned debugger, et, observer, reltool and wx source/images under their preserved upstream notices and existing OTP package license. Reuse the public library facade and explicit selection infrastructure. No new .NET GUI dependency or handwritten pure-module alternative is introduced. Original pixmap/header/source support stays data. Exclude producer wx DLLs and PDBs; they do not establish a portable native wx provider. Compare finite pure class/helper and process-dictionary behavior with whole original values and stacks. Live GUI, debugger, tracing and release-building application acceptance remains separate.

## Part479 — non-GC floating stores

Reuse pinned OTP emu/float_instrs.tab:fstore and the existing initialized-FP/destination/frame ownership checks. fstore performs PUT_DOUBLE and heap-pointer advancement using reserved space;it does not invoke GC. Keep actual GC root checks,arithmetic exception edges and handler guards unchanged. Execute original reltool_fgraph instead of translating force layout into C#. Preserve original header/notices;existing math native primitives and original lists/math wrappers remain explicit. No new external dependency or native GUI provider is introduced.

## Part480 closed receive-loop dependency policy

Do not translate original debugger loops into C#. Extend only the closed-wait lexical proof for already validated make_fun3,select_tuple_arity,update_record and put_tuple2. Existing typed validation remains authoritative;ordinary labels remain function-local,local tail targets are followed,unknown tails/returning arms/handlers still refuse,and a real wait remains required. Reuse existing public Debugger/Stdlib readers and cold consumer;no new external package or native GUI driver is introduced.

## Part481 original binary context and finite record proof

Reuse pinned beam_validator.erl match-context and typed-register semantics. Expand only transparent origin transport and conservative no-return CFG continuations;do not port original SSL/Parsetools algorithms. Nil/atom/literal writes remove their target origin and cannot authenticate contexts;duplicate active argument uses remain ordinary-only. Newly proven no-return swap helpers route through existing typed validation. Reject the broad swap-validation experiment that refused previous original modules. No new dependency/native TLS provider or compatibility promotion.

## Part482 total comparison BIF dependency policy

Reuse the existing BeamInfallibleBifContract and ErlangOperatorValues instead of importing a second .NET comparator or rewriting original crashdump code. Pinned beam_validator skips exception state for BIFs proven cannot_fail;beam_call_types delegates totality to erl_bifs:is_safe,which explicitly lists all eight comparison operators. Canonical fixed BIF execution reuses runtime-aware equality semantics;ordinary source/import/native binding rules remain distinct. No new package,provider or native GUI dependency is added. Frame source reads,destination bounds,real GC roots and handlers remain checked. Original bytes/notices and the uncommitted local license are preserved.


## Part484 — Cooperative native receive guards

Retain the original OTP29.1.1 megaco_trans_sender algorithm. Reuse existing ErlangListLength.ReadAsync and ErlangOperatorValues.Binary with ProcessContext; no new .NET actor/collection dependency. The synchronous match-spec walker cannot preserve cooperative guard execution. Pinned original i_length/length trap and receive save-pointer sources plus a real priority trace require preserving an already executing guard result across priority insertion. Keep the old callback protocol and scope host-unlink revalidation separately. Source audit: [Part484](validation/part-484/cooperative-receive-length/source-review.json). No new dependency/license selection; LICENSE.local.txt remains excluded.

## Part558 — compound comparison contracts for ordsets

Continue the existing C# alternative using Erlang.Terms and the repository ETF codec, with no added package. Inspect pinned OTP29.1.1 utils.c compound comparison, flat-map numeric/exact phases and HAMT minimum-key comparison before production changes. A fresh original matrix of unloaded local functions and maps across the32-entry threshold reproduces wrong C# map ordering; .NET canonical dictionary storage is not the arithmetic comparison view. Preserve exact map identity and hashing while correcting the comparison dependency, and retain separate runtime HAMT-layout acceptance. The independent term comparison tool references only the existing Terms/Serialization projects while shared runtime files are in an unrelated merge conflict. This does not establish post-merge runtime acceptance.

## Part557 — ordsets C# verification and native reverse source frames

Retain the existing handwritten C# alternative and pinned OTP29.1.1 original Erlang/BEAM alternative. Inspect `lib/stdlib/src/ordsets.erl` and `lib/stdlib/src/lists.erl` at the pinned tag; preserve Apache-2.0 notices and unchanged original assets. The installed .NET `SortedSet<T>`/`HashSet<T>` APIs do not reproduce the source merge's malformed-list error paths, numeric representative selection, helper source PCs, or callback protocol, so no replacement collection dependency is introduced. Reuse the existing typed source trampoline, native-binding identity check, source-frame scopes, actor ownership and ETF codec. The production change retains the native reverse caller PC; it does not translate new OTP algorithms or alter ordering/merge results. The new test fixture and Python subprocess driver use existing repository and standard-library facilities only. Whole-domain comparator/helper closure remains pending after finite exact oracle equality; see [ordsets compatibility](ORDSETS_COMPATIBILITY.md).

## Part520 — Complete math registration and backend choice

The current user explicitly requests a managed math alternative while preserving original Erlang selection. Reuse existing MathNative (System.Math and truncating remainder), Integer.TryToDouble, Erlang error bindings, and MathHostSpecialFunctions (system CRT/libm erf/erfc). No new NuGet dependency or approximation implementation is introduced. Candidate System.Math is the installed .NET10 standard library (dotnet/runtime, MIT); this part registers existing delegates, without copying third-party implementation text. Pinned OTP29.1.1 lib/stdlib/src/math.erl and erts/emulator/beam/erl_math.c (Apache-2.0) establish the26 declarations,24 native stubs, two literal constants, argument conversion order and nonfinite-result errors. Original assets/notices remain unchanged. Fresh official Windows OTP oracle output matches retained files byte for byte. Finite same-platform evidence does not prove all floating-point inputs or other CRT/libm implementations; no100% promotion is made.

Source consultation: .NET10 Math internal-call declarations and CoreCLR native wrappers were also inspected at https://github.com/dotnet/runtime/blob/v10.0.0/src/coreclr/System.Private.CoreLib/src/System/Math.CoreCLR.cs and https://github.com/dotnet/runtime/blob/v10.0.0/src/coreclr/classlibnative/float/floatdouble.cpp . They forward mathematical operations to the host functions and contain platform/compiler-specific rounding safeguards. These versioned upstream sources support the reuse decision; they do not certify the installed JIT/CRT or replace actual cross-platform oracle comparisons.

## Math compatibility — 2026-11-03

The expanded genuine OTP29.1.1 Windows corpus exposed that System.Math.Log2 and the pinned official OTP build are different algorithms. Follow erl_math.c's !HAVE_LOG2 expression (log(x) / 0.6931471805599453) on Windows and retain the direct log2 path on Unix. Reuse existing System.Math/CRT/libm primitives, Integer.TryToDouble, native error bindings and explicit library selection; no new production dependency or copied numerical algorithm is introduced. Original math.erl and math.beam remain unchanged with existing Apache-2.0 notices. The versioned dotnet/runtime host wrappers were consulted under MIT; glibc asin/underflow source was read for audit only and no LGPL code was copied. Physical VM layout, resource ceilings and timing remain separate from the26 mathematical MFA contracts. Source/provenance, old-runtime2785 RED and both new502772-case GREEN comparisons are recorded in validation/math-compatibility-20261103/. Cross-platform/final-publication receipts remain required before universal promotion.

## Part560 — ordsets shared comparison and physical map preservation

Inspect pinned OTP29.1.1 `erts/emulator/beam/utils.c` (compound comparison, flat-map key/value phases, HASHMAP_PHASE1/2 and address-seeded quicksort), `erl_map.c` (single-key put, flatmap merge, collision insertion and hash-key comparison), `erl_term_hashing.c` (local-fun internal hash), and x86 JIT `instr_map.cpp` (single dynamic put calls erts_maps_put). Keep the Apache-2.0 upstream notices and original Erlang/BEAM assets unchanged. System.Collections sorted/dictionary APIs are MIT-licensed platform facilities already in use; they supply storage, not OTP physical collision or equality semantics. No new dependency is suitable or introduced. Reuse the existing immutable native map graph, runtime-owned hash retention, physical-copy plan and iterative comparison scopes. Translate the two-phase HAMT comparison protocol into C# rather than invoking OTP as a fallback. Retain canonical dictionary order for storage/ETF; arithmetic ordering and physical layout have distinct purposes. Default registration/backend choice stays unchanged.

The adversarial oracle replays the same pool/0 BEAM in both runtimes and transports only scalar expectations. Transporting pathological maps through deterministic ETF can be invalid in original OTP and would erase the physical construction contract. A separate repeated original diagnostic demonstrates address-seeded bulk ordering of distinct local fun keys whose comparison is zero. The permanent pool preserves these keys and tests deterministic incremental HAMT construction rather than asserting one address-dependent permutation. Capture and repeat verify all6427 admitted provider files before and after execution. This evidence does not close every dependent lists helper or establish cross-platform/final-head acceptance.

## Part562 - String pattern search buffer reuse

Reuse the existing System.MemoryExtensions.IndexOf and UTF-8 encoder (platform facilities already in use, MIT platform implementation), not an added search package or borrowed OTP code. Preserve pinned string.erl/unicode_util.erl and their Apache-2.0 assets. Cache private copied bytes for an ordinary immutable backing, including a readonly OrdinaryBinaryBacking, and a validated contained byte range. Copied readonly suffixes require actual byte equality. Preserve every native copy-read lease; keep other native/writable/owned-heap producers on the original reader; no new pointer, lease, ownership or friend-assembly permission. Full and initial-codepoint patterns remain separately lazy to preserve validation order. This addresses repeated whole-buffer copies without replacing Unicode boundary validation or output slicing.

## Part564 - Repeated String separator searches

Reuse the same reviewed StringBinarySearchBuffer and platform IndexOf for member separator searches. StringTrim/StringTake retain a buffer across their binary loop; StringLexemes owns one across Run, Pick and Skip. Nonmember UTF-8 decoding retains the bounded prefix reader, and pattern creation/Unicode calls stay in their original order. No new dependency, copied reference implementation, native boundary grant or licensing change is introduced. Existing readonly-backing identity/range checks, byte-proven copied suffixes and fallback reads remain the ownership contract. This closes another repeated-copy path in the existing managed alternative, without changing pinned original Erlang or promising linear whole-runtime work.


## CI evidence reuse and async diagnostic retention - 2026-11-04

Reuse Python standard-library JSON/XML/hashlib/urllib/zipfile and existing Git/dotnet APIs. No new package or copied dependency is introduced. Actual restored NuGet package bytes are fingerprinted under their existing licenses. Workflow/job conclusions and raw reports remain authoritative; conditional main reuse does not generate review approvals or change public OTP contracts. Keep pinned OTP29.1.1 unchanged.


## String local receipt560 — source-stack parity and explicit dual backend

Pinned OTP29.1.1 string.erl and lists.erl are the owning algorithm/error-location sources; the unchanged string_SUITE.erl is retained under its Apache-2.0 notice and exact upstream blob/hash. The user's explicit string-port request authorizes the manual C# alternative while preserving original Erlang/BEAM. No policy change for other pure modules is inferred. BCL String APIs and Rune classification are not substitutes for OTP chardata, graphemes, case mapping or normalization; reuse the pinned unicode/unicode_util images on .NET. Reuse the existing source-call execution frames, tail-call scopes, native lists traversal and bit-syntax UTF-8 encoder/error-info capture. Collections, BigInteger, Rune UTF-8 decoding and immutable binary slices are existing platform facilities; no production dependency is added. The oracle is development-only and production never falls back to original string or an external VM.

Compiled binary patterns are actual native resources. Compare their complete stack-containing terms only after live binary:match queries establish the admitted one-to-one resource binding; retain raw stacks and reject modified frames/bindings/queries. Expose both backends through the existing startup/manifest/MSBuild mechanism, require explicit Unicode/list dependencies and record actual identities. Retain the default native-only registration profile and distinguish it from the71 selectable exports. Whole ERTS resource/timing and unmeasured platform equivalence are outside this finite acceptance.

The complete regression also exposed imported logical flat maps with atom keys retaining a different runtime's atom-index order. Reuse canonical name-keyed pairs for exact equality only when both maps are ordinary logical flat maps with exclusively atom keys; names identify atoms across these runtime tables. Preserve native physical comparison and all other key shapes. The existing imported-copy regression and all twelve independently captured term-contract shards validate this narrow correction; a rejected broad logical-map shortcut is retained as failed evidence.

## String local receipt561 — Windows thread CPU observation under resource pressure

Inspect the existing Process.Threads-based provider and Microsoft documentation for [OpenThread](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-openthread) and [GetThreadTimes](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getthreadtimes). Query the exact Windows thread with THREAD_QUERY_LIMITED_INFORMATION and retain its real user time in100ns ticks through an owned SafeFileHandle. This removes the observed failing whole-process diagnostics enumeration without replacing measured CPU time with wall time or swallowing OutOfMemory. No third-party code/package is copied or introduced; use the existing OS/BCL facilities. Keep the Unix provider and nested ownership accounting. The preceding fatal Roslyn stack overflow is not assumed to have the same cause; its exact interrupted fixture first passes unchanged in a fresh process. Preserve that distinction in evidence.

## String local receipt562 — All71 source contracts

Review all119 public clauses of pinned `lib/stdlib/src/string.erl`, its reached
helpers and native `erts/emulator/beam/bif.c` float parser plus Windows
`erts/emulator/sys/win32/sys_float.c`. Preserve the existing Apache-2.0 source,
notices and original images. Continue the user-requested C# alternative beside
original Erlang; no broader pure-module port policy change is inferred.
Existing BCL string/search/set APIs cannot reproduce the observed lazy malformed
chardata behavior, native compiled-pattern identity, list-membership failures or
source helper frames. Reuse actual selected `binary:compile_pattern`,
`binary:match`, `lists:member`, pinned Unicode modules, the existing ETF function
factory and source continuations. Keep Rune only for bounded UTF8 scalar decode
and BigInteger for exact integer arithmetic. No package or alternate Unicode,
normalization, number-parser or collection dependency is introduced.

The real 4096-digit timeout justifies removing repeated prefix traversals rather
than increasing a worker budget. Source-level dispatch must retain conversion
error tuples, original separator-list shape and `cp_prefix` continuation equality.
The independent oracle generators and per-API summary use existing Erlang,
PowerShell and Python standard libraries only. Finite same-platform comparisons
do not certify all IEEE conversions, other operating systems or physical ERTS
resource ceilings. See the [retained string integration and local-receipt archive](validation/string-otp-merge-20261104/README.md).

### Part574: reuse existing final poll implementation and original fixtures

Reuse the repository-owned3da2 Linux poll runtime and existing descriptor oracle fixtures. Preserve pinned OTP29.1.1 and notices. No third-party library, license selection, source-language library rewrite or external publication is added. Historical54/54 remains old-source evidence; fresh integrated CI is required.

## Unicode C# alternative — 2026-11-04

Audit pinned OTP-29.1.1 lib/stdlib/src/unicode.erl and the existing UnicodeNative/UnicodeNativeTraversal BIFs. System.Text.Encoding and String.Normalize use platform Unicode data and replacement/error contracts that differ from OTP; do not use them as library implementations. Reuse Rune solely for strict bounded scalar decoding/encoding and BinaryPrimitives for endian words (existing .NET BCL, MIT). Port ml_map and cbv behavior directly from the Apache-2.0 OTP source, preserving notices. Reuse the explicitly selected pinned unicode_util module for normalization and classification, matching the established string dependency boundary. No new package or Unicode database. Retain original Erlang/BEAM without mutation and require explicit dependencies for the new managed selection. This user-requested module port does not change the policy for other pure OTP modules.

## Part580 — file alternatives and semantic literal ownership — 2026-11-04

The user's explicit file-port request authorizes this managed alternative beside pinned OTP29.1.1 file.erl/file.beam (Ericsson, Apache-2.0); original assets remain unchanged. Inspect file.erl, file/file_int headers and existing runtime filename/prim_file providers. BCL File/Directory/FileStream do not reproduce process I/O, descriptor routing or the distributed file server, so reuse selected OTP dependencies and runtime primitives. BigInteger and BinaryPrimitives supply unbounded length arithmetic and big-endian words; no new package. Semantic constants are grouped by actual protocol/layout/source/configuration ownership, without merging equal text from different contracts. Erlang oracle fixtures remain independent literal inputs. Existing missing filesystem NIF/driver/resource support stays an explicit failing gate; finite focus checks do not certify universal compatibility.


## code C# backend publication — 2026-11-04

Inspect pinned OTP29.1.1 code.erl, code_server.erl and eep48.hrl alongside the existing native loader/purger. Retain original code_server and explicit helpers rather than substituting CLR assembly loading or filesystem state. Reuse existing runtime primitives; no package. Preserve Apache-2.0 notices and original assets. Name public API, server protocol, dependency calls, source positions, AST/monitor layouts and EEP48 fields separately; do not merge equal text with different roles. The C# string/number catalogs are scoped to their semantic owners, and existing FunctionCodeLayout supplies the closure digest width. Seven native coverage/debug signatures keep the existing non-BEAMASM profile. The user authorizes this module port and PR; universal OTP acceptance and full regression are not inferred from the focused corpus.
## gen_statem C# alternative and semantic constants — 2026-11-04

Inspect the pinned Apache-2.0 OTP-29.1.1 `lib/stdlib/src/gen_statem.erl` and its
existing original BEAM, plus the repository's explicit library selection,
source continuations, mailbox/timer/alias and gen/sys/proc_lib implementations.
Existing .NET BCL Queue/Dictionary/Task/CancellationToken services (MIT .NET
runtime, existing license texts) provide storage and async mechanics; none
implements OTP action ordering, postponed events, sys records, source frames or
timeout semantics. Reuse these services and original helper modules rather than
introducing a second scheduler or an external state-machine package. Implement
the user-requested module contract directly from pinned OTP and preserve its
notices. No package, license selection or external runtime dependency is added.

Keep semantic catalogs in the owning product or validation domain. SDK Roslyn
layout tooling already exists and is reused on this delivery package only.
PowerShell/Python standard libraries capture/admit the original OTP corpus; no
mock production MFA substitutes are introduced. The BEAM badfun frame fix is a
shared runtime correction required by this module's exact-stack comparison.
See [decision0007](decisions/0007-gen-statem-alternatives.md) and
[gen_statem publication](validation/gen-statem-port-20261104/README.md) for acceptance scope and remaining gates.

## gen_statem sys continuation repair — 2026-11-04

Reuse the existing owned-control-transfer protocol and BCL AsyncLocal/Exception;
no library or scheduler package. Preserve the original proc_lib error handler
and pinned source frames by keeping the trampoline inside the module, rather
than introducing a new process-root transfer. The permanent actual-continuation
probe distinguishes managed machine retention from opaque native-fun allocator
pinning. Original OTP helpers and source/BEAM remain unchanged. See Part587.


Timer PR113: the user explicitly requested a full C# timer port with retained Erlang/BEAM and selectable implementation. This is the overriding authorization for this module; the general pure-OTP policy remains. See [timer backend and review evidence](timer-backends.md).


## Part591 — DETS backend and connected native dependencies

Inspect pinned OTP29.1.1/ad05823719d77c8faee87348ea39513d4e2f99c5 dets/dets_v9/dets_utils/dets_server/dets_sup, prim_file/prim_buffer and ram_file_drv sources. The user explicitly authorizes this C# alternative. Retain Apache-2.0 notices and all original sources/BEAM. BCL FileStream/MemoryStream and BinaryPrimitives implement host I/O and wire access; canonical phash/phash2 and match specs remain shared runtime primitives. No new package or private persistence format. Keep original dets_server/dets_sup as common registry/supervisor dependencies on .NET. The C# dispatcher/worker/file engine never falls back to original dets/dets_v9/dets_utils; production requires no external ERTS.

Extend the existing declared-NIF owner reservation and weak typed resources for prim_file storage and all9 prim_buffer primitives. Implement the actual ram_file_drv command/response protocol through RuntimePorts, preserving owner links/monitors/cleanup; preserve main's descriptor-polling path for ordinary ports. No Erlang file-server/ETS/CT replacement or second port registry.

Unchanged dets_SUITE repair_continuation exposes dead match-program retention. Clear dead caller-save registers and completed argument/result temporaries; retain main's newer bad-function admission. Run actual guest heap collection first, with a supplemental CLR interop sweep only when legacy managed compiled-match/file/buffer payloads exist. Retained local/remote references must survive; serialized dead references must not resurrect payloads. Existing owned/native resource leases remain authoritative. The four-mode oracle and connected internal-GC/ETS tests cover this boundary. No actor/GC framework substitution.

## OTP-style platform deletion — 2026-11-04

Inspect pinned OTP29.1.1 unix_prim_file.c/win_prim_file.c efile_del_file, native path marshalling and erl_errno_str.c. Keep common Erlang result construction in C# and move OS entry points into separately named Windows/Unix classes. Retain Windows DeleteFileW for exact operation errors; Unix uses libc unlink with raw terminated bytes, without UTF8 roundtrips or File.Exists races. Capture errors immediately. Normalize EISDIR to EPERM on Unix and Windows directory/invalid-name exceptions as OTP does. Existing Windows path handling stays in the Windows branch.

Inspect Linux UAPI asm-generic errno-base.h/errno.h (GPL-2.0 WITH Linux-syscall-note) and Apple XNU bsd/sys/errno.h (APSL/BSD notices) only for public numeric ABI facts. Redistribute no header implementation; keep Linux/Darwin dictionaries distinct and filter symbolic names through pinned OTP erl_errno_str.c. No package or native helper binary is introduced. Unknown numbers use OTP errno_N formatting. Existing libc interop already uses the same system library identity.

This change targets deletion. The older bootstrap filesystem profile, raw-file path/info helpers, kernel boot and native admission still have independently recorded Windows/Linux/macOS gates; adding Unix unlink must not silently advertise a complete Unix bootstrap profile. Permanent tests execute the common deletion boundary directly on the current OS, with Windows native-OTP differential acceptance and explicitly separate Unix source contracts. No Unix native execution is claimed from a Windows run.

## Multi-scheduling blocker closure — 2026-11-05

Inspect OTP29.1.1 bif.c, erl_bif_info.c and erl_process.c scheduler suspension, blocker lists and process-exit cleanup. Reuse the existing actual normal actor barrier/dispatcher and dirty CPU/shared-IO queue owners. BCL ReaderWriterLockSlim/SemaphoreSlim alone cannot model Erlang scheduler binding, dirty work quiescence, nested per-process blockers and owner death; no external package or actor framework is adopted. SemaphoreSlim serializes changes only; it does not stand in for physical scheduler suspension. Preserve the original ERTS library and Apache-2.0 notices. Implement first, then compare only multi-scheduling, erts_internal and connected scheduler/lifetime contracts. Finite acceptance is separate from universal OTP compatibility.

## Part593 — native node/dist reference census — 2026-11-05

Inspect pinned erl_bif_info.c tuple admission and helper trap, erl_node_tables.c root walk/result builder, erl_process.c signed all-versus-normal block state, and node_container_SUITE/erts_test_utils reference invariants. Reuse the actual normal actor barrier, physical MSO external-node leases, ETS stored identity/read leases, persistent arena identifier roots, mailbox recipient operation custody, timer payloads, distribution controller/link/monitor owners and existing match-spec ASTs. BCL GC reflection/heap enumeration and a third-party actor framework cannot supply guest ownership; no package is adopted. The diagnostic builds its counts from real retained roots and leaves host DTO lifetime distinct from guest process custody. Compressed wire bodies are separate from external key headers. Preserve native/reference Apache-2.0 notices and the original Erlang alternative. [Focused source/evidence](validation/erts-internal-part-593/README.md); no whole-module100% certification or full regression.

## OTP 29.1.1 source-proven return and register placement — 2026-11-19

Inspect the pinned Apache-2.0 compiler's beam_ssa_pre_codegen frame ownership
and delayed copies, beam_trim slot lifetimes, beam_ssa:get_successors and switch
normalization, beam_ssa_codegen typed arguments and beam_ssa_type return joins.
Pinned release disassembly and intermediate listings identify the same-source
tagged keyfind constraint, the non-clobbering argument interval and the separate
tagged projection stack home. Reuse the existing C# clause dispatch, resolved
call binding, source location tables, frame planning and compact instruction
rewriters. The existing .NET collections and SDK cover the data structures.
No external compiler or intermediate-code library is added to the product.
Reference assembly images are comparison inputs. Their installed build and
generator identities remain explicitly validated.

## Shared OTP source and register planning — 2026-11-22

Reuse the existing C# immutable terms, body liveness, frame placement and operand encoder. Standard .NET collections supply the bounded atom sets, constructor dependencies and register intervals. The pinned Apache-2.0 OTP compiler remains the development oracle. The existing generated C# path delegates source AST execution to the managed evaluator and remains useful for behavioral checks. [Local evidence](validation/part-1990-local-parity/README.md).

## Preserve heap checks for owned leaf constructors — 2026-11-23

Reuse the C# disjoint frame ownership proof and compact allocation writer. The pinned Apache-2.0 OTP frame allocator selects stack frames based on the instructions that need one, and OTP code generation emits a separate heap check in their absence. Standard .NET collections already support the per-allocation root map. [Part 2011](validation/part-2011-pr143-record-list-tail/README.md).

## Split common literal map keys in ordered clauses — 2026-11-23

Reuse the existing C# term equality, literal map projection writer and scoped case slots. Pinned Apache-2.0 OTP partitions the common keys once and keeps residual checks inside each source clause. The standard .NET collection intersection maintains the order of the sorted C# key sequence. [Part 2012](validation/part-2012-pr143-map-intersection/README.md).

## Preserve register identity for map join inputs — 2026-11-23

Reuse the existing C# closed map join proof, compact instruction decoder and register rewriting. Pinned Apache-2.0 OTP code generation reads the values associated with the map keys using their assigned operand identities. The two-value carrier proof handles either key order. [Part 2015](validation/part-2015-pr143-map-join-registers/README.md).

## Require deferred call arguments to survive slot clears — 2026-11-23

Reuse existing C# frame lifetime, kill, trim and argument scheduling. Pinned Apache-2.0 OTP beam_trim tracks kills and remaps surviving values. Physical survival of a slot alone is insufficient when its value was cleared. [Part 2016](validation/part-2016-pr143-computed-key-trim/README.md).

## Part 2017 — Compiler frame and source call repairs

Reuse the existing C# frame, argument, and static source binding machinery. Consult pinned Apache-2.0 OTP 29.1.1 `sys_core_fold`, `beam_core_to_ssa`, `beam_ssa_type`, `beam_ssa_pre_codegen`, and `beam_ssa_codegen` for the reference decisions. Use the existing ERTS and managed host tools. No dependency, new external code, or license change. [Validation](validation/part-2017-pr143-platform-compiler/README.md).
