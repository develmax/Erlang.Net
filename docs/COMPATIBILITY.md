# Compatibility overview

[Part 2750](validation/part-2750/inventory.json) records 223 registered modules, 206 complete export sets, 17 partial sets and 1,098 BEAM-only modules. Direct C# registrations cover 3,680 of 43,369 exports. No whole module is certified. See the [measured route limits](validation/part-2750/README.md).

[Part 2749](validation/part-2749/README.md) matches 420 OTP worker lifetimes and complete waiting layouts, including 94 old heaps and 168 fragment observations. Rejected promotion leaves storage and collection counters unchanged in 15 allocator probes. The earlier 16,978 observations still match. The driver receipt includes one hosted failure and three local runs with no outer shutdown fault. The [registration totals](validation/part-2749/inventory.json) remain 190 modules and 3,120 APIs. No inherited signature changes status.

[Guest tuple and heap observations](validation/part-2748/tuple-heap/README.md) cover both arities of `erlang:make_tuple`. The .NET guest runtime retained shared references before and after collection, matched the four stack samples and all 6,682 ordinary and 10,296 limited outcomes. The [physical controls](validation/part-2748/tuple-heap/storage.txt) still distinguish segmented and contiguous capacity under forced pressure. The wider process contracts remain open.

[Part 2748 platform checks](validation/part-2748/ci-windows/platform.json) distinguish Windows positioned I/O from file-server seeks. On Windows, managed DETS passed 123 checks and original BEAM passed 124. Repeated promotion of a live slab now succeeds in [both wake paths](validation/part-2748/ci-windows/repromotion/comparison.json). Ambient graph order, wider hibernation behavior and [three full 256 MiB binary replies](validation/part-2748/ci-windows/large.json) still require separate work.

[Part 2748](validation/part-2748/README.md) passes 323 local startup rows with two worker counts across managed dispatch, BEAM on .NET and isolated C#. Independent comparisons cover 32,792 generated calls and 24,176 Core Erlang and SOFS calls per route. The [process report](validation/part-2748/process/README.md) preserves the failing unannotated callbacks, raw heap observations, dictionary order and long cycles. The [runtime inventory](remaining-work/OTP_RUNTIME_INVENTORY.md) records 184 strict startup choices, 178 complete registration sets and no whole-module certifications.

[Part 2747](validation/part-2747/README.md) compares 1,040 spawn outcomes and 906 proc_lib calls in six configurations each, including stacks and failed requests. Managed-only startup accepts 48 explicit choices. Controlled dictionary key order, sequential tokens, clock state and caller-owned fold accumulators pass their covered cases. See [process memory](validation/part-2747/memory/README.md) and [allocator threshold observations](validation/part-2747/flagaudit/owners.json) for the differences that remain. All 24 inherited entries retain their status.

[PR 175 integration](validation/merge-pr-175/README.md) preserves managed-only admission alongside scheduler selection and inline Erlang. Seven scheduler runs, the hybrid checks and all 10,794 local Release cases passed after replaying the whole platform group. The 24 inherited acceptance gates remain open.

[Part 2746](validation/part-2746/README.md) covers selectable sets, dict, gb_sets, gb_trees, array, calendar, digraph and digraph_utils. Replays compare 7,061 collection rows, 713 calendar rows per zone and 954 graph rows per selection. The [Windows time and ETS checks](validation/part-2746/runtime/results.json) cover specific time-zone rules and hash table histories. Full traversal equivalence, other operating systems and transitive independence for arbitrary callers require further evidence.

[Part 2745](validation/part-2745/README.md) verified managed-only enforcement on the covered loading, execution and child-process paths. Both mixed profiles matched 431 gen observations each. The stripped gen selection matched 70 direct observations. All four kernel_refc selections matched 59 checks each. A fixed-delay suite observation remains unresolved. The 24 inherited signatures stay open, including load_nif/2 despite 41 matching Windows error cases on each route. The [queue witness](validation/part-2745/queue/README.md) confirms six shared values on each of three guest routes through two collections.

[Part 2744](validation/part-2744/README.md) compared interrupted senders in both local mailbox modes. Both engines preserved ordered prefixes through GC across 804 process pairs and 2,412 DOWN signals each. [Installed exports](remaining-work/OTP_RUNTIME_INVENTORY.md), direct C# presence, backend admission and [contract evidence](MODULE_READINESS.md) have separate denominators. The Windows 29.2.1 inventory supersedes earlier installation counts for this target.

[Part 2743](validation/part-2743/README.md) matched OTP 29.2.1 across 804 local process pairs for sender exit, ordered drain and receiver kill.

[Part 2742](validation/part-2742/README.md) verified 804 local send/kill trials per engine against OTP 29.2.1 in both mailbox modes combined.

[Part 2741](validation/part-2741/README.md) matched OTP 29.2.1 on killed reasons and monitor notifications for both mailbox modes.

[Part 2740](validation/part-2740/README.md) verified normal and explicit process retirement in focused Windows x64 tests.

[Part 2739](validation/part-2739/README.md) preserves the tested guest copying thresholds with reusable marking storage.

[Part 2738](validation/part-2738/README.md) budgets native cell buffers after compaction planning. All 20 guest heap-limit comparisons still match OTP 29.2.1.

[Part 2737](validation/part-2737/README.md) consolidates movable slabs during major collection and preserves pinned addresses and shared identities.

[Part 2736](validation/part-2736/README.md) confirms Windows OTP 29.2.1 rejects embedded NUL bytes in binary NIF filenames. The validation control now checks badarg.

[Part 2735](validation/part-2735/README.md) checks copying space before staging. The tested major and minor heap limits match OTP 29.2.1 with both kill settings.

[Part 2734](validation/part-2734/README.md) physically moves eligible live allocations during minor and major collections. Published native addresses and borrowed roots constrain evacuation.

[Part 2733](validation/part-2733/README.md) separates active heap capacity from old-generation capacity. Dictionary entries own a tuple and share their existing local children.

[Part 2732](validation/part-2732/README.md) adds explicit catchlevel queries and counts saved BEAM continuations. Sleep and wake heap sizes now agree for the measured tuple and list arguments at minima 233 and 610.

[Part 2731](validation/part-2731/README.md) checks process creation, heap limits and Windows filename handling. The [24-entry audit](validation/part-2731/audit.json) records the remaining scope for each signature.

[Part 2730](validation/part-2730/README.md) matches sleeping and resumed heap sizes for empty wake arguments through erlang and proc_lib. Nonempty graphs and partially occupied slabs remain open.

[Part 2729](validation/part-2729/README.md) adds current_location and matches the observed hibernate/3 function, location, empty trace and one-word stack. Physical heap sizes remain open.

The opt-in registry includes 1,683 signatures, of which 983 are outside the default 745-entry compatibility ledger. The latter has 180 verified, 541 pending and 24 known differences. The two counts overlap. See [Part 2720](validation/part-2720/README.md) and [nested report limitations](validation/part-2727/README.md).

The [embedding guide](../examples/Embedding) targets SDK-style .NET 10 projects. Typed expressions use CLR semantics. Process examples require the managed runtime.

[Inline Erlang](../examples/InlineErlang) is an opt-in host integration. Its typed CLR expressions have a restricted contract. The new examples do not change registered OTP exports or module readiness.

## Part 2676 - Domain names and BEAM reader compatibility

BEAM metadata inspection has a separate entry point. The two-argument structure reader used by existing reflection clients is preserved. The process monitor scenario now uses runtime/monitor-roles/original-public-role-whole-outcomes.

## Part 2675 - PR 165 source verification and review

MSBuild task names, public namespaces, analysis codes, messages, locations and severities are preserved. Updated source bindings cover the current modular SDK.

## Part 2674 - Debugger color controls and NuGet symbols

Library and tool packages now have sibling .snupkg archives when they contain managed build outputs with Portable PDBs. Package identities and runtime dependencies remain unchanged. Regenerate older OTP CLR package inputs to supply matching symbols.

## Part 2673 - Erlang Observer and hybrid package identity

Use matching Runtime.Core and SDK packages and rebuild debug targets. Change only the old Erlang.Net metapackage reference to Erlang.Net.Hybrid. Existing Erlang.Net.CSharp and Erlang.Otp.* references remain valid. [Evidence](validation/part-2673/README.md).

## Part 2672 - Erlang Processes and editor schemes

Local CLR and BEAM-on-.NET debuggers expose the same process data. Rebuild with the new SDK to use the views. Runtime.Core is unchanged. The VS toolbar uses a per-launch Windows pipe, VS Code uses a DAP extension. [Evidence](validation/part-2672/README.md).

## Part 2671 - Process debugging and native variable windows

Use the matching SDK, Runtime.Core and editor extension. Rebuild debug targets and refresh local NuGet caches when reusing a development version. Existing production entry points and OTP registrations are unchanged. Local CLR and BEAM-on-.NET sessions support per-process inspection. [Evidence](validation/part-2671/README.md).

## Part 2670 - Debugger visualization

Rebuild with the matching SDK to include optional record field metadata. Unavailable or conflicting layouts retain positional tuple access. Normal execution and publication remain separate from the debug adapter. [Evidence](validation/part-2670/README.md).

## Part 2669 - Value constraints and successful paths

PLT format 3 uses engine 3.0 and OTP 29.2.1. Import v1 and v2 public summaries and discard earlier private caches. Upgrade consumers before producing v3-only packages. [Evidence](validation/part-2669/README.md).

## Part 2668 - Higher-order type analysis

Format 2 requires engine 2.0 and OTP 29.2.1. Public v1 from engine 1.0 is also supported with its original information limits. Local v1 caches rebuild. There is no change to runtime exports or execution semantics. [Evidence](validation/part-2668/README.md).

## Part 2667 - Persistent analysis tables

Erlang.Net table format 1 requires engine 1.0 and OTP 29.2.1. It is independent of OTP Dialyzer PLT files. A restored dependency without an interface remains unknown. A malformed or incompatible advertised table produces ERL1012. Registered runtime MFAs are unchanged. [Evidence](validation/part-2667/README.md).

## Part 2666 - Intermodule source analysis

Source analysis covers a conservative subset of OTP success typing. The three-module fixture agrees with OTP 29.2.1 Dialyzer on five selected problems. This is not diagnostic parity or a PLT reader. No new runtime exports. [Evidence](validation/part-2666/README.md).

## Part 2665 - Compiler-backed editor analysis

Editor analysis shares the translated OTP 29.2.1 EPP boundary. Behaviour validation compares required name/arity sets. Neither the callback catalog nor type inference changes runtime export coverage. [Evidence](validation/part-2665/README.md).

## Part 2664 - Shared Erlang IntelliSense

The catalog describes OTP 29.2.1 declarations. It confers no runtime compatibility or MFA registration. No changes to runtime engines, compiler output or the SDK package. [Evidence](validation/part-2664/README.md).

## Part 2663 - Visual Studio projects and shared Erlang language service

Verified Visual Studio Community 18.11 x64 and desktop MSBuild 18.11 on Windows, plus VS Code in isolated profiles. The .NET task host runs Erlang build tasks. Other VS releases and architectures remain unverified. Existing BEAM and OTP runtime evidence is unchanged. [Evidence](validation/part-2663/README.md).

## Part 2662 - Compiler debug maps and Visual Studio 2026

Windows x64 testing covers Visual Studio Community 18.11 and VS Code, both engines, a local library and an included function. Direct DAP checks cover conditional breakpoints, closure bindings, caught try handlers and unhandled entry errors. Runtime exports are unchanged. [Guide](ERLANG_SDK.md#visual-studio-2026) · [Evidence](validation/part-2662/README.md)

## Part 2661 - Erlang source debugging in VS Code

Windows x64 and VS Code 1.133.0 exercised both local .NET engines. This covers an opt-in application profile and static navigation, with no change to registered OTP APIs. No original ERTS debugging or attach support. [Guide](ERLANG_SDK.md#debug-erlang-applications-in-vs-code) · [Evidence](validation/part-2661/README.md)

## Part 2660 - EUnit and dotnet test for .erlproj

Verified Windows x64, .NET SDK 10.0.400 VSTest and OTP 29.2.1 with EUnit assertions, a generator and a setup fixture. Each function and backend gets a separate TRX result. This covers a subset of EUnit and adds no runtime MFAs. [Guide](ERLANG_SDK.md#test-erlang-projects-with-vstest) · [Evidence](validation/part-2660/README.md)

## Part 2659 - Standalone OTP release from .erlproj

Partially compatible on Windows x64 with OTP 29.2.1 and ERTS 17.1.4. Verified original release startup, application resources, system configuration and external ERTS. No change to managed runtime export counts. Cross-platform portability and upgrade compatibility remain unverified. [Guide](ERLANG_SDK.md#standalone-otp-release) · [Evidence](validation/part-2659/README.md)

## Part 2658 - Local OTP application lifecycle

Partially compatible with OTP 29.2.1. Local lifecycle checks cover dependency startup, phase ordering, callback state, shutdown, reload, rollback and concurrent requests. Managed controller tests on CLR and BEAM use the same kernel service. Original ERTS runs separately. No global registry count change. [Guide](ERLANG_SDK.md#application-lifecycle) · [Evidence](validation/part-2658/README.md)

## Part 2657 - OTP application resources in .erlproj

Partially compatible with OTP 29.2.1. The focused ERTS check loads generated application specs, reads modules, dependencies, map and binary configuration values, reads a nested private file and executes the example. The .NET host checks application metadata and environment lookups on both backends. No controller lifecycle equivalence is claimed. [SDK guide](ERLANG_SDK.md#otp-applications-in-erlproj) · [Evidence](validation/part-2657/README.md)

## Part 2656 - SDK entry discovery, build tasks and package layouts

An explicit ErlangEntryPoint retains priority. Without one, the application must export a unique main/1 or, in its absence, a unique main/0. Unspecified library layouts retain ordinary packing. [Evidence](validation/part-2656/README.md)

## Part 2655 - Publication dependency analysis

Schema 1 adds Optimization. Sized baselines must match application name, target framework and runtime identifier. Estimates describe ordinary publish items. [Evidence](validation/part-2655/README.md)

## Part 2654 - Publication report

Reports cover ordinary net10.0 executable publication. New catalogs carry defaults. Legacy dual-format catalogs can have unknown preferences. A C# host determines user module registration. [Evidence](validation/part-2654/README.md)

## Part 2653 - User library variant selection

Use the updated SDK and repack old split roots at a new version for automatic selection. Existing unconditional dependencies continue to restore both implementations. [Evidence](validation/part-2653/README.md)

## Part 2652 - Local and packaged library requirements

Verified ordinary net10.0 Erlang and C# projects on Windows with the paired OTP SDK. Library projects exposing GetErlangOtpRequirements can be substituted for matching packages. No runtime or OTP compatibility classification changes. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) and [checks](validation/part-2652/README.md).

## Part 2651 - Transitive OTP requirements

The .NET 10 SDK consumes versioned OTP requirements from packages in the resolved NuGet graph. Existing libraries without declarations still need explicit OTP items in the host. Runtime APIs and OTP compatibility classifications are unchanged. See [usage](OTP_PACKAGES.md#pass-requirements-through-nuget) and [verification](validation/part-2651/README.md).

## Part 2650 - OTP application variants

OTP 29.2.1 packages cover 1,323 shipped images and matching compiled definitions. All definitions initialized. Four direct CLR calls matched original OTP external terms. All nine queue/lists backend pairs ran. Other modules retain their existing compatibility ratings. See [usage](OTP_PACKAGES.md) and [verification](validation/part-2650/README.md).

## Part 2649 - Independent BEAM execution and structural format

The loader retains its existing validation and lifecycle rules. No module exports were added. Rebuild binary consumers of BeamFunctionSignature after the move to Erlang.Beam.Format. See [SDK guide](ERLANG_SDK.md) and [local evidence](validation/part-2649/README.md).

## Part 2648 - Modular SDK checkpoint

The SDK example returned 42 on CLR, interpreted BEAM and external OTP 29.2.1. No MFA coverage change is claimed. See [SDK usage](ERLANG_SDK.md) and [validation](validation/part-2648/README.md).

## Part 2643 - OTP 29.2.1 baseline

[OTP 29.2.1](validation/part-2643/README.md) is the default reference. The [readiness report](MODULE_READINESS.md) lists 745 registered functions. Registration and selected calls alone cannot establish complete compatibility.

## Part 2642 - OTP candidate checks (before promotion)

The [Windows audit](validation/part-2642/README.md) checks embedded code loading, missing DETS tables and selected text and I/O operations. Startup and direct calls do not certify full application behavior. At this checkpoint the default pin was OTP 29.1.1.

## Part 2641 - Runtime selection and target compiler differences

On the isolated OTP-29.2.1 candidate all 29 Managed selections started with 1,597 matching exports. The [comparison matrix and call samples](validation/part-2641/README.md) cover selected behavior. The previous pin keeps the two-argument built-in.

## Part 2640 - Full OTP upgrade rehearsal

All 1,366 [29.2.1 candidates](validation/part-2640/README.md) generated C#, built and initialized. Four generated calls and six Managed/native samples matched OTP. Full semantic compatibility remains unverified.

## Part 2639 - Isolated OTP update candidate

The update tool prepares a candidate separately from the active runtime. Its export delta is measured before preprocessing. It does not certify the Managed or Original backends.

## Part 2636 - Domain constants

[All 10,745 cases](validation/part-2636-literals/README.md) passed. No change to OTP contracts or classifications.

## Part 2635 - Internal type names

[Part 2635 evidence](validation/part-2632-types/README.md) preserves public names, OTP 29.1.1 and existing MFA classifications. No compatibility promotion.

## Part 2613 - Contributing

The [contribution guide](../CONTRIBUTING.md) explains what evidence to provide. No compatibility classification changed.

## Part 2612 - [Adaptive Pure joins](../examples/Interop/Pure/README.md#choosing-a-plan)

Pure supports typed tuple equality and adjacent exact key comparisons. Stable inputs preserve order and duplicate matches. The two-field timing rule also applies to wider keys.

## Part 2611 - [Automatic Pure joins](../examples/Interop/Pure/README.md#automatic-equality-joins)

Indexing preserves duplicate positions, null string equality and reverse traversal. Dependent and unsupported shapes retain their scans.

## Part 2610 - [Pure invoices](../examples/Interop/Pure/README.md)

Direct self tail calls can loop. Other recursion consumes CLR stack. Non-strict generators preserve source order. CLR object initializers use the declared target type.

## Part 2609 - [Typed lists](../examples/Interop/Pure/README.md)

The consumer now supports typed property and tuple patterns, guards, case, list comprehensions and fused lists operations. CLR equality and checked arithmetic apply. No OTP or BEAM contract changed.

## Part 2608 - [C# interop](../examples/Interop/README.md)

The list generator only handles the documented Int32 template. Process examples use generated definitions and do not qualify BEAM or OTP applications.

## Part 2607 - Project guide

The quick start verifies a single exported function. Existing compatibility classifications are unchanged. See the [guide](project-guide.md) and [validation notes](changelog/0217.md).

## Part 2606 - CLR profile

The [rerun](validation/part-2606/table.md) preserved P1 outcomes. No change in registered MFAs or compatibility.

## Part 2605 - Differential file execution

On the [Windows sample](validation/part-2605/table.md), all 23 valid images matched OTP bytes and native outcomes. Managed C# matched 18 valid outcomes and six rejection categories. BEAM under .NET matched 19 valid outcomes including one load refusal.

## Part 2604 - Managed CLI file input

The six CLI file cases cover ordinary code, relative and nested headers, include_lib, conditional macros and merl_transform. These checks do not establish general OTP compatibility.

## Part 2602 - Compiler atom initialization

The compiler registers primordial atoms and the default preload and mandatory module sequence before scanning source. Other loaded modules and scheduling can affect atom identities. RabbitMQ checks cover file identity, loading and module_info(module).

## Part 2601 - Windows OTP release

The [SHA-256 regression](validation/part-2601-beam-regression/README.md) covers 1,366 Windows OTP 29.1.1 BEAM paths with the pinned build inputs. Other release profiles and runtime behavior require separate checks.

## Part 2600 - Cowboy and JSX

[Rebar3 comparison](validation/part-2600-rebar/README.md) covers real default builds and the JSX test profile on ERTS. It does not certify arbitrary Rebar plugins or the managed runtime.

## Part 2599 - Raw source identity

The on-load ledger refresh changes no runtime contracts. Readiness uses the Part 2595 regression snapshot and Part 2593 comparison.

## Part 2598 - Windows release recipes

The [focused sample](validation/part-2598-build-rules/README.md) covers 56 working directories. Matching profile values precede physical header binding. The reader supports the pinned recipe subset and requires six external job inputs.

## Part 2597 - ASN.1 and transform state

The [BER comparison](validation/part-2597-compiler-inputs/comparison.json) covers five files and ten paired ERTS codec examples. The host shares one transform process per compilation and uses the runtime registry for explicit replacement. General code server equivalence and arbitrary ASN.1 options remain unverified.

## Part 2596 — Compiler code path

Verified a computed remote call absent from the BEAM import table, on_load in a provider and a dependency, an unused import with a failing callback, and rejection on a non-ok return or exception. The [loader report](validation/part-2596-transform-loading/README.md) also covers retry in the same host. No managed MFA status changed.

## Part 2595 — Measured compiler compatibility

Windows OTP 29.1.1 matched 1,366 of 1,366 files without a result cache. Deterministic compilation matched 51 of 51 JSX, Ranch and Cowlib source modules, including HPACK and QPACK. [Execution evidence](validation/part-2595-otp-inputs/native/summary.json) covers module_info on ERTS. This does not expand managed OTP exports or establish full application behavior. Use trusted transform directories only.

## Part 2594 — Validation scope

No compiler or runtime changes. The 1,366 whole-file comparisons and 10,734 combined test passes belong to Part 2593. The [registration counts](validation/part-2594-pr152-admission/registered.json) are unchanged.

## Part 2593 — Compiler output and runtime coverage

[Windows OTP 29.1.1](validation/part-2593-compiler-passes/README.md) matched all **1,366 whole files** and 103,748 decoded functions. Pinned ERTS loaded all outputs and executed `module_info(module)`. Seventeen selected behavior checks and seven new source examples provide separate evidence. Managed preparation reached 1,365 modules and isolated execution reached 1,359 with explicit providers. This leaves a primitive dependency in `erl_ddll` and six on-load environments. No managed MFA registration or compatibility classification changed.

## Previous measurements

Part 2592 confirms 77 native admissions and 14 selected behavior comparisons for the compact emitter on the merged PR 150 tree. Of 78 release inputs, 50 whole files and 2,643 of 4,450 normalized function comparisons matched. One self-hosted transform was rejected. [Detailed counts](validation/part-2592-pr150-validation/README.md).

Part 2591 preserves fused list input lifetimes, the final X0 reload and the scheduled heap reservation across checked decoding and construction. The scanner and explicitly selected transform remain available. Registered MFAs are unchanged. [Validation](validation/part-2591-frame-repair/README.md).

Part 2590 exercised four erl_comment_scan APIs against 88 native in-memory and 32 native file cases. The file cases also matched using actual OTP services in the managed host. A real quote/qquote fixture matched three native execution results. Complete stacks, additional platforms, arbitrary transforms and release binary parity remain unproved. [Scoped validation](validation/part-2590-merl-transform/README.md).

Part 2589 passed 364 focused tests. Three probes checked 275 inputs on each of three builds. All 24 differing modules loaded and answered module_info. No registered MFA changed. [Validation](validation/part-2589-yregs/README.md).

Part 2529 checks the following behavior. The isolated fixture checks fixed-width and sized fields, padding, a reused source, a non-bitstring and short reads at both sites. Public checks cover dec_EventName, dec_Name, dec_ErrorCode and dec_AuthData, including truncated values and the earlier selection and fragmentation cases. [Validation](validation/part-2529-positioned-fields/README.md).

Part 2528 checks the following behavior. The isolated fixture checks source and reverse operand order, non-atomic guards, effects, and both failures. The expanded cursor test includes a mixed return alternative. Public calls check enc_Command tags, invalid commands and enc_ServiceChangeResult, plus the earlier binary length and fragmentation checks. [Validation](validation/part-2528-tagged-prefix-calls/README.md).

Part 2527 checks the following behavior. The isolated fixture compares a binary tail forwarded by a private wrapper against an open parameter. Public checks cover dec_AmmRequest, dec_TerminationID and short reads plus the earlier length and fragmentation checks. [Validation](validation/part-2527-cursor-inputs/README.md).

Part 2526 checks the following behavior. Paired ERTS runs cover an empty list, padding, a two-byte length, a 16384-element fragment and truncated input. The public calls exercise dec_StatisticsDescriptor, dec_TerminationIDList and dec_Value. The isolated fixture includes a consumer with a non-pair exit. [Validation](validation/part-2526-binary-prefix-fold/README.md).

Part 2525 checks the following behavior. The isolated fixture checks a lower position, repeated reads, a tuple still needed in the result, failure before the first call, failure after a visible effect and a throwing first consumer. Three and four calls also match the normalized oracle. The negative fixture checked/1 retains two slots and still differs in instruction order. Both images of all three release modules exercised enc_AmmRequest, enc_ServiceChangeReply and failure cases of enc_ServiceChangeRequest, plus the prior length boundaries. [Validation](validation/part-2525-field-sequence/README.md).

Part 2524 checks the following behavior. The isolated fixture covers a private relay, a mixed relay, empty input, an improper element, a failed producer and public failure cases. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Validation](validation/part-2524-producer-spines/README.md).

Part 2523 checks the following behavior. All four normalized loop bodies agree after removing path metadata. The isolated fixture covers external reverse and sort calls, proper and open inputs, improper tails and failing mapped calls. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Validation](validation/part-2523-terminal-mapper-lines/README.md).

Part 2522 checks the following behavior. The isolated fixture covers two proper inputs and two public loops, empty and improper lists, non-list and arithmetic errors. The arithmetic frame allocation still differs. Nine other helper exits retain an unreferenced label, including the outer meta_subtrees loop. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Validation](validation/part-2522-generator-exits/README.md).

Part 2521 checks the following behavior. The isolated fixture covers two dimensions, nested unary calls, a producer, side effects, empty groups and improper inputs at both levels. All eight module pairs executed module_info/1. Four exercised application tree reversion and meta construction, syntax fields and export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Validation](validation/part-2521-nested-mapper/README.md).

Part 2520 checks the following behavior. The isolated fixture covers both positions, record fallback, wrong list length, improper tails, alias retention, repeated variables and badrecord. The two field reads match after removing filename metadata. The alias and open-list controls retain different frame sizes but agree in execution. All eight module pairs executed module_info/1. Four also exercised annotation and range fields, syntax export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Validation](validation/part-2520-projected-list-cursors/README.md).

Part 2519 checks the following behavior. The isolated fixture covers two callback positions, captured closures, callback order before bad_generator, badfun, badarity and the empty case. All eight module pairs executed module_info/1. Four also exercised syntax export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Validation](validation/part-2519-mapper-calls/README.md).

Part 2518 checks the following behavior. The isolated fixture covers an open context, nested prefix, closed constant, improper tail and side effects before failure. The release pairs exercised encode_message/2 with one, two, three and wrapped action replies and invalid input. [Validation](validation/part-2518-mapped-spine/README.md).

Part 2517 checks the following behavior. The isolated fixture uses different widths and bounds and checks invalid input. Both images of each release module exercised enc_ErrorText and enc_Value with mixed byte lists, nested binary data, short and extended lengths, a 16384-byte fragment and invalid octets. The prior enc_StatisticsDescriptor boundary checks also ran. [Validation](validation/part-2517-byte-arms/README.md).

Part 2516 checks the following behavior. The isolated fixture uses different widths and bounds and checks the exceptional input. Both images of each release module encoded lists of sizes 0, 1, 127, 128, 16383 and 16384, including the closure fallback, and rejected an improper input. [Validation](validation/part-2516-length-arms/README.md).

Part 2515 checks the following behavior. The isolated fixture covers two conditional tails, a generator inside a call argument, badarg at length and bad_generator on a sibling without a successful length. Both images of each release module encoded empty, one, 127 and 128 item lists and rejected an improper input. [Validation](validation/part-2515-length-paths/README.md).

Part 2514 checks the following behavior. The isolated fixture covers improper lists, argument order, constant and unknown contexts, bad tags and empty input. Each release pair executed encode_message/2 with singleton and repeated action replies, tagged reentry and malformed input. OTP v1 and v2 require an error descriptor for this empty command list. Both parent and oracle rejected the initial v3-only record shape. The corrected input repeats just those four pairs. [Validation](validation/part-2514-cons-arms/README.md).

Part 2513 checks the following behavior. The isolated fixture checks the error edge, side effect order and extra literal arguments. All six text encoder pairs ran encode_message/2 with plain and port-qualified names, optional error text, preserved output bytes and a malformed message. [Validation](validation/part-2513-projected-arms/README.md).

Part 2512 checks the following behavior. The isolated fixture checks a positional argument and tuple-bound callback, a branch-specific tuple match, a failure alternative and a direct capture with no tuple. Separate VMs loaded all eight release pairs. Public calls verify argument order for tls_socket, megaco and mnesia_index. [Validation](validation/part-2512-projection-captures/README.md).

Part 2511 checks the following behavior. The isolated guard and closure tests include two rotation lengths, a computed argument that can fail and an undefined module. All eight image pairs load and return module information in isolated ERTS VMs. The extra callback fixture checks arguments on public tls_socket, megaco and mnesia_index paths. [Validation](validation/part-2511-dynamic-tail-cycles/README.md).

Part 2510 checks the following behavior. The isolated fixture covers two items, an empty count, producer failure before subtraction, badarith, and a non-pair result. The public descriptor decoder tests cover zero, one and two entries, trailing bytes and truncated data in all three modules on separate Windows ERTS VMs. [Validation](validation/part-2510-pair-lifetimes/README.md).

Part 2509 checks the following behavior. The isolated guard fixture checks exact integers against floats, both ends of a long selection, short-circuit evaluation, a nonboolean value and a map fallback. The two json images encode integers, atoms, plain and escaped ASCII, and decode strings and mixed lists. [Validation](validation/part-2509-guard-chains/README.md).

Part 2508 checks the following behavior. The local fixture checks two producer orders, a retained unmasked source, a negative input and badarith. In isolated ERTS VMs, local return traces verify the two private projections reached via generate_outgoing_msg/5. Both AES messages decoded with the expected parameters. Both DES attempts reached the correct projected bytes and returned encryptionError. DES encryption success is not claimed. [Validation](validation/part-2508-projected-list/README.md).

Part 2507 checks the following behavior. Paired ERTS calls check success, failure, a retained effect, an invalid tag and observed exits. Both public terminate calls reject the invalid state and reach the second effect despite an invalid first receiver. Neither probe opens a window. Successful updates on freshly constructed records and badrecord on unknown inputs are checked separately. [Validation](validation/part-2507-discarded-protection/README.md).

Part 2506 checks the following behavior. Both ERTS images exercise four ordinary calls, a rejected selector including the source line and a repeated variable mismatch. The public probe decodes a locally encoded SNMP message and checks the unsupported level path in an isolated VM. [Validation](validation/part-2506-call-result-join/README.md).

Part 2505 checks the following behavior. Paired ERTS calls cover both decisions, an invalid tag and repeated bindings. Loopback socket probes verify the chunk terminator and closure on two disabled paths. A direct nested call and a single-use binding share this path, including the empty binary and nil fast paths and forwarding the original value on rejection. [Validation](validation/part-2505-shared-fields/README.md).

Part 2504 checks the following behavior. Paired ERTS calls cover known and unknown atoms, list keys, rejected types and arities and a reversed result control. Loopback HTTP header probes cover built-in, custom atom and list headers with both protocol versions and connection modes. [Validation](validation/part-2504-keyed-field/README.md).

Part 2503 checks the following behavior. Paired ERTS calls cover both decisions and a control where the fallback still needs both slots. Public probes cover term formatting and a rejected window. [Validation](validation/part-2503-alternative-kills/README.md).

Part 2502 checks the following behavior. Paired ERTS calls cover both decisions, ordered effects, malformed input, and a control where the tuple dies at the call. Public callbacks cover code change, termination and an invalid cast. [Validation](validation/part-2502-branch-reader/README.md).

Part 2501 checks the following behavior. Paired ERTS calls cover two placements of the nested result, duplicate keys, an empty collection, a non-map failure and an ordinary function control. Public callbacks cover code change, termination and an invalid event. [Validation](validation/part-2501-lifted-bindings/README.md).

Part 2500 checks the following behavior. Paired ERTS calls cover successful suffixes, short lists, individual head mismatches and a separate binding in a mixed pattern. Public callbacks cover exit handling and error paths. [Validation](validation/part-2500-prefix-result/README.md).

Part 2499 checks the following behavior. Paired ERTS calls cover strict numeric inequality, rejection of inner and outer patterns, and unequal repeated variables. Public callbacks cover code change and invalid init. [Validation](validation/part-2499-nested-predicate/README.md).

Part 2498 checks the following behavior. Paired ERTS calls exercise immediate and recursive results, badmatch and case_clause. The public probes cover empty preparation and malformed selective decode configuration. [Validation](validation/part-2498-nested-reference/README.md).

Part 2497 checks the following behavior. Paired ERTS calls cover a checked private call, the open record check, binary and numeric inputs, function_clause and badrecord. The public calls exercise the event filter. [Validation](validation/part-2497-projected-prefix/README.md).

Part 2496 checks the following behavior. Paired ERTS calls cover successful formatting, a failed conversion followed by recovery, a binary fast arm and a surviving input on both exits. Public checks exercise the event filter. [Validation](validation/part-2496-caught-payload/README.md).

Part 2495 checks the following behavior. Paired ERTS checks verify ordering, empty input, an improper generator after an effect and a dynamic tail that needs a separate capture. The public probe exercises the event filter. [Validation](validation/part-2495-mapped-suffix/README.md).

Part 2494 checks the following behavior. The paired ERTS fixture verifies the first invalid record wins over an invalid tail, an improper tail after valid records still fails and mismatching generator patterns skip rows. The public probes cover code change and invalid init. [Validation](validation/part-2494-checked-generator/README.md).

Part 2493 checks the following behavior. Paired Windows ERTS checks captured the arguments and return value of each variant and confirmed undef precedes the second effect. The cdv_wx probe exercised callback handling without opening a window. [Validation](validation/part-2493-retained-apply/README.md).

Part 2492 checks the following behavior. Windows ERTS exercised a returned result, a forwarded tuple argument and a live original input. The ex_webview probes cover code change and an invalid callback without opening a window. [Validation](validation/part-2492-retained-builder/README.md).

Part 2491 checks the following behavior. The synthetic fixture exercises both return paths, argument evaluation, the surviving result after an exchange, and a negative where the returned value remains live. Windows ERTS checks demo callbacks without opening a window. [Validation](validation/part-2491-branch-effects/README.md).

Part 2490 checks the following behavior. Windows ERTS exercised integer, atom, empty, nonempty, conversion failure and default paths. The fixture checks that removing the empty arm does not narrow the list guard. [Validation](validation/part-2490-guarded-conversion/README.md).

Part 2489 checks the following behavior. The synthetic fixture exercises send, payload, evaluation order, a bad destination and a live value after send. Windows ERTS checks code change and invalid input without opening a window. [Validation](validation/part-2489-retired-messages/README.md).

Part 2488 checks the following behavior. The synthetic fixture exercises equality at the boundary, longer input, an improper list and an append error. Windows ERTS filters a complete event without opening a trace viewer. [Validation](validation/part-2488-length-choice/README.md).

Part 2487 checks the following behavior. The synthetic fixture exercises a local and an external call, a second live field, skipped rows and improper input. Windows ERTS checks code change and invalid input without opening a window. [Validation](validation/part-2487-projected-calls/README.md).

Part 2486 checks the following behavior. The synthetic fixture exercises unused and retained spills, a dictionary lookup, a side effect and unselected branches. Windows ERTS checks SNMP initialization and parse error reporting. [Validation](validation/part-2486-dead-spills/README.md).

Part 2485 checks the following behavior. The synthetic fixture checks literal list binding in a try arm, side effects, a negative unknown source and a completed length call before updating a record. The example callbacks run in Windows ERTS without opening a window. [Validation](validation/part-2485-branch-lists/README.md).

Part 2484 checks the following behavior. The synthetic fixture exercises both field orders, repeated keys, skipped rows, improper input and an effectful erase/1 counterexample. Windows ERTS checks conversion and invalid input without opening a window. [Validation](validation/part-2484-projected-reads/README.md).

Part 2483 checks the following behavior. The synthetic fixture exercises nil and nonempty outcomes, intervening calls and a bad generator. The SNMP probe compares independently generated headers from the installed SNMPv2 MIB including notifications. Other public calls exercise isolated callbacks, dispatch and errors. [Validation](validation/part-2483-saved-list-tests/README.md).

Part 2482 checks the following behavior. The fixture exercises accepted and rejected rows, captured lists, guards, callbacks and malformed input. Windows ERTS generates a header from the installed SNMPv2 MIB and checks the notification section. The debugger checks exercise text conversion and invalid input without opening a window. [Validation](validation/part-2482-filtered-rows/README.md).

Part 2481 checks the following behavior. The fixture checks the two choices, cleanup and a sibling that consumes the result for a side effect. Windows ERTS checks text conversion and invalid input without opening a window. [Validation](validation/part-2481-joined-choices/README.md).

Part 2480 checks the following behavior. The fixture checks two to five arguments, improper tails, side effects, ordinary failure and a separate rejection handler. Windows ERTS checks HTTP dispatch and selective decoding errors without external I/O. [Validation](validation/part-2480-carried-mapping/README.md).

Part 2479 checks the following behavior. The fixture checks the positive and negative arms, a result retained over the next call, invalid input and a failing match. Windows ERTS checks public HTTP callback paths without opening a network connection. [Validation](validation/part-2479-projected-trim/README.md).

Part 2478 checks the following behavior. The fixture checks call order, the constant and dynamic branches, exact numeric patterns and an additional retained input. Public callback checks execute cdv_wx without a GUI. Private path construction is compared by instructions and the fixture. [Validation](validation/part-2478-branch-results/README.md).

Part 2477 checks the following behavior. The fixture checks distinct and shared inputs, a lifted closure, improper tails, failing tuple access and the tag fallback. Windows ERTS checks an isolated ETS fold and dictionary lookup including missing values and mismatched tags. [Validation](validation/part-2477-bif-products/README.md).

Part 2476 checks the following behavior. The fixture checks call results, list construction and an overwritten X0 that must be reloaded after a call. Windows ERTS checks exit messages and error stacks on invalid state without starting the GUI. Paired calls also check cdv_wx attribute access, sudoku_gui callback results and tls_handshake argument rejection. No GUI or network was started. Five additional functions lost redundant moves but still differ. [Validation](validation/part-2476-retained-list-arguments/README.md).

Part 2475 checks the following behavior. The fixture checks distinct and unknown keys, non-atom receivers, improper tails, exact numeric equality and the self argument of a missing callback. Windows ERTS checks setup failure before the protected call, skipping already loaded receivers, session teardown and inherited error metadata. [Validation](validation/part-2475-keyed-modules/README.md).

Part 2474 checks the following behavior. The fixture checks success, selector failures, effects before protected calls, stack argument order and metadata. Windows ERTS checks session creation and teardown, process tracing and invalid targets with error information. [Validation](validation/part-2474-inherited-errors/README.md).

Part 2473 checks the following behavior. The fixture checks distinct aliases, numeric exactness, malformed lists, repeated keys and invalid records. Windows ERTS checks valid options, rejection, limits, debug values, pair replacement, UDP option folds and callback configuration. [Validation](validation/part-2473-record-options/README.md).

Part 2472 checks the following behavior. The fixture checks distinct prefix and payload widths, empty and extra bytes, short lists, effects in source order and an open input. Windows ERTS checks all six message variants and malformed inputs. [Validation](validation/part-2472-binary-columns/README.md).

Part 2471 checks the following behavior. The fixture checks distinct sizes, negative truncation, invalid floating input, unsupported numeric values, bad selection before generator failure, skipped elements and unknown tags. Windows ERTS checks all six message encodings. [Validation](validation/part-2471-tagged-bits/README.md).

Part 2470 checks the following behavior. The fixture checks distinct byte intervals, repeated and empty items, missing delimiters, and an exported caller with invalid mode, empty list and partial byte. Windows ERTS checks requests, options, case conversion, errors and truncated data. [Validation](validation/part-2470-mode-scans/README.md).

Part 2469 checks the following behavior. The fixture checks permuted fields, observable call order, interrupted evaluation, malformed tuples, list identity and a frame-free row. Windows ERTS checks both address widths, zero fields, improper lists and unmatched tuple sizes. [Validation](validation/part-2469-projected-series/README.md).

Part 2468 checks the following behavior. The fixture checks duplicate keys, numeric exactness, missing keys, bad lists, nested arity mismatch, rejection and fallback for both a closure and an ordinary function. Windows ERTS checks replacement and configuration options. [Validation](validation/part-2468-shared-key-guards/README.md).

Part 2467 checks the following behavior. The fixture checks success, rethrow, mismatched records, append failure, odd lists, improper tails and effect order. Windows ERTS checks configuration defaults, option acknowledgements and decoder errors. [Validation](validation/part-2467-terminal-fields/README.md).

Part 2466 checks the following behavior. The fixture sweeps 4098 inputs, two masks, two divisors, open and escaped functions, negative and floating values and arithmetic failure. Windows ERTS formats eight-field host values including alphabetic digits and zero fields. [Validation](validation/part-2466-divided-ranges/README.md).

Part 2465 checks the following behavior. The fixture checks every byte, a wider input, open calls, strict integer checks and both failure edges. Paired Windows ERTS calls round-trip known codes, unknown codes and the maximum through the public message functions and check exceptions for invalid terms. [Validation](validation/part-2465-guarded-codes/README.md).

Part 2464 checks the following behavior. The fixture checks distinct finite bounds on addition and subtraction, exported and escaped parameters, floating input and a failing arithmetic operation. The release module ran its code-change and termination callbacks without a graphical session. The private UI function was compared by disassembly only. [Validation](validation/part-2464-offset-argument/README.md).

Part 2463 checks the following behavior. The fixture covers a named fun between forwarded parameters, a process-owned tuple, retained and consumed records, a mismatched tag and a non-tuple. Public probes run in isolated VMs. The manager probe checks existing counters and malformed input. Private argument order is exercised by the fixture. The other public probes check process ownership, rejection of malformed options and an abstract syntax tree with a nested case. [Validation](validation/part-2463-outgoing-values/README.md).

Part 2462 checks the following behavior. The fixture checks call effects, selector errors, malformed lengths, failed pair matches, nested record guards and all literal intersections. Paired Windows ERTS checks cover predefined and external types, malformed options, binary fields, ranges, function types, records and specifications. [Validation](validation/part-2462-branch-products/README.md).

Part 2461 checks the following behavior. The fixture covers shared arguments, an optional field, failed generators and effect order. Windows ERTS exercises map fields, definitions with and without a type and local declarations. [Validation](validation/part-2461-mapped-sequences/README.md).

Part 2460 checks the following behavior. The fixture covers direct and mapped calls, nested record success and fallback, errors and effect ordering. Windows ERTS checks argument names, lists, unions, tuples and a local definition. [Validation](validation/part-2460-projected-products/README.md).

Part 2459 checks the following behavior. The fixture and Windows ERTS exercise all optional field paths, nested recursive transfers, missing tags, invalid arities and non-tuples. [Validation](validation/part-2459-column-tails/README.md).

Part 2458 checks the following behavior. The fixture checks both outputs, evaluation order before badarg and the use of the original key in a related branch. Windows ERTS exercises named and unnamed arguments and tuple XML construction. [Validation](validation/part-2458-saved-products/README.md).

Part 2457 checks the following behavior. The fixture checks guard failures, arbitrary replacement values, nested records, malformed inputs and unequal list lengths. Windows ERTS checks argument rewrites and link construction for installed and unknown modules. [Validation](validation/part-2457-record-replacements/README.md).

Part 2456 checks the following behavior. The fixture exercises multiple predicates, default values, a singleton callback in a closure, malformed tails, an external callback and a non-boolean result. Windows ERTS checks name and description selection, replacement and malformed lists. [Validation](validation/part-2456-predicate-scans/README.md).

Part 2455 checks the following behavior. The fixture checks multiple capture counts, reversed operands, badarg, an improper generator, side effects and dynamic badfun and badarity. Windows ERTS exercises name and description lookup, malformed arguments and tuple XML generation. [Validation](validation/part-2455-mapped-captures/README.md).

Part 2454 checks the following behavior. Both fixture images exercise the checked call, effects, exact matches against integer and float values, wrong records, unknown selectors and both selected branches. Public ERTS checks a terminated local handle, badrecord and case_clause without a network connection. [Validation](validation/part-2454-projected-calls/README.md).

Part 2453 checks the following behavior. Both images test duplicate keys, numeric equality, malformed rows, excluded keys, bad accumulators, a named function and a closure. ERTS return tracing on a local-only unsupported connection type checks all callback results without making a connection. [Validation](validation/part-2453-excluded-keys/README.md).

Part 2452 checks the following behavior. Both images exercise three and fourteen tuple tags, an exported function and an escaped function. Badmatch values retain the original list and invalid tuple inputs still raise badarg. Local ERTS return tracing checks the private transformation from the public message callback using a terminated local process. No SSH connection is opened. [Validation](validation/part-2452-tuple-list-omission/README.md).

Part 2451 checks the following behavior. Both images check single and double element products, nested alternatives, guard failure, mixed integer and float equality, fallback effects and the original badmatch values. A separate open path rejects empty, improper and non-list inputs. Public event calls check both nested tags, the excluded sentinel and both list lengths. [Validation](validation/part-2451-list-products/README.md).

Part 2450 checks the following behavior. The two images exercise the record shortcut, all routed tuple widths, both timestamp forms, field order, list lengths, reused pairs and fallback effects. Wrong tags and non-tuples take the fallback. [Validation](validation/part-2450-arity-products/README.md).

Part 2449 checks the following behavior. Both images check effect ordering and exceptions, improper and empty lists, a variable return that cannot replace the continuation, and malformed input. Exercise tracing activation, clearing, recursion and bad patterns on separate ERTS instances. [Validation](validation/part-2449-tail-success/README.md).

Part 2448 checks the following behavior. Both images check all three alternatives, wrong input shapes, unknown tags and fallback effects. The fixture retains tests for bound fields, repeated names and guard failure. Public parse_event/2 checks the entire event record with both timestamp forms. [Validation](validation/part-2448-tagged-products/README.md).

Part 2447 checks the following behavior. Both images test literal, integer, wrong-type and exceptional results, including original function_clause arguments in the fixture. Public make_pattern/1 checks the complete nested trace specification. [Validation](validation/part-2447-constructor-runs/README.md).

Part 2446 checks the following behavior. The fixture covers repeated variables, malformed inputs, unknown tags, exception reasons, original function_clause arguments and a use before the end of the sequence. Both et_selector images activate and clear tracing in isolated VMs on both module paths. [Validation](validation/part-2446-tuple-inputs/README.md).

Part 2445 checks the following behavior. The fixture checks list-producing recursion and binary branches. Public, escaped and unconstrained cases still reject a partial byte and a non-list. Compare TFTP read, write, error, option acknowledgment and incomplete requests. The ASN.1 in-memory database exercises selective decoding with zero, one and two tags through prepare/2, plus error formatting. [Validation](validation/part-2445-proven-tail-guards/README.md).

Part 2444 checks the following behavior. The fixture checks ordered calls, later reads of an earlier tuple, the skipped alternative and both earlier and repeated matches. Fresh Windows VMs check the DETS lazy supervisor and server startup and reuse via pid2name/1 and all/0. [Validation](validation/part-2444-arm-constants/README.md).

Part 2443 checks the following behavior. The fixture exercises projection, malformed tuples, repeated head variables, an improper list and a captured value. Both edoc_types images check names, descriptions, missing annotations and range failure classes. [Validation](validation/part-2443-predicate-references/README.md).

Part 2442 checks the following behavior. The fixture covers matching, crossed and improper lists, fallback calls and swapped arguments. Both edoc_types images classify built-in and other types. Both httpd_response images exercise send_header/3 on loopback for both HTTP versions and connection flags. [Validation](validation/part-2442-shared-columns/README.md).

Part 2441 checks the following behavior. Check ordinary, empty and dynamic paths, a missing callback and a guarded case with live slots. Compare get and set on both callback paths using a loopback socket with no packet transmission. [Validation](validation/part-2441-apply-frames/README.md).

Part 2440 checks the following behavior. Check a list of returned pairs, reordered fields, a bound pattern and an unknown return with a badmatch. Exercise the header producer on values with whitespace and extra separators and on a malformed input. [Validation](validation/part-2440-rebuilt-pairs/README.md).

Part 2439 checks the following behavior. Compare a singleton, a failed selector, two possible values, an exported entry and a captured function. Check the public session request against a local process with no network connection. [Validation](validation/part-2439-local-selector/README.md).

Part 2438 checks the following behavior. Check successful publication, explicit error, two unexpected returns and the timing of the initial reply before an invalid record. [Validation](validation/part-2438-setup-delivery/README.md).

Part 2437 checks the following behavior. Check an ignored message, request and reply, three distinct terminal reasons, selective skipping and the ignored callback exception. [Validation](validation/part-2437-watched-exit/README.md).

Part 2436 checks the following behavior. Check both successes, a caught exit, an explicit error, an unexpected reply and a failed input pair match. [Validation](validation/part-2436-callback-replies/README.md).

Part 2435 checks the following behavior. Check the early return, wrapped and ordinary options, long and improper lists, the fallback message and both badrecord values. [Validation](validation/part-2435-wrapped-options/README.md).

Part 2434 checks the following behavior. Check ignored messages, relay and reply order, negative counts, parent, watched and timeout exits. [Validation](validation/part-2434-typed-mail/README.md).

Part 2433 checks the following behavior. Check ignored shapes, forwarding, a successful extraction, missing and malformed entries, the reply and the final exit after a caught exit. The fixture uses a safe reuse update where a unique input can also accept an in-place update. [Validation](validation/part-2433-pending-answers/README.md).

Part 2432 checks the following behavior. Check empty, skipped, repeated, matched and improper lists, message count and the final branch. [Validation](validation/part-2432-visit-counters/README.md).

Part 2431 checks the following behavior. Compare successful, missing and failed methods including the exact report, a registered fallback, a live and dead recipient. Check both public request paths with separate VM images. [Validation](validation/part-2431-retained-routes/README.md).

Part 2430 checks the following behavior. Exercise two tuple arities, a thrown exit, unexpected return, linked callback success, cleanup and both notification paths. Separately check get_child/1 and stop/1 in fresh VMs. [Validation](validation/part-2430-caught-groups/README.md).

Part 2429 checks the following behavior. Both isolated processes respond to requests and exercise the dead process path. The independent fixture preserves unrelated messages and checks for stray DOWN notifications after cancellation. [Validation](validation/part-2429-dual-marker/README.md).

Part 2428 checks the following behavior. Exercise a spawned reply, failed element test, state replacement, forwarded message and stop. Independently load both application_master images and call get_child/1 and stop/1 with a responding and a dead process. [Validation](validation/part-2428-mail-columns/README.md).

Part 2427 checks the following behavior. Compare make_caps/2 with both a successful update and duplicate key failure. Exercise build_CER/2 with both RFC dictionaries and round-trip the request and answer through recv_CER/3 and recv_CEA/3. Independent checks include a non-map input, numeric equality, missing rows and an empty tuple. [Validation](validation/part-2427-fold-columns/README.md).

Part 2426 checks the following behavior. A second record arity tests both lifetime shapes and a result longer than one item, plus invalid input, empty and singleton paths. Exercise both dictionary representations through build_CER/2. [Validation](validation/part-2426-joined-columns/README.md).

Part 2425 checks the following behavior. Check atom selection, list and non-list rejection, matched throw, unhandled badmap, tuple prefix failure and both callback paths on a separate module. Compare build_CER/2 for both dictionary variants. [Validation](validation/part-2425-guarded-callbacks/README.md).

Part 2424 checks the following behavior. Compare both RFC dictionary variants via build_CER/2. Exercise independent tuples, arbitrary list tails, wrong lengths, missing tags and unused receivers on both VMs. [Validation](validation/part-2424-remote-columns/README.md).

Part 2423 checks the following behavior. Exercise both dictionary representations through build_CER/2 with the RFC 3588 and RFC 6733 dictionaries. The independent fixture also covers improper tails, long lists, nonintegers and tag rejection. [Validation](validation/part-2423-singleton-alternatives/README.md).

Part 2422 checks the following behavior. Two independent callbacks use a different nested tuple path and exercise failure on an invalid generator source, skipped rows and ordered side effects. Public events verify formatted output, returned state and file updates. [Validation](validation/part-2422-projected-order/README.md).

Part 2421 checks the following behavior. An independent module checks generation of all effect paths, local delivery, invalid node operands, unknown payloads and exact message order. The release probe covers updates, errors, state returns and formatted IO. Remote delivery across nodes was not exercised. [Validation](validation/part-2421-nested-envelopes/README.md).

Part 2420 checks the following behavior. The fixture covers both accepted and rejected alternatives, malformed records, updated state and both choices for a retained field. Public calls cover raw and formatted events. [Validation](validation/part-2420-guarded-record-forward/README.md).

Part 2419 checks the following behavior. The fixture covers early exits, both nil guards, nonempty and empty payloads, both format alternatives and malformed input. Public events exercise the IO destinations and ordered header output. [Validation](validation/part-2419-retained-columns/README.md).

Part 2418 checks the following behavior. A fixture changes both tag values and the local tail, checks success, missing keys, an invalid input and both excluded tags. A separate compiler case keeps a reachable guard. Public events verify formatted error output. [Validation](validation/part-2418-excluded-columns/README.md).

Part 2417 checks the following behavior. The fixture reverses the relative atom order and checks unexpected modes and malformed records on an exported version. Public IO events exercise both presentation paths. [Validation](validation/part-2417-finite-projection/README.md).

Part 2416 checks the following behavior. The independent fixture moves the field and covers multiple updates, rejected input, malformed nested pairs, an invalid record and the unguarded empty case. Public events verify successful and failing updates. [Validation](validation/part-2416-grouped-record-fold/README.md).

Part 2415 checks the following behavior. The fixture exercises the opposite tag order from the release module, recursion, malformed input and an unexpected selector. Public update events open and close an actual log, preserve record ordering and reject a missing path. [Validation](validation/part-2415-pair-accumulator/README.md).

Part 2414 checks the following behavior. The fixture checks a selected pair, two shared fallback paths, the outer miss, malformed records and case failure. The exported variant retains both record checks. Public events exercise the file and silent destinations. [Validation](validation/part-2414-nested-lookups/README.md).

Part 2413 checks the following behavior. A fixture exercises both argument permutations, improper input and nonmatching rows. Public error_report handling through an IO server verifies formatted output and omission of a non-pair element. [Validation](validation/part-2413-mapped-pairs/README.md).

Part 2412 checks the following behavior. The fixture checks both arities, unproven public calls, invalid inner shapes and a throwing consumer. Public handle_event calls exercise both header layouts through an Erlang IO server and verify the emitted text shape. [Validation](validation/part-2412-projected-fields/README.md).

Part 2411 checks the following behavior. A synthetic module exercises a fresh record, an aliased record, wrong input tags, a missing key, a hit and an invalid lookup response. Public handle_event calls check ETS hit, miss, malformed tuple and bypass. [Validation](validation/part-2411-record-aliases/README.md).

Part 2410 checks the following behavior. The second fixture checks a two-cell zipper, captured fold, named callback and bad_generator. The first fixture compares a lifted closure with an ordinary function, preserves multiplicities and checks badarg. Public calls exercise parsing and flattening with and without inheritance. [Validation](validation/part-2410-captured-difference/README.md).

Part 2409 checks the following behavior. The fixture checks numeric equality with a float, missing and non-tuple cells, an error payload, a tagged pair and both predicate results. Public calls exercise parsing and flattening. [Validation](validation/part-2409-guarded-rows/README.md).

Part 2408 checks the following behavior. The fixture covers both tags, unexpected selectors and an unproven producer with a failing match. Public calls exercise parsing and flattening with and without inheritance. [Validation](validation/part-2408-pair-flow/README.md).

Part 2407 checks the following behavior. The fixture checks captured values, empty input, ordering and exceptions. Public calls exercise parsing and flattening with and without inheritance. [Validation](validation/part-2407-saved-closure/README.md).

Part 2406 checks the following behavior. The fixture checks nested lists, improper inner tails, binary and unaligned bitstrings, numeric equality and empty cells. Public calls exercise parsing and flattening with and without inheritance. [Validation](validation/part-2406-nested-cells/README.md).

Part 2405 checks the following behavior. The fixture checks both filter outcomes, skipped shapes, empty and invalid sources, a malformed membership argument and a nonboolean result of a different call. Public calls cover codec and flatten with and without inheritance. [Validation](validation/part-2405-membership-projection/README.md).

Part 2404 checks the following behavior. The fixture covers subtraction with empty and nonempty results, a bad input, an unavailable module and an empty source. Public calls cover codec and flatten with and without inheritance. [Validation](validation/part-2404-difference-dispatch/README.md).

Part 2403 checks the following behavior. The fixture checks both append orders, missing and existing keys, a guard shortcut, and failure when an integer lookup finds a float key. Public calls cover codec and flatten with and without inheritance. [Validation](validation/part-2403-key-append/README.md).

Part 2402 checks the following behavior. The fixture checks disjoint rows, a dynamic source, filtering, skipped tuples, empty input and invalid generators. Public calls exercise parsing and flattening with and without an inherited dictionary. [Validation](validation/part-2402-singleton-traversals/README.md).

Part 2401 checks the following behavior. The fixture exercises direct mode, normal and abnormal termination, timeout, and preservation of an unrelated earlier message. Public calls include string, map report and format messages at a fixed timestamp plus the handler lifecycle. [Validation](validation/part-2401-timed-monitor/README.md).

Part 2400 checks the following behavior. The isolated fixture covers protected success, conversion failure, guarded map and unguarded fallback, list iteration and function_clause. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2400-protected-pairs/README.md).

Part 2399 checks the following behavior. The fixture covers recursive projection, the literal tail, both predicate exits, an improper list, the default and effects. Public calls exercise three log shapes and the handler lifecycle. [Validation](validation/part-2399-collection-dispatch/README.md).

Part 2398 checks the following behavior. The isolated fixture checks a negative remainder, a malformed nested tuple, a conversion failure with prior effects and a failed guard. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2398-tuple-append/README.md).

Part 2397 checks the following behavior. The isolated fixture checks multiple wrappers, raw values, missing siblings and a non-map argument. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2397-recursive-map-fields/README.md).

Part 2396 checks the following behavior. The isolated fixture checks a missing and a registered destination, a nonboolean selector, suppression, nested key failures, fallback delivery and the final send. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2396-nested-map-defaults/README.md).

Part 2395 checks the following behavior. The isolated fixture checks the guarded and general message paths, missing fields, malformed messages, accumulation order, mode handoff and termination. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2395-receive-map-guards/README.md).

Part 2394 checks the following behavior. The isolated fixture checks empty, partial and saturated input, repeated overflow, order and a malformed tail. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2394-map-value-joins/README.md).

Part 2393 checks the following behavior. The isolated fixture checks a matching guard, explicit rejection, invalid shapes, missing required fields, optional fallback and the side effects of both selected paths. Public calls cover three log shapes and the handler lifecycle. [Validation](validation/part-2393-nested-map-paths/README.md).

Part 2392 checks the following behavior. The isolated fixture checks deferral, a wrong ticket, a side effect, a state update, both terminal modes and rejection. Public calls cover a missing module, invalid arguments and a pending lambda. No active code was purged. [Validation](validation/part-2392-recursive-mailbox/README.md).

Part 2391 checks the following behavior. The isolated fixture checks both pair producers, a nested boolean, the argument cycle, an effect with unchanged state, seven rejected shapes or guards and absence of extra messages. Public calls cover a missing module, invalid arguments and a pending lambda. No active code was purged. [Validation](validation/part-2391-tagged-effects/README.md).

Part 2390 checks the following behavior. The isolated fixture checks prequeued replies, selective skipping, both sends, monitor disposal, a dead process at each stage and a failed pid guard. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Validation](validation/part-2390-monitor-joins/README.md).

Part 2389 checks the following behavior. The isolated fixture checks early return, success and badmatch, nonboolean cases, variable bounds, cursor exhaustion and unknown replies. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Validation](validation/part-2389-guarded-cursor/README.md).

Part 2388 checks the following behavior. The isolated fixture checks empty queues, limits above and below the threshold, waiting items, callbacks and local monitor references. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Validation](validation/part-2388-counted-queue/README.md).

Part 2387 checks the following behavior. The fixture checks head and interior deletion, recovery on a missing key, and an exported function with a non-reference element and improper tail. The isolated preloaded module smoke covers a nonexistent module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Validation](validation/part-2387-field-proofs/README.md).

Part 2386 checks the following behavior. The fixture checks an invalid selector, a mismatched closing result, the effects on the early path and both successful consumers. The isolated preloaded module smoke covers a nonexistent module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Validation](validation/part-2386-notified-products/README.md).

Part 2385 checks the following behavior. The fixture checks cached and missing values, setup effects, success, wrong cases, conversion failure, two retry choices, preserved errors, both conditional logging outcomes and a binary append. Public calls check the cached value, invalid paths and a failed lookup including cause and stack line. The Windows VM does not execute the macOS branch. [Validation](validation/part-2385-fallback-lifetimes/README.md).

Part 2384 checks the following behavior. Fixture checks both literal cases, all tagged arities, badmap, missing and unexpected keys and malformed input. Public calls exercise both constants, all tagged descriptions, missing cause and empty stack. [Validation](validation/part-2384-projected-map/README.md).

Part 2383 checks the following behavior. The fixture exercises skip, success, replacement, failed matches, an unknown classifier and an improper tail. The public path covers an empty list, a missing file, a non-certificate file and an empty directory. [Validation](validation/part-2383-finite-retry/README.md).

Part 2382 checks the following behavior. The fixture covers prefix and suffix placement, equal lengths, integer conversion, excess width and a negative repeat count. The two public checks exercise logger handler startup and cleanup plus connection termination and file closing. [Validation](validation/part-2382-length-continuations/README.md).

Part 2381 checks the following behavior. The fixture covers a shared record, rejected shapes, separate inner and outer case_clause errors, conditional results, distinct call arms and unmatched payloads. Public load/1 checks missing, non-certificate and directory paths. [Validation](validation/part-2381-disjoint-payloads/README.md).

Part 2380 checks the following behavior. The fixture exercises empty lists, failed matches, an invalid list, skipped tags, failing conversions and nonempty tails. The second fixture checks conversion failure, function_clause, an observable fallback and an element error outside the catch. Public load/1 covers empty input, a missing file, a non-certificate file and a directory without usable certificates. [Validation](validation/part-2380-protected-append/README.md).

Part 2379 checks the following behavior. The fixture checks both guard alternatives, rejected types, mismatched results, a raised exception and a callback failure. Public load/1 covers empty input, a missing file and a non-certificate file through string and binary paths. [Validation](validation/part-2379-protected-sources/README.md).

Part 2378 checks the following behavior. The fixture covers success, an unexpected class, a mismatched reason, a stack-bearing error and an exported entry without a list proof. The public checks exercise make_caps/2 and codec/2 in return mode. [Validation](validation/part-2378-protected-calls/README.md).

Part 2377 checks the following behavior. The fixture checks reversed arguments, the unchanged value, conversion, invalid indexes and catch behavior. The public binary_caps/1 check exercises both paths and badarg. [Validation](validation/part-2377-projected-return/README.md).

Part 2376 checks the following behavior. Generator mismatches skip rows. Improper inputs still raise bad_generator and strict mismatches still raise badmatch. The public terminate/2 check closes two open file handles and rejects an improper list. [Validation](validation/part-2376-nested-rows/README.md).

Part 2375 checks guarded process startup and monitored shutdown. [Validation](validation/part-2375-map-watch/README.md).

Part 2374 checks self sends before tail calls and timed receives. [Validation](validation/part-2374-send-continuations/README.md).

Part 2373 checks returning a state field after sending the other field to a saved recipient. [Validation](validation/part-2373-product-sends/README.md).

Part 2372 checks pair lifetimes across calls following recursive receive loops and timeout exits. [Validation](validation/part-2372-receive-product-returns/README.md).

Part 2371 compares fresh-reference receives, including retention of earlier unmatched messages. [Validation](validation/part-2371-projected-replies/README.md).

Part 2370 checks arithmetic on a transient length in the presence of a call frame. [Validation](validation/part-2370-measured-arguments/README.md).

Part 2369 checks constant bindings across terminal case branches and guarded bodies. [Validation](validation/part-2369-dominating-literals/README.md).

Part 2368 checks RAM file open and failure paths. [Validation](validation/part-2368-protected-resources/README.md).

Part 2367 checks RAM file vector writes. [Validation](validation/part-2367-indexed-conversion/README.md).

Part 2366 checks RAM file vector reads. [Validation](validation/part-2366-reversed-pairs/README.md).

Part 2365 checks RAM file response decoding. [Validation](validation/part-2365-prefix-columns/README.md).

Part 2364 checks RAM file selective receives. [Validation](validation/part-2364-mailbox-paths/README.md).

Part 2363 checks RAM file opening modes. [Validation](validation/part-2363-paired-masks/README.md).

Part 2362 checks RAM file position normalization. [Validation](validation/part-2362-normalized-fields/README.md).

Part 2361 checks RAM file sequential and positional I/O. [Validation](validation/part-2361-reply-retries/README.md).

Part 2360 checks RAM file read, write and content queries. [Validation](validation/part-2360-bounded-requests/README.md).

Part 2359 checks RAM file advice and allocation. [Validation](validation/part-2359-projected-binaries/README.md).

Part 2358 checks private appends across selective receive. [Validation](validation/part-2358-receive-accumulator/README.md).

Part 2357 checks protected returns and rethrow behavior. [Validation](validation/part-2357-protected-values/README.md).

Part 2356 checks type joins and register-only tail argument cycles. [Validation](validation/part-2356-guarded-inputs/README.md).

Part 2355 checks branch order and live argument preservation. [Validation](validation/part-2355-column-branches/README.md).

Part 2354 checks record tests, constant exits and key lookup. [Validation](validation/part-2354-record-selector/README.md).

Part 2353 checks shared tag results and distinct failure exits. [Validation](validation/part-2353-tag-returns/README.md).

Part 2352 checks side-effect ordering and tuple-field lifetimes in closures. [Validation](validation/part-2352-live-projections/README.md).

Part 2351 checks cons and nil failure edges across retries and a fold. [Validation](validation/part-2351-cons-branches/README.md).

Part 2350 checks the first extraction region, recursive boundary and final stack use. [Validation](validation/part-2350-field-destinations/README.md).

Part 2349 checks field reads from a tuple retained by a later call. [Validation](validation/part-2349-retained-tuple-arguments/README.md).

Part 2348 checks delayed argument projections through constructors and callbacks. [Validation](validation/part-2348-delayed-call-fields/README.md).

Part 2347 checks projection after calls and equivalent boolean branches for list construction. [Validation](validation/part-2347-projected-closure-inputs/README.md).

Part 2346 checks live widths and result registers for nested shifts with bitwise operators. [Validation](validation/part-2346-bitwise-result-registers/README.md).

Part 2345 applies checked integer bounds across distinct guard exits and orders record tests per argument. [Validation](validation/part-2345-guard-entry-order/README.md).

Part 2344 reuses incoming tuple registers through consecutive stack spills and reads a saved tuple field before outgoing parallel copies. [Validation](validation/part-2344-copied-tuple-arguments/README.md).

Part 2343 retains send order in recursive list comprehensions while discarding unused output cells. [Validation](validation/part-2343-list-send-effects/README.md).

Part 2342 retains a checked tuple across linear calls and delays field reads until argument or pair construction. [Validation](validation/part-2342-tuple-projection-lifetimes/README.md).

Part 2341 applies private map proofs to entry projections and trims dead stack inputs after their final read. [Validation](validation/part-2341-recursive-map-inputs/README.md).

Part 2340 handles private and external tail exits before allocation, covered boolean guards and a checked list argument copied on either side of allocation. [Validation](validation/part-2340-frameless-guard-inputs/README.md).

Part 2339 schedules independent tuple fields before tail argument permutation. [Validation](validation/part-2339-independent-tail-fields/README.md).

Part 2338 follows record shapes through private cycles and requires agreement across normal and exceptional returns. [Validation](validation/part-2338-record-callers/README.md).

Part 2337 supports closure selection after a proved private option fold, with temporary roots below the saved arguments. [Validation](validation/part-2337-selected-closures/README.md).

Part 2336 supports guard alternatives before signed slice calls and private tuple state updates. [Validation](validation/part-2336-signed-slice-options/README.md).

Part 2335 supports position and pair cursors over binary slices with conservative entry facts. [Validation](validation/part-2335-slice-producers/README.md).

Part 2334 supports register-only list folds into binary accumulators and a closed private seed under try. [Validation](validation/part-2334-writable-binary-folds/README.md).

Part 2333 supports protected calls preserving the original arguments, tuple reconstruction, literal call suffixes and guarded mode dispatch. [Validation](validation/part-2333-protected-arguments/README.md).

Part 2332 supports fixed-width byte lookups, a captured integer offset and a private remainder consumer under closed call-site proofs. [Validation](validation/part-2332-fixed-binary-generators/README.md).

Part 2331 covers explicit inlining inside comprehensions. binary still differs in 18 reference functions. [Validation](validation/part-2331-inline-generators/README.md).

Part 2330 aligns all 37 megaco_binary_term_id_gen functions and the full file. Behavior evidence covers the reported examples. [Validation](validation/part-2330-protected-zip-loops/README.md).

Part 2329 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2329-protected-cursor-joins/README.md).

Part 2328 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2328-retained-tuple-appends/README.md).

Part 2327 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2327-partitioned-cons-rows/README.md).

Part 2326 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2326-masked-list-cursors/README.md).

Part 2325 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2325-tagged-list-continuations/README.md).

Part 2324 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2324-caught-reason-selection/README.md).

Part 2323 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2323-counted-head-selection/README.md).

Part 2322 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2322-measured-call-arguments/README.md).

Part 2321 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2321-forwarded-length-bounds/README.md).

Part 2320 aligns more megaco_binary_term_id_gen functions. The complete image still differs. [Validation](validation/part-2320-measured-list-offsets/README.md).

Part 2319 aligns pubkey_ocsp match_single_response/4. All 34 functions and the complete image match. Only the documented behavior was exercised. [Validation](validation/part-2319-eager-predicate-loops/README.md).

Part 2318 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2318-tuple-list-dispatch/README.md).

Part 2317 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2317-nested-maybe-results/README.md).

Part 2316 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2316-maybe-list-continuations/README.md).

Part 2315 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2315-sibling-closure-lists/README.md).

Part 2314 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2314-delayed-record-reads/README.md).

Part 2313 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2313-closed-guard-directions/README.md).

Part 2312 aligns more pubkey_ocsp functions. The complete image still differs. [Validation](validation/part-2312-literal-record-fields/README.md).

Part 2311 aligns ttb_et collect_return_info/3. All 32 functions and the complete image match. Only the documented behavior was exercised. [Validation](validation/part-2311-record-stack-joins/README.md).

Part 2310 aligns ttb_et calltrace_filter/4. The complete image still differs. [Validation](validation/part-2310-record-callback-dispatch/README.md).

Part 2309 aligns two ttb_et functions. The complete image still differs. [Validation](validation/part-2309-captured-receive-tails/README.md).

Part 2308 aligns two ttb_et functions. The complete image still differs. [Validation](validation/part-2308-projected-record-pairs/README.md).

Part 2307 aligns two ttb_et functions. The complete image still differs. [Validation](validation/part-2307-nested-tagged-alternatives/README.md).

Part 2306 aligns three ttb_et functions. The complete image still differs. [Validation](validation/part-2306-tuple-result-flow/README.md).

Part 2305 aligns ttb_et mfa/3 and both label dispatchers plus beam_ssa_type update_tuple_type/3. The complete image still differs. [Validation](validation/part-2305-trimmed-arguments/README.md).

Part 2304 aligns four ttb_et callbacks. The complete image still differs. [Validation](validation/part-2304-tuple-field-lists/README.md).

Part 2303 aligns sys_core_alias pre/2. All 24 functions and the complete image match. Only the documented behavior was exercised. [Validation](validation/part-2303-guarded-state-traversal/README.md).

Part 2302 aligns sys_core_alias def/1. The complete image still differs. [Validation](validation/part-2302-reported-callbacks/README.md).

Part 2301 aligns sys_core_alias ntk_1/4. The complete image still differs. [Validation](validation/part-2301-depth-walk/README.md).

Part 2300 aligns sys_core_alias post/2. The complete image still differs. [Validation](validation/part-2300-nested-state-fallback/README.md).

Part 2299 aligns sys_core_alias get_pattern_keys/2 and alias_pattern_keys/2. The complete image still differs. [Validation](validation/part-2299-recursive-record-visitors/README.md).

Part 2298 aligns sys_core_alias sub_cache_nodes/3 and new_var_name/2. The complete image still differs. The extra key_cache fixture retains reuse across a forwarding function where OTP infers inplace. [Validation](validation/part-2298-record-map-lifetimes/README.md).

Part 2297 aligns sys_core_alias put_pattern_keys/2. The complete image still differs. [Validation](validation/part-2297-fold-remainder/README.md).

Part 2296 aligns sys_core_alias sub_add_keys/2 and its anonymous callback. The complete image still differs. [Validation](validation/part-2296-map-fold-edges/README.md).

Part 2295 aligns sys_core_alias sub_take_keys/2 and sub_fold/2. The complete image still differs. [Validation](validation/part-2295-record-products/README.md).

Part 2294 aligns sys_core_alias sub_take_keys/3, nodes_to_alias/5 and sub_unfold/1. The complete image still differs. [Validation](validation/part-2294-take-edges/README.md).

Part 2293 aligns the function inventory of sys_core_alias under release inlining. The complete image still differs. [Validation](validation/part-2293-release-inlining/README.md).

Part 2292 aligns edoc_macros link_macro/3 and expand_macro_def/6. All 25 functions and the complete image match. Only the documented behavior was exercised. [Validation](validation/part-2292-joined-projections/README.md).

Part 2291 aligns edoc_macros std_macros/1 and throw_error/2. The complete image still differs. [Validation](validation/part-2291-callback-tables/README.md).

Part 2290 aligns edoc_macros expand_macro/5, check_defs/1 and expand_tags/4. The complete image still differs. [Validation](validation/part-2290-tagged-streams/README.md).

Part 2289 aligns edoc_macros expand_tag/5, macro_content/2, expand_tags/3 and version_macro/3. The complete image still differs. [Validation](validation/part-2289-retained-call-arguments/README.md).

Part 2288 aligns edoc_macros expand/5 and macro_content/4. The complete image still differs. [Validation](validation/part-2288-nested-character-scans/README.md).

Part 2287 aligns edoc_macros macro_name/3, macro_name_1/3 and macro_name_2/3. The complete image still differs. [Validation](validation/part-2287-guarded-character-scans/README.md).

Part 2286 aligns ct_gen_conn handle_call/3 and handle_info/2. All 38 functions and the complete image match. Only the documented behavior was exercised. [Validation](validation/part-2286-state-dispatch/README.md).

Part 2285 aligns ct_gen_conn init/1. The complete image still differs. [Validation](validation/part-2285-protected-record-updates/README.md).

Part 2284 aligns ct_gen_conn do_start/4. The complete image still differs. [Validation](validation/part-2284-guarded-replies/README.md).

Part 2283 aligns ct_gen_conn reconnect/1 and terminate/2. The complete image still differs. [Validation](validation/part-2283-record-exits/README.md).

Part 2282 aligns ct_gen_conn do_start/1, gen_call/3 and rc/2. The complete image still differs. [Validation](validation/part-2282-protected-choices/README.md).

Part 2281 aligns ct_gen_conn do_within_time/4, its lifted callback, down/4 and rc/3. The complete image still differs. [Validation](validation/part-2281-signal-choices/README.md).

Part 2280 aligns ct_gen_conn call/3. The complete image still differs. [Validation](validation/part-2280-monitored-return/README.md).

Part 2279 aligns ct_gen_conn opt/2 and log/2. The complete image still differs. [Validation](validation/part-2279-option-rows/README.md).

Part 2278 aligns diameter_dist handle_cast/2 and handle_info/2. All 37 functions and the complete 14,656-byte image match. Only the documented behavior was exercised. [Validation](validation/part-2278-tagged-effects/README.md).

Part 2277 aligns diameter_dist session_id/2 and split/3. The complete image still differs. [Validation](validation/part-2277-counted-tails/README.md).

Part 2276 aligns diameter_dist route_session/2 and default/4. The complete image still differs. [Validation](validation/part-2276-checked-carriers/README.md).

Part 2275 aligns diameter_dist init/1 and its mapper. The complete image still differs. [Validation](validation/part-2275-delayed-input-products/README.md).

Part 2274 aligns diameter_dist dispatch/3 and node_of_session_id/2. The complete image still differs. [Validation](validation/part-2274-list-apply-alternatives/README.md).

Part 2273 aligns diameter_dist hash/2, hash/3, its callback and choose/3. The complete image still differs. [Validation](validation/part-2273-captured-reductions/README.md).

Part 2272 aligns eunit_server server_command/3. The complete eunit_server image now matches. [Validation](validation/part-2272-variant-continuations/README.md).

Part 2271 aligns eunit_server main/1. The complete image still differs. [Validation](validation/part-2271-receive-route-columns/README.md).

Part 2270 aligns eunit_server server_start/2. The complete image still differs. [Validation](validation/part-2270-protected-tail-entry/README.md).

Part 2269 aligns eunit_server auto_super/2 and ensure_started/2. The complete image still differs. [Validation](validation/part-2269-spawn-wait-lifetimes/README.md).

Part 2268 aligns eunit_server start_job/4 and is_watched/2. The complete image still differs. [Validation](validation/part-2268-record-use-order/README.md).

Part 2267 aligns eunit_server dequeue/1, auto_test_done/1 and handle_done/2. The complete image still differs. [Validation](validation/part-2267-nested-variant-rows/README.md).

Part 2266 aligns eunit_server command/2. The complete image still differs. [Validation](validation/part-2266-guarded-effect-joins/README.md).

Part 2265 aligns eunit_server command_wait/3. The complete image still differs. [Validation](validation/part-2265-receive-columns/README.md).

Part 2264 aligns eunit_server watch_regexp/3. The complete image still differs. [Validation](validation/part-2264-projected-pair-exits/README.md).

Part 2263 aligns eunit_server match_any/2 and two dictionary list entry paths. Both files still differ. [Validation](validation/part-2263-list-column-lifetimes/README.md).

Part 2262 aligns two queue updates in eunit_server. The complete image still differs. [Validation](validation/part-2262-shared-record-continuations/README.md).

Part 2261 aligns eunit_server watch insertion and deletion. The complete image still differs. [Validation](validation/part-2261-tagged-field-updates/README.md).

Part 2260 covers retained inputs and tuple construction on diameter_dist and eunit_server. Both complete images still differ. [Validation](validation/part-2260-retained-tuple-roots/README.md).

Part 2259 aligns diameter_dist abcast/1 and verifies five constructor paths. Conditional frames remain open. [Validation](validation/part-2259-saved-constructor-inputs/README.md).

Part 2258 covers terminal dictionary and map lookups. Three more functions in diameter_dist match, its complete file still differs. [Validation](validation/part-2258-terminal-lookups/README.md).

Part 2257 matches xmerl_eventp byte for byte. Windows ERTS checks cover stream and SAX input, including a document longer than two chunks. No new registered MFAs. [Validation](validation/part-2257-offset-scans/README.md).

Part 2256 checks shared option construction on xmerl_eventp and an independent fixture. Its complete image still differs. [Validation](validation/part-2256-callback-options/README.md).

Part 2255 checks continuation and table callbacks on xmerl_eventp and an independent fixture. Its complete image still differs. [Validation](validation/part-2255-continuation-rows/README.md).

Part 2254 checks option construction and callbacks on xmerl_eventp and an independent fixture. Its complete image still differs. [Validation](validation/part-2254-guarded-streams/README.md).

Part 2253 matches diameter_sync byte for byte. Windows ERTS checks cover its callbacks and queue lifecycle. No new registered MFAs. [Validation](validation/part-2253-correlated-dispatch/README.md).

Part 2252 checks dynamic application in a fixture and removal of queued requests on diameter_sync. Its complete image still differs. [Validation](validation/part-2252-counted-transfers/README.md).

Part 2251 checks timer and queue behavior in a fixture and ETS lookups on diameter_sync. Its complete image still differs. [Validation](validation/part-2251-deferred-transfers/README.md).

Part 2250 checks ETS lookups and queue operations on diameter_sync. Its complete image still differs. [Validation](validation/part-2250-closed-result-edges/README.md).

Part 2249 matches tls_record_1_3 in all bytes with 21/21 normalized functions and local record probes. [Validation](validation/part-2249-binary-state-choices/README.md).

Part 2248 checks nested state transitions with shared reads and separate call frames. The complete tls_record_1_3 image still differs. [Validation](validation/part-2248-shared-state-writes/README.md).

Part 2247 checks normal, suppressed and caught effects with paired local probes. The complete tls_record_1_3 image still differs. [Validation](validation/part-2247-protected-effects/README.md).

Part 2246 checks accepted early data and threshold failures with local record round trips. The complete tls_record_1_3 image still differs. [Validation](validation/part-2246-variant-map-transfers/README.md).

Part 2245 checks threshold errors and nested map updates after a local call. The complete tls_record_1_3 image still differs. [Validation](validation/part-2245-nested-map-transfers/README.md).

Part 2244 checks independently bound names and outer matches. The complete tls_record_1_3 image still differs. [Validation](validation/part-2244-private-bindings/README.md).

Part 2243 checks repeated padding and the exact size boundary. The complete tls_record_1_3 image still differs. [Validation](validation/part-2243-shared-prefix/README.md).

Part 2242 checks dynamic prefix lengths, integer masks, and badmatch precedence. The complete tls_record_1_3 image still differs. [Validation](validation/part-2242-dynamic-suffix/README.md).

Part 2241 checks plaintext header bytes and sequence numbers. The complete tls_record_1_3 image still differs. [Validation](validation/part-2241-measured-list-folds/README.md).

Part 2240 checks map failure order before size calls. The complete tls_record_1_3 image still differs. [Validation](validation/part-2240-map-continuations/README.md).

Part 2239 checks the public plaintext alert path and independent size arithmetic. The complete tls_record_1_3 image still differs. [Validation](validation/part-2239-clamped-sizes/README.md).

Part 2238 checks failed and oversized size guards. The complete pubkey_ocsp image still differs. [Validation](validation/part-2238-guarded-sizes/README.md).

Part 2237 matches the complete megaco_messenger_misc release image, with focused ERTS checks on guarded selection and callback effects. [Validation](validation/part-2237-measured-products/README.md).

Part 2236 checks list and counter proofs through a protected callback. megaco_messenger_misc still differs as a file. [Validation](validation/part-2236-caught-list-folds/README.md).

Part 2235 checks record field guards, catch and open tuple fallback. megaco_messenger_misc still differs as a file. [Validation](validation/part-2235-guarded-record-alternatives/README.md).

Part 2234 checks checked record forwarding and unchecked exported inputs. megaco_messenger_misc still differs as a file. [Validation](validation/part-2234-forwarded-record-updates/README.md).

Part 2233 checks index order and separate lifetimes in nonempty recursive list traversal. megaco_messenger_misc still differs as a file. [Validation](validation/part-2233-numbered-list-branches/README.md).

Part 2232 checks protected dynamic calls with guarded pair returns and local error effects. The complete megaco_messenger_misc image still differs. [Validation](validation/part-2232-caught-pairs/README.md).

Part 2231 checks the local result tag set and preserves a third-tag failure. The complete megaco_messenger_misc image still differs. [Validation](validation/part-2231-tagged-transfers/README.md).

Part 2230 checks record carriers before reuse in protected calls and preserves the badrecord and badmatch operands. [Validation](validation/part-2230-record-carriers/README.md).

Part 2229 projects nested results into outgoing registers where prior inputs are dead. Three release modules still differ in other functions. [Validation](validation/part-2229-outgoing-tuples/README.md).

Part 2228 restored the SNMP list frame and kept the handler tag separate from call arguments. [Validation](validation/part-2228-live-entry-copies/README.md).

Part 2227 matches the complete diameter_reg release image. Registration, notifications and process death were exercised on Windows OTP. [Validation](validation/part-2227-partitioned-replies/README.md).

Part 2226 reuses consumed stack slots on normal and exceptional cleanup paths. The containing release file still differs. [Validation](validation/part-2226-protected-record-folds/README.md).

Part 2225 reserves heap space for tuple and list construction together with a local callback. The containing release file still differs. [Validation](validation/part-2225-projected-callbacks/README.md).

Part 2224 preserves the list head across message construction. The containing release file still differs. [Validation](validation/part-2224-cons-send-inputs/README.md).

Part 2223 preserves a proven boolean across an optional call. The containing release file still differs. [Validation](validation/part-2223-comparison-effects/README.md).

Part 2222 allows in-place record updates after proving ownership at all private call sites. The release file still differs. [Validation](validation/part-2222-record-transfers/README.md).

Part 2221 reduces temporary X registers in call and list setup. The affected whole files still differ. [Validation](validation/part-2221-short-lived-call-results/README.md).

Part 2220 retains pair information across closure creation and keeps the original registers live into the first projection. Both affected whole files still differ. [Validation](validation/part-2220-captured-pair-facts/README.md).

Part 2219 orders stack arguments at framed calls. Whole-file totals remain unchanged. [Validation](validation/part-2219-stack-call-scheduling/README.md).

Part 2218 lowers map defaults and delays frame allocation past literal selection. The affected whole file still differs. [Validation](validation/part-2218-record-map-folds/README.md).

Part 2217 schedules record projections and conditional updates. The affected whole file still differs. [Validation](validation/part-2217-record-fold-branches/README.md).

Part 2216 schedules argument cycles from their lowest destination. Affected whole files still differ. [Validation](validation/part-2216-tail-copy-cycles/README.md).

Part 2215 schedules recursive filters with invariant arguments. The affected whole file still differs. [Validation](validation/part-2215-captured-filter-frames/README.md).

Part 2214 extracts recursive helpers for nested map traversals. The affected whole file still differs. [Validation](validation/part-2214-nested-map-generators/README.md).

Part 2213 matches two additional closure sequences. The three affected whole files still differ. [Validation](validation/part-2213-entry-closure-arguments/README.md).

Part 2212 matches three additional final stack argument sequences. All three whole files still differ. [Validation](validation/part-2212-last-stack-argument/README.md).

Part 2211 matches 31/31 functions of xmerl_uri. Its full Windows release BEAM matches. [Validation](validation/part-2211-pair-case-continuations/README.md).

Part 2210 matches 26/31 functions of xmerl_uri. Its full BEAM still differs. [Validation](validation/part-2210-private-state-scans/README.md).

Part 2209 matches 22/31 functions of xmerl_uri. Its full BEAM still differs. [Validation](validation/part-2209-projected-tail-calls/README.md).

Part 2208 matches 17/31 functions of xmerl_uri. Its full BEAM still differs. [Validation](validation/part-2208-ordered-scan-guards/README.md).

Part 2207 retains 25/48 whole candidate files and all 802 controls. Six additional modules still differ. [Validation](validation/part-2207-masked-input-ranges/README.md).

Part 2206 matches the complete diameter_types BEAM. Two native probe pairs cover selected successful conversions and failures. [Validation](validation/part-2206-dynamic-segments/README.md).

Part 2205 matches 20/25 functions of diameter_types. Its full BEAM still differs. [Validation](validation/part-2205-closed-scalar-domains/README.md).

Part 2204 compares selected binary, callback and local message behavior. All four affected release files still differ. [Validation](validation/part-2204-fixed-codec-positions/README.md).

Part 2203 matches erl_kernel_errors byte for byte and verifies selected diagnostics and a separate source program on Windows ERTS. [Validation](validation/part-2203-checked-product-dispatch/README.md).

Part 2202 verifies selected diagnostics, pending lambda calls and a synthetic program. Both affected release images remain different. [Validation](validation/part-2202-guarded-type-proofs/README.md).

Part 2201 matches 1120/1649 normalized functions on 48 candidates. Six Windows ERTS pairs pass selected behavior checks. [Validation](validation/part-2201-checked-list-producers/README.md).

Part 2200 matches 22/48 candidates and 802/802 controls. megaco_tcp remains different at 33/49 normalized functions. Seven Windows ERTS pairs passed. [Validation](validation/part-2200-record-guard-forwarding/README.md).

Part 2199 matches 1084/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2199-protected-callback-selection/README.md).

Part 2198 matches 1077/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2198-selected-call-lifetimes/README.md).

Part 2197 matches 1067/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2197-guarded-effect-ranges/README.md).

Part 2196 matches 1051/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2196-list-entry-lifetimes/README.md).

Part 2195 matches 1032/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover six pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2195-filtered-call-frames/README.md).

Part 2194 matches 1016/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover six pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2194-checked-list-producers/README.md).

Part 2193 matches 987/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The release probe covers local paths only. Inlining budgets remain approximate. [Validation](validation/part-2193-protected-receive-edges/README.md).

Part 2192 matches 971/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The map fold keeps open entry checks. Inlining budgets remain approximate. [Validation](validation/part-2192-keyed-list-guards/README.md).

Part 2191 matches 946/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. The recursive map update requires closed callers. Inlining budgets remain approximate. [Validation](validation/part-2191-cons-arity-dispatch/README.md).

Part 2190 matches 924/1649 normalized functions on 48 candidates and 124/709 on the 12 related paths. ERTS checks include four fixtures and 13 release probes. Inlining budgets remain approximate. [Validation](validation/part-2190-residual-closure-names/README.md).

Part 2189 matches 920/1649 normalized functions on 48 candidates and 384/1185 on the 12 related paths. ERTS checks include one protected-call fixture and 15 release probes. Inlining budgets remain approximate. [Validation](validation/part-2189-protected-entry-values/README.md).

Part 2188 matches 916/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. Recursive field inference tracks a single tuple level. Inlining budgets remain approximate. [Validation](validation/part-2188-guarded-application-calls/README.md).

Part 2187 matches 900/1649 normalized functions on 48 candidates and 331/331 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2187-checked-pair-projections/README.md).

Part 2186 matches 882/1649 normalized functions on 48 candidates and 802/802 control files by bytes. ERTS checks cover four pairs with eight more module metadata probes. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2186-independent-call-inputs/README.md).

Part 2185 matches 878/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover four pairs with eight more module metadata probes. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2185-redundant-branches/README.md).

Part 2184 matches 874/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2184-tagged-call-columns/README.md).

Part 2183 matches 853/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2183-guarded-service-calls/README.md).

Part 2182 matches 838/1649 normalized functions on 48 candidates and 285/285 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2182-stateful-callbacks/README.md).

Part 2181 matches 824/1649 normalized functions on 48 candidates and 514/514 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2181-checked-continuations/README.md).

Part 2180 matches 808/1649 normalized functions on 48 candidates and 290/290 control files by bytes. ERTS checks cover six pairs with stock preloaded compression measured separately. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2180-cleanup-intervals/README.md).

Part 2179 matches 792/1649 normalized functions on 48 candidates and 257/257 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2179-guarded-arguments/README.md).

Part 2178 matches 774/1649 normalized functions on 48 candidates and 802/802 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2178-record-closures/README.md).

Part 2177 matches 746/1649 normalized functions on 48 candidates and 802/802 control files by bytes. ERTS checks cover five pairs. Type proofs, source forms and inlining budgets remain bounded. [Validation](validation/part-2177-length-fields/README.md).

Part 2176 matches 733/1649 reference functions on 48 candidates. Windows ERTS probes cover 14 pairs. The 802 controls preceded the final binary-unit correction. Source forms and inlining budgets remain bounded. [Validation](validation/part-2176-map-mailbox/README.md).

Part 2175 matches 689/689 normalized reference functions on three binary transformers. All 799 controls remain byte-identical. ERTS coverage is bounded to 8 pairs. A separate 48-path diagnostic found 48 different files. Another 516 are unmeasured. Automatic inlining budgets remain approximate. [Validation](validation/part-2175-record-transformations/README.md).

Part 2174 matches 2193/2193 normalized reference functions on three BER codecs. All 796 controls remain byte-identical. ERTS coverage is bounded to 8 pairs. The combined measurements exclude 567 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2174-ber-record-columns/README.md).

Part 2173 matches 201/201 normalized reference functions on three name resolvers. All 793 controls remain byte-identical. ERTS coverage is bounded to 5 pairs. The combined measurements exclude 570 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2173-typed-literal-cases/README.md).

Part 2172 matches 307/307 normalized reference functions on 12 modules. All 781 controls remain byte-identical. ERTS coverage is bounded to 17 pairs. The measurement excludes 573 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2172-forwarded-columns/README.md).

Part 2171 matches 3241/3241 normalized reference functions on three parsers. All 778 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 585 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2171-column-guards/README.md).

Part 2170 matches 5508/5933 normalized reference functions in the 10-path sample. All 773 controls remain byte-identical. ERTS coverage is bounded to 14 pairs. The combined measurements exclude 583 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2170-inline-reductions/README.md).

Part 2169 matches 5271/6348 normalized reference functions in the 14-path sample. All 769 controls remain byte-identical. ERTS coverage is bounded to 17 pairs. The combined measurements exclude 583 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2169-parser-stacks/README.md).

Part 2168 matches 382/1004 normalized reference functions in the 30-path sample. All 767 controls remain byte-identical. ERTS coverage is bounded to 5 pairs. The combined measurements exclude 569 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2168-partition-folds/README.md).

Part 2167 matches 418/1087 normalized reference functions in the 34-path sample. All 763 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 569 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2167-state-columns/README.md).

Part 2166 matches 1808/2477 normalized reference functions in the 33-path sample. All 760 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 573 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2166-ber-cursors/README.md).

Part 2165 matches 513/1182 normalized reference functions in the 37-path sample. All 753 controls remain byte-identical. ERTS coverage is bounded to 13 pairs. The combined measurements exclude 576 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2165-guard-prefixes/README.md).

Part 2164 matches 434/1103 normalized reference functions in the 36-path sample. All 747 controls remain byte-identical. ERTS coverage is bounded to 10 pairs. The combined measurements exclude 583 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2164-terminal-projections/README.md).

Part 2163 matches 1011/1680 normalized reference functions in the 34-path sample. All 743 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 589 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2163-overload-guards/README.md).

Part 2162 matches 825/1494 normalized reference functions in the 34-path sample. All 739 controls remain byte-identical. ERTS coverage is bounded to 7 pairs. The combined measurements exclude 593 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2162-singleton-columns/README.md).

Part 2161 matches 405/1074 normalized reference functions in the 33-path sample. All 736 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 597 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2161-guarded-scans/README.md).

Part 2160 matches 458/1170 normalized reference functions in the 39-path sample. All 730 controls remain byte-identical. ERTS coverage is bounded to 8 pairs. The combined measurements exclude 597 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2160-projected-lists/README.md).

Part 2159 matches 470/1218 normalized reference functions in the 39-path sample. All 192 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The additional historical selection brings coverage to 730/769, leaving 597 paths outside this measurement. Automatic inlining budgets remain approximate. [Validation](validation/part-2159-checked-servers/README.md).

Part 2158 matches 474/1268 normalized reference functions in the 41-path sample. All 190 controls remain byte-identical. ERTS coverage is bounded to 6 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2158-paired-scanners/README.md).

Part 2157 matches 527/1345 normalized reference functions in the 44-path sample. All 187 controls remain byte-identical. ERTS coverage is bounded to 7 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2157-guarded-map-folds/README.md).

Part 2156 matches 573/1435 normalized reference functions in the 47-path sample. All 184 controls remain byte-identical. ERTS coverage is bounded to 7 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2156-map-continuations/README.md).

Part 2155 matches 660/1570 normalized reference functions in the 51-path sample. All 180 controls remain byte-identical. ERTS coverage is bounded to 7 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2155-guarded-projections/README.md).

Part 2154 matches 680/1656 normalized reference functions in the 55-path sample. All 176 controls remain byte-identical. ERTS coverage is bounded to 7 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2154-closure-generators/README.md).

Part 2153 matches 785/1812 normalized reference functions in the 61-path sample. All 170 controls remain byte-identical. ERTS coverage is bounded to 9 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2153-record-matrices/README.md).

Part 2152 matches 902/1998 normalized reference functions in the 68-path sample. All 163 controls remain byte-identical. ERTS coverage is bounded to 12 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2152-ordered-projections/README.md).

Part 2151 matches 981/2169 normalized reference functions in the 76-path sample. All 155 controls remain byte-identical. ERTS coverage is bounded to 15 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2151-checked-dispatch/README.md).

Part 2150 matches 1028/2309 normalized reference functions in the 84-path sample. All 147 controls remain byte-identical. ERTS coverage is bounded to 13 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2150-checked-receivers/README.md).

Part 2149 matches 1198/2558 normalized reference functions in the 96-path sample. All 135 controls remain byte-identical. ERTS coverage is bounded to 15 pairs. The combined measurements exclude 1,135 release paths. Automatic inlining budgets remain approximate. [Validation](validation/part-2149-prefix-guards/README.md).

All 164/164 normalized reference functions and 8/8 full images matched on the Part 2147 residual set. The 135-file confirmation excludes 1,231 paths. ERTS coverage is bounded and inline budget estimates remain approximate. [Validation](validation/part-2148-callback-streams/README.md).

The 15-file residual sample has 212/308 normalized reference functions and 7/15 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2147-closure-rows/README.md).

The 22-file residual sample has 288/475 normalized reference functions and 7/22 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2146-guarded-cursors/README.md).

The 29-file residual sample has 406/668 normalized reference functions and 7/29 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2145-protected-inputs/README.md).

The 37-file residual sample has 414/818 normalized reference functions and 8/37 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2144-protected-folds/README.md).

The 47-file residual sample has 547/1034 normalized reference functions and 10/47 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2143-predicate-closures/README.md).

The 59-file residual sample has 623/1237 normalized reference functions and 12/59 whole files equal. ERTS behavior probes are bounded. The inlining model remains approximate and 1,231 additional release paths were outside this measurement. [Validation](validation/part-2142-guard-branches/README.md).

The 72-file sample has 754/1470 normalized functions and 13/72 whole files equal. Windows ERTS behavior checks are bounded. The release inlining cost model is approximate. A further 1,231 release paths were outside the measurement. [Validation](validation/part-2141-core-guards/README.md).

The Part 2129 scout now matches 48/48 whole images. The collector check covers loading and metadata only. PropEr calls use a local test double. Release-wide compatibility remains open. [Validation](validation/part-2140-list-cursors/README.md).

Eleven more Windows images agree as whole files. ERTS probes for etop and EDoc cover errors only. The selected 48 files do not measure the entire release. [Validation](validation/part-2139-typed-loops/README.md).

Ten more complete images agree with bounded local ERTS probes. EDoc terminal calls use a test double. The XML comparison preserves failures observed on OTP. Full release acceptance remains open. [Validation](validation/part-2138-tuple-matrix/README.md).

Seven additional complete Windows images agree and passed bounded ERTS probes. The QuickCheck callback test uses a test double. The full release remains unverified. [Validation](validation/part-2137-captured-callbacks/README.md).

Four more complete Windows files agree. Local probes cover FTP split state, loader messages, timer records and isolated distribution callbacks. Full release acceptance remains open. [Validation](validation/part-2136-byte-matrix/README.md).

Both complete Windows files rb_format_supp and xmerl_otpsgml agree. FTP behavior matched the split probes, with parse_lines/3 still different. Full release acceptance remains open. [Validation](validation/part-2135-nested-selection/README.md).

Both complete Windows files random and dbg_debugged agree. The debugger probe used a controlled peer. The full Windows corpus remains open. [Validation](validation/part-2134-numeric-state/README.md).

The Windows tls_bloom_filter image and its 13 normalized functions agree. Selected execution paths passed. The random module still differs. The full Windows corpus remains open. [Validation](validation/part-2133-binary-ranges/README.md).

All 19 function bodies and the two complete Windows files ct_hooks_lock and httpd_logger agree. The native probes cover selected state and error routes. The 1,366-path acceptance remains open. [Validation](validation/part-2132-record-projections/README.md).

The direct compiler also matches atomics and raw_file_io in full. ct_hooks_lock has 11/13 matching instruction bodies and still differs at file level. Native execution covers selected paths only. [Validation](validation/part-2131-closed-callbacks/README.md).

The direct emitter now matches tftp_sup and asn1ct_name byte for byte. Six changed modules passed selected ERTS probes. The other 46 scout images still differ. [Validation](validation/part-2130-projection-lifetimes/README.md).

Twelve byte-identical images and selected native contracts are confirmed. A disjoint 48-image scout still differs. The complete release remains open. [Validation](validation/part-2129-connected-windows-gate/README.md).

All 266 normalized functions and all twelve files match in this cohort. Other Windows release paths remain outside this measurement. [Validation](validation/part-2128-source-range-folds/README.md).

The Windows httpd_script_env image matches. The local test covers loopback and two environment formats. TLS interoperability remains untested. [Validation](validation/part-2127-checked-header-folds/README.md).

The Windows diameter_etcp image matches. Local process messaging does not establish multi-node compatibility. [Validation](validation/part-2126-message-dispatch/README.md).

All os_mon bytes match this Windows build. Bounded configuration and failure probes do not cover live monitoring. [Validation](validation/part-2125-guarded-service-calls/README.md).

net_adm matches all bytes in the bounded Windows build. Local host and failure checks do not establish distributed compatibility. [Validation](validation/part-2124-local-result-domains/README.md).

Part 2123 verified selected snmp_app skeleton and failure paths in Windows ERTS. No registered MFA changes. Five images still differ. [Validation](validation/part-2123-closed-list-domains/README.md).

Part 2122 checked scheduler timing, paired samples and failure paths in Windows ERTS. Six images still differ. No registered MFA changes. [Validation](validation/part-2122-utilization-joins/README.md).

Part 2121 verified log_mf_h on selected Windows ERTS file and failure paths. Seven images still differ. No registered MFA changes. [Validation](validation/part-2121-checked-call-results/README.md).

Part 2120 verifies the full xmerl_sax_old_dom file and focused Windows ERTS event sequences. Other behavior remains open. [Validation](validation/part-2120-delayed-record-fields/README.md).

Part 2119 verifies 21/21 asn1ct_func functions and the entire release file. Behavior was sampled with focused generator and dependency checks. [Validation](validation/part-2119-shared-tuple-branches/README.md).

Part 2118 checks discarded callback order and generated output on Windows ERTS. Four asn1ct_func functions still differ. [Validation](validation/part-2118-short-lived-operands/README.md).

Part 2117 verifies all bytes of cprof and its focused ERTS call-count probes. Wider behavior remains open. [Validation](validation/part-2117-recursive-call-lifetimes/README.md).

Part 2116 checks cprof reports at three thresholds and preserves the skip path on incompatible tuple arities. Six cprof sections still differ. [Validation](validation/part-2116-mapped-field-proofs/README.md).

Part 2115 checks filter and pair construction with known cons cells and a mixed unknown input. Active and inactive cprof observations agree on Windows. [Validation](validation/part-2115-cons-element-proofs/README.md).

Part 2114 verifies selected cprof reports with inactive and active counters. Seven sections of the generated file still differ. [Validation](validation/part-2114-sibling-generators/README.md).

Part 2113 covers local ping_list and world_list observations and malformed inputs on Windows. Distributed operation remains unverified. [Validation](validation/part-2113-aliased-entry-lists/README.md).

Part 2112 checks CGI and ESI script elements and selected errors in Windows ERTS. Other functions still differ. [Validation](validation/part-2112-projected-tail-frames/README.md).

Part 2111 verifies selected asn1ct_func output, repeated keys and two error paths on Windows ERTS. The module still differs in six sections. [Validation](validation/part-2111-safe-list-heads/README.md).

Part 2110 checks selected SNMP startup, cprof analysis and scheduler utilization behavior on Windows OTP. All three release images still differ. [Validation](validation/part-2110-closure-argument-lifetimes/README.md).

Part 2109 verifies selected frame liveness rules and Windows ERTS behavior for ASN.1 output and Diameter accept, message delivery and close notification. [Validation](validation/part-2109-owned-heap-trim/README.md).

Part 2108 verifies local result types through tuple projections and rechecks the pinned xmerl DOM and error observations. [Validation](validation/part-2108-atom-through-projection/README.md).

Part 2107 matches the observed xmerl DOM results with absent, default and qualified namespaces and preserves the invalid attribute failure. [Validation](validation/part-2107-keyfind-continuation/README.md).

Part 2106 verifies guarded terminal arithmetic including fallback and badarith and matches four Windows ERTS log index transitions. [Validation](validation/part-2106-guarded-arithmetic-return/README.md).

Part 2105 verifies computed delay-only receive timeout operands and preserves the stack-backed selective timeout. Both scheduler utilization/1 entries and five invalid inputs agree on Windows ERTS. [Validation](validation/part-2105-delay-timeout-register/README.md).

Part 2104 verifies the integer and tuple entries of scheduler utilization/1 and five function_clause inputs on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2104-disjoint-guard-chain/README.md).

Part 2103 verifies scheduler sample tags, utilization formatting and rejected inputs on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2103-numeric-guard-dominance/README.md).

Part 2102 verifies scheduler utilization formatting, arithmetic errors and generator errors on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2102-closed-float-input/README.md).

Part 2101 verifies scheduler sample row shape, order and tags after retaining a shared callback field. The full scheduler image differs. [Validation](validation/part-2101-retained-callback-field/README.md).

Part 2100 verifies the checked tuple accumulator and Windows ERTS scheduler values and rejected tags. The full scheduler image differs. [Validation](validation/part-2100-checked-tuple-leaf/README.md).

Part 2099 verifies the computed scheduler zip rows and tested error ordering on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2099-zipped-row-frame/README.md).

Part 2098 verifies the zero denominator and mixed scheduler sample paths on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2098-frameless-division-closure/README.md).

Part 2097 checks paired tuple rows and the scheduler utilization values and error reasons on Windows ERTS. The full scheduler image differs. [Validation](validation/part-2097-tuple-list-zip/README.md).

Part 2096 verifies callback order for the asn1ct_func generation scenario on Windows ERTS. The full ASN.1 release image differs. [Validation](validation/part-2096-discarded-tuple-effects/README.md).

Part 2095 verifies matched list reuse in the net_adm host-file case and Windows ERTS behavior for found and missing files. The full net_adm release image differs. [Validation](validation/part-2095-matched-list-case-frame/README.md).

Part 2094 verifies the Xmerl namespace end arm, including malformed namespace list and invalid record failures. The full Xmerl release image differs. [Validation](validation/part-2094-direct-checked-record-call/README.md).

Part 2092 verifies a checked tuple accumulator with deferred projections and a positive counter proved from closed local calls. The xmerl_sax_old_dom release file still differs. [Validation](validation/part-2092-direct-deferred-tuple-accumulator/README.md).

Part 2091 verifies whole-file release byte parity for eunit.beam, including the closure digest and metadata. Selected Windows ERTS probes verify list and singleton options, exceptions after try success, closure capture and effect order. [Validation](validation/part-2091-direct-eunit-release/README.md).

Part 2090 verifies selected mailbox behavior for a shared receive dispatcher, including exact bound-key rejection, retention of unmatched messages and finalizer failure on Windows ERTS. [Validation](validation/part-2090-direct-shared-tagged-receive/README.md).

Part 2089 verifies guarded list recursion with a checked dynamic apply before processing the tail. The Windows ERTS probe covers both ordinary inputs and rejection of invalid input. [Validation](validation/part-2089-direct-guarded-cons-recursion/README.md).

Part 2088 verifies the byte equality of the separately measured inet_epmd_tls_socket release image and the existing 35 selected compiler tests. Selected Windows ERTS behavior and exports agree for the four candidates that changed. The twelve-file and 1,366-file acceptance gates remain open. [Validation](validation/part-2088-direct-frame-regressions/README.md).

Part 2087 verifies candidate EUnit event logging and fresh closure calls under Windows ERTS. All twelve direct release files still differ from the installed reference. [Validation](validation/part-2087-direct-checked-receive-call/README.md).

Part 2086 verifies the monitored process, preservation of an unrelated DOWN message, recursive sends and failure on an improper list under Windows ERTS. The full twelve-file byte gate remains open. [Validation](validation/part-2086-direct-checked-cons-effects/README.md).

Part 2085 verifies consecutive and nested receive layout, selected EUnit behavior, and preservation of out-of-order and unmatched messages. Whole-file parity for the twelve direct candidates remains open. [Validation](validation/part-2085-direct-ordered-receives/README.md).

Part 2084 verifies shared tagged dispatch against OTP with an EUnit run and a fixture for a successful tail call, an identity return and the original rejected selector. [Validation](validation/part-2084-direct-tagged-call-cases/README.md).

Part 2083 verifies the selected log rotation, XML parsing, network-administration results and disjoint constructor cases in Windows ERTS. The direct twelve-file byte gate remains open. [Validation](validation/part-2083-direct-constructor-order/README.md).

Part 2082 verifies the checked list join with separate exact instruction, whole-file and Windows ERTS evidence. The selected log index rotation and exact-length list fixtures agree with pinned OTP. [Validation](validation/part-2082-closed-catch-list-joins/README.md).

Part 2081 confirms selected behavior and exports for all seven changed modules in Windows ERTS. Their source-level guard, join and exception cases are also exercised by an isolated oracle fixture. All 12 measured release byte comparisons remain Different. [Validation](validation/part-2081-complex-branch-frames/README.md).

Part 2080 retains the complete normalized net_adm body proof, validates the skipped-field fixture and prepares the final 15 images in Windows ERTS. The cohort retains 12 Different and 3 Equal controls. [Validation](validation/part-2080-dense-branch-projections/README.md).

Part 2079 confirms the complete normalized instructions of net_adm:collect_host_nodes/2, selects nested decision behavior in Windows ERTS, and prepares all 15 measured images. Whole-file acceptance remains open across the 12-module cohort. [Validation](validation/part-2079-direct-branch-frames/README.md).

Part 2078 verifies the corrected XML name-conversion instructions, three exact direct BEAM controls and selected native XML and scheduler behavior. Whole-file differences remain across the 12-module direct cohort. [Validation](validation/part-2078-direct-shared-tuple-frames/README.md).

Part 2077 adds 16 exact file, instruction chunk and native preparation observations across the two scopes. The selected scheduler and XML behavior agrees. [Validation](validation/part-2077-historical-source-witnesses/README.md).

Part 2076 distinguishes twelve direct-emitter byte differences from the passing source-pass controls. The selected direct scheduler and XML callback behavior agrees with Windows OTP. [Validation](validation/part-2076-binding-cost-and-direct-frame-diagnosis/README.md).

Part 2075 records whole-file equality and native preparation for 47 Windows release images, with an exact DETS supervisor callback observation. Compatibility classifications retain their existing scope. [Validation](validation/part-2075-release-corpus-47/README.md).

Part 2074 makes the existing storage rollback test exercise dispatcher rejection and actual owner cleanup. Runtime behavior and registered compatibility retain the Part 2071 evidence scope. [Validation](validation/part-2074-pr144-dispatch-rollback/README.md).

Part 2073 preserves the Monitor645 source identity on Windows checkouts. The managed compatibility classifications and runtime coverage use the Part 2071 evidence. [Validation](validation/part-2073-pr144-windows-source-admission/README.md).

Part 2072 refreshes validation source identities after the ETS regression. Readiness retains 733 registered MFAs and the existing compatibility classifications. [Validation](validation/part-2072-pr144-source-admission/README.md).

Part 2071 verifies the indexed ETS package against the complete managed catalog and the original native and packaging scopes. The registry remains at 733 MFAs, with 180 verified, 514 needing verification and 39 known differences. The native release sample has seven exact images and one preloaded preparation-only case. [Validation](validation/part-2071-ets-connected-regression/README.md).

Part 2070 preserves exact integer ETS key grouping, mixed numeric key semantics and fixation in the selected runtime contracts. Two complete source-built release images match and load. Public exports and classifications stay unchanged. [Validation](validation/part-2070-ets-integer-index/README.md).

Part 2069 adds 16 exact physical BEAM outputs and Windows ERTS preparation results, with selected record expansion and graph execution and rejection cases. Whole-release acceptance continues. [Validation](validation/part-2069-native-release-delta/README.md).

Part 2068 records two exact trial images and matching pinned ERTS exports. The implementation was restored after building the isolated candidate. The unchanged compiler continues the full comparison. [Validation](validation/part-2068-large-root-observation/README.md).

Part 2067 confirms 17 persisted files and their ERTS preparation, with separate Diameter and Merl execution results. The worklist records 670 historical direct paths awaiting a source witness. [Validation](validation/part-2067-updated-ranked-worklist/README.md).

Part 2066 adds an exact qlc_pt comparison, bringing the archived distinct formerly differing files to 148. Seven selected images have native load results from Part 2064. QLC candidate execution waits for the separate saved image. [Validation](validation/part-2066-qlc-retake-and-observation-cost/README.md).

Part 2065 confirms four exact outputs under two GC settings, with matching installed image hashes and native loading for all eight generated files. This comparison changes no compiler algorithms, registered APIs or compatibility classifications. [Validation](validation/part-2065-corpus-gc-and-lanes/README.md).

Part 2064 verifies seven additional complete source-built images and their native admission, with separate beam_dict and ms_transform behavior checks. There are 147 archived distinct source gains relative to the frozen direct comparison. The original qlc_pt file write failed before comparison. [Validation](validation/part-2064-string-transform-witnesses/README.md).

Part 2063 records the full managed test report and the recovered Windows project gate on the frozen compiler package. Registration remains 733 MFAs across 21 modules. Corpus byte equality, native loading and execution results retain their separate scopes. [Validation](validation/part-2063-connected-regression-continuation/README.md).

Part 2062 confirms whole-file equality and pinned ERTS loading on 24 frame families from separate applications. Selected compiler cleanup and XPath tokenization and rejection agree. [Validation](validation/part-2062-frame-family-source-witnesses/README.md).

Part 2061 admits every release input to its source or assembly path. It records fifteen reference section types and the actual source profile options. Byte and execution acceptance remain separate. [Validation](validation/part-2061-source-form-admission-and-residual-map/README.md).

Part 2060 confirms 48 source-built whole-file outputs across the explicit ranked scope. Windows ERTS loads the images and matches exports. Binary TFTP continuation, final data and rejection match the pinned release. [Validation](validation/part-2060-ranked-source-residuals/README.md).

Part 2059 preserves exact direct and source-mode HTTP and assembly controls while taking comparison inputs in manifest order. Windows ERTS prepares both images and checks their scoped exports. [Validation](validation/part-2059-prioritized-corpus-manifests/README.md).

Part 2058 confirms admission profiles for every release image, including the installed assembly input for prim_eval. This inventory measures routes. The whole-file comparison remains a separate gate. [Validation](validation/part-2058-corpus-profiles-and-string-schedule/README.md).

Part 2057 preserves transformed debug forms and reproduces the complete Windows merl_transform and HTTP control images. Selected Merl rewrites and controls, Diameter header queries and LDAP BER outcomes agree with pinned ERTS. [Validation](validation/part-2057-managed-parse-transform-forms/README.md).

Part 2056 confirms both HTTP control images during an isolated indexing experiment. The separate beam_opcodes generated-source control matches whole-file bytes and selected opcode conversions and rejection. [Validation](validation/part-2056-indexed-managed-pass-functions/README.md).

Part 2055 verifies whole-file equality of 52 formerly different direct images using the pinned source passes. Native loading and export observations pass, including two sticky-module retakes. Selected atomics and maps calls produce the same outcomes as the reference. [Validation](validation/part-2055-independent-source-pass-workers/README.md).

Part 2054 confirms the complete maps and httpd_esi images from source passes. Windows OTP agrees on thirteen outcomes and the ordinary loader retains its external-function factory and malformed-input checks. [Validation](validation/part-2054-source-pass-literal-framing/README.md).

Part 2026 restores the 13,088-byte Windows dbg_wx_settings image. Pinned ERTS confirms generated directory workflow results with controlled GUI substitutes. [Validation](validation/part-2026-cold-case-locations/README.md).

Part 2025 restores all 4,276 bytes of Windows dbg_wx_break.beam. Pinned ERTS loads the captured generated image and the changed ETS adapter. Six synthetic native observations also match. [Validation](validation/part-2025-owned-call-frames/README.md).

Part 2022 preserves three exact controls and matches the selected native ETS, DETS and Mnesia storage operations. The eight-file comparison has 3 Equal, 5 Different, zero Unsupported and zero SourceRejected. [Validation](validation/part-2022-dictionary-construction-roots/README.md).

Part 2021 restores the exact Windows OTP 29.1.1 yeccscan image and matches native scanner results. The selected release comparison has 3 Equal, 1 Different, zero Unsupported and zero SourceRejected. [Validation](validation/part-2021-typed-catch-results/README.md).

Part 2020 verifies the reused terminal case contract and its selected, rejected and repeated-binding paths. All 55 scoped Windows release outputs retain their hashes and status. [Validation](validation/part-2020-terminal-case-projections/README.md).

Part 2019 records 31 changed images, three smaller frame-width gaps and one new normalized function match. The final 39-file Windows OTP comparison has 2 Equal, 37 Different, zero Unsupported and zero SourceRejected. [Validation](validation/part-2019-entry-argument-roots/README.md).

Part 2018 measures 12 changing images and five narrower frame size gaps. The 23-file Windows OTP 29.1.1 sample retains 2 Equal, 21 Different, zero Unsupported and zero SourceRejected. Three changed modules match ten pinned native observations and six message effects. [Validation](validation/part-2018-checked-heap-roots/README.md).

Part 2017 validates the focused compiler contracts and native behavior. The uncached 11-image sample retains 2 Equal, 9 Different, 0 Unsupported, and 0 SourceRejected. All nine differing images prepare in ERTS. [Validation](validation/part-2017-pr143-platform-compiler/README.md).

Part 2016 verifies computed map lookup behavior and effects across four original ERTS calls. The synthetic fixture remains Different in whole-image comparison. The four release representatives retain their previous statuses. [Validation](validation/part-2016-pr143-computed-key-trim/README.md).

Part 2015 verifies one byte-equal synthetic map join fixture and seven paired OTP executions. Three release representatives retain their measured statuses. The baseline computed lookup behavior gap remains open. [Validation](validation/part-2015-pr143-map-join-registers/README.md).

Part 2014 verifies two byte-equal synthetic images and 14 paired ERTS calls. Three tested release files remain Different with unchanged generated bytes. [Validation](validation/part-2014-pr143-tagged-tail-and-singletons/README.md).

Part 2013 verifies seven paired ERTS outcomes and one byte-equal synthetic native fixture. The selected release scope remains one Equal and five Different. [Validation](validation/part-2013-pr143-boolean-and-native-entry/README.md).

Part 2012 verifies ordered map retries and five installed release load preparations. Its five selected release modules remain Different. The full release ledger is historical. [Validation](validation/part-2012-pr143-map-intersection/README.md).

Part 2011 verifies both byte equality and four paired ERTS calls for the synthetic external leaf-tail module. The release corpus ledger and runtime registry retain their prior evidence. [Validation](validation/part-2011-pr143-record-list-tail/README.md).

Part 2010 verifies the closure-order fixture against pinned OTP. Release parity measurements and runtime registry classifications keep their prior evidence. [Validation](validation/part-2010-pr143-lambda-table-order/README.md).

Part 2009 restores known client_server equality and the registered whole-module and release image checks. The remaining platform failures and the full release ledger retain separate acceptance. [Validation](validation/part-2009-pr143-platform-retake/README.md).

Part 2008 verifies the pinned tuple literal fixture and the whole-module component case. The 25 remaining observed compiler failures and eight Different release representatives retain their separate acceptance status. [Validation](validation/part-2008-pr143-compiler-fixture-check/README.md).

Part 2007 verifies the captured callback failure ordinal through the existing controls. Prepared-map raw stack and compiler layout differences remain. The release byte ledger uses the prior measured 539 of 1,366. [Validation](validation/part-2007-pr143-checkout-recovery/README.md).

Part 2006 restores scoped compiler behavior, labels and source admissions. The release whole-file ledger still uses the last measured 539 of 1,366. Current full regressions and corpus acceptance remain open. [Validation](validation/part-2006-pr143-source-admission/README.md).

Local Part 2005 verifies source closure and project compilation. The 60-case harness records two open BEAM compiler differences. The observed whole-file ledger remains 539 of 1,366. [Evidence](validation/part-2005-publication-source-closure/README.md).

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

Local Part 1990 records 539 observed byte-identical Windows OTP 29.1.1 images. Changed files in the latest scoped comparison prepared in OTP. Released execution and normalized instruction checks are recorded separately. Complete acceptance remains pending. [Local evidence](validation/part-1990-local-parity/README.md).

Part 1989 preserves 513 exact Windows release images across the complete linked repository checks. [Repository evidence](validation/part-1989-repository-gate/README.md).

The fresh Part 1989 release records 513 Equal, 853 Different, 0 Unsupported, 0 SourceRejected. It adds 48 complete normalized function bodies. [Evidence](validation/part-1989/README.md).

Part 1988 passed the linked repository gate. No MFA classifications were advanced. [Repository evidence](validation/part-1988-repository-gate/README.md).

The fresh Part 1988 release records 513 Equal, 853 Different, 0 Unsupported, 0 SourceRejected, with 17 normalized gains and 0 losses. [Evidence](validation/part-1988/README.md).

The fresh Part 1987 release records 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected, with 63 normalized gains and 0 losses. [Evidence](validation/part-1987/README.md).

Part 1986 recorded 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected. Its whole-module and instruction results are measured independently. [Evidence](validation/part-1986/README.md).

Part 1985 retained 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected, with six additional normalized bodies and one exact raw-capture allocation vector. [Evidence](validation/part-1985/README.md).

The Part 1983 linked source passed all 10,383 managed cases and required local validation. The release still has 854 bytewise differences. [Repository evidence](validation/part-1983-repository-gate/README.md).

Part 1984 retained 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected and measured two pinned physical frame improvements. [Evidence](validation/part-1984/README.md).

Part 1983 measured 512 Equal, 854 Different, 0 Unsupported, 0 SourceRejected across the pinned Windows release. [Evidence](validation/part-1983/README.md).

Part 1982 compiler evidence is complete for its scope. The integrated repository attempt stopped with two runtime lifecycle failures. [Repository attempt](validation/part-1982-repository-failure/README.md).

Part 1982 measured 512 Equal, 854 Different, 0 Unsupported and 0 SourceRejected. [Evidence](validation/part-1982/README.md).

Part 1981 measured 512 Equal, 854 Different, 0 Unsupported and 0 SourceRejected across the Windows release. [Evidence](validation/part-1981/README.md).

The uncached Windows release check measured 511 Equal and 855 Different, with no Unsupported or SourceRejected. Source integration and compatibility validation retain their separate scope. [Evidence](validation/part-1980/README.md).

Part 1978 reports 510 Equal and 856 Different. Native observations cover the exact selected outputs and loader behavior remains separate. [Evidence](validation/part-1978/README.md).

Part 1977 measured 510 Equal and 856 Different. Parser frames remain wider in 212 functions and the module readiness scope does not advance. [Evidence](validation/part-1977/README.md).

Part 1976 verifies 510 Equal and 856 Different with zero other raw statuses. Native scope includes call arguments, selector failures, record heads and generator effects. [Evidence](validation/part-1976/README.md).

Part 1965 verifies 508 Equal and 858 Different with zero other raw statuses. Native scope includes Mnesia file effects, checked-record calls, and exact malformed-record stacks. [Evidence](validation/part-1965/README.md).

Part 1964 verifies 508 Equal and 858 Different with zero other raw statuses. Native scope includes Mnesia file effects, checked-record calls, and exact malformed-record stacks. [Evidence](validation/part-1964/README.md).

Part 1963 verifies 508 Equal and 858 Different with zero other raw statuses. Native scope includes guarded decoder failure stacks and shared tagged-entry effects. [Evidence](validation/part-1963/README.md).

Part 1962 verifies 508 Equal and 858 Different with zero other raw statuses. Native scope includes protected megaco calls, Common Test stylesheet initialization and checked wx callbacks. [Evidence](validation/part-1962/README.md).

Part 1961 verifies 508 Equal and 858 Different with zero other raw statuses. Native scope includes protected megaco calls, source stack lines, Common Test retry and wx callbacks. [Evidence](validation/part-1961/README.md).

Part 1960 verifies 507 Equal and 859 Different with zero other raw statuses. Native scope includes BER directive values, Common Test retry and wx callback and initialization behavior. [Evidence](validation/part-1960/README.md).

Part 1959 verifies 506 Equal and 860 Different with zero other raw statuses. Native scope includes BER length cases, transport, and wx. [Evidence](validation/part-1959/README.md).

Part 1958 verifies 506 Equal and 860 Different with zero other raw statuses. Native scope includes BER length cases, transport, and wx. [Evidence](validation/part-1958/README.md).

Part 1957 verifies 506 Equal and 860 Different, with zero Unsupported, SourceRejected and CompilerError. Windows build profiles agree and direct native cases cover BER, wx, scanner and ASN.1 generator behavior. [Evidence](validation/part-1957/README.md).

Part 1956 records 506 provisional Equal and 860 Different, with zero Unsupported, SourceRejected and CompilerError. Pinned Windows ERTS agrees on 1,775 release observations. [Evidence](validation/part-1956/README.md).

Part 1955 records 505 provisional Equal, 859 Different, two CompilerError, zero Unsupported and zero SourceRejected. The source remains at accepted Part 1953. [Evidence](validation/part-1955/README.md).

Part 1954 provisionally records 504 Equal, 862 Different, zero Unsupported and zero SourceRejected. Pinned ERTS accepted all 179 changed images. [Evidence](validation/part-1954/README.md).

Part 1953 records 503 Equal, 863 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover wx events with guarded fallbacks and X400 extension selectors, including malformed inputs. [Evidence](validation/part-1953/README.md).

Part 1952 records 502 Equal, 864 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, Enrollment BER boundaries and pinned public key conversions, including malformed nested records. [Evidence](validation/part-1952/README.md).

Part 1951 records 500 Equal, 866 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, SCTP source-located invalid calls, headless wx event and initialization, and BER terminal selectors. [Evidence](validation/part-1951/README.md).

Part 1950 records 498 Equal, 868 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, Megaco termination IDs, SASL file handlers, and headless XML resource wrapper calls. [Evidence](validation/part-1950/README.md).

Part 1949 records 495 Equal, 871 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, debugger directory choices, wx wrappers, Megaco decoding, selective receive, and ASN.1 record flows. [Evidence](validation/part-1949/README.md).

Part 1948 records 491 Equal, 875 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, headless debugger directory choices, outgoing argument roots and ASN.1 record flows. [Evidence](validation/part-1948/README.md).

Part 1947 records 490 Equal, 876 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, Xmerl scanning, SNMP, headless debugger dialogs and ASN.1 record flows. [Evidence](validation/part-1947/README.md).

Part 1946 records 488 Equal, 878 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, inets request actions, Xmerl markup, Observer HTML and ASN.1 field lifetimes. [Evidence](validation/part-1946/README.md).

Part 1945 records 486 Equal, 880 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover retained release controls, local UDP, Xmerl HTML, SNMP, Mnesia fragment updates and ASN.1 field lifetimes. [Evidence](validation/part-1945/README.md).

Part 1944 records 484 Equal, 882 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover TRACE responses, retained inets and SSH images, SNMP and Erlang form formatting, and binary ASN.1 paths. [Evidence](validation/part-1944/README.md).

Part 1943 records 482 Equal, 884 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover inets, SSH forwarding, UDP sends, regex parsing, Reltool configuration and ASN.1 encoding. [Evidence](validation/part-1943/README.md).

Part 1942 records 480 Equal, 886 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover inets, random state, term formatting, inet parsing, SSH forwarding and ASN.1 field paths. [Evidence](validation/part-1942/README.md).

Part 1941 records 480 Equal, 886 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses, supervisor and action results, XML Schema regex parsing and bounded ASN.1 record defaults. [Evidence](validation/part-1941/README.md).

Part 1940 records 479 Equal, 887 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses and supervision, Erlang and XPath parsing, X400 measurements, local UDP validation and SSH generator stacks. [Evidence](validation/part-1940/README.md).

Part 1939 records 479 Equal, 887 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. Pinned ERTS verifies HEAD responses and supervision, XPath, SNMP logging, and ASN.1 range and stack behavior. All 81 ASN.1 round trips agree, including the four prior Enrollment decode stack differences. [Evidence](validation/part-1939/README.md).

Part 1938 records 478 Equal, 888 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses, XPath parsing, ASN.1 encoders, hexadecimal encoding and URI normalization. Four Enrollment decode stacks remain different. [Evidence](validation/part-1938/README.md).

Part 1937 records 478 Equal, 888 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses, XPath parsing and ASN.1 CHOICE boundaries. [Evidence](validation/part-1937/README.md).

Part 1936 records 478 Equal, 888 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses, XPath parsing and ASN.1 decoding. [Evidence](validation/part-1936/README.md).

Part 1935 records 478 Equal, 888 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HEAD responses, Erlang syntax construction and ASN.1 string encoding. [Evidence](validation/part-1935/README.md).

Part 1934 records 478 Equal, 888 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover inets initialization and routing, make option paths and ASN.1 named bits. [Evidence](validation/part-1934/README.md).

Part 1933 records 477 Equal, 889 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover inets initialization, trace tuple error paths, disk cache writes and ASN.1 decoding. [Evidence](validation/part-1933/README.md).

Part 1932 records 477 Equal, 889 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover counter operations, seeded random bytes and ASN.1 values and errors. [Evidence](validation/part-1932/README.md).

Part 1931 records 476 Equal, 890 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree. The linked native cases cover HTTP chunks, ordered sets, tree sets and ASN.1 values and errors. [Evidence](validation/part-1931/README.md).

Part 1930 records 475 Equal, 891 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree, and linked native cases cover transaction output, counter outcomes and ASN.1 failures. [Evidence](validation/part-1930/README.md).

Part 1929 records 475 Equal, 891 Different, zero Unsupported and zero SourceRejected. Windows build profiles agree, and the linked native cases cover ASN.1 success and error paths, wx, transactions and counters. [Evidence](validation/part-1929/README.md).

The Part 1928 raw comparison retained all 475 complete matches. The linked compiler package remains held because one changed image failed instruction validation. [Held evidence](validation/part-1928/README.md).

Part 1927 records 475 Equal, 891 Different, zero Unsupported and zero SourceRejected. Windows build profiles and linked ex_grid effects agree. [Evidence](validation/part-1927/README.md).

Part 1926 records 474 Equal, 892 Different, zero Unsupported and zero SourceRejected. The Windows input profiles and CMS runtime observations agree with pinned OTP. [Evidence](validation/part-1926/README.md).

Part 1925 records 473 Equal, 893 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. The CRMF and wx witnesses verify linked outcomes. [Evidence](validation/part-1925/README.md).

Part 1924 records 472 Equal, 894 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked OCSP and wx witnesses verify selected outcomes. Restored helper keys and whole file equality stay independently measured. [Evidence](validation/part-1924/README.md).

Part 1923 records 470 Equal, 896 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked ASN.1 and wx witnesses verify selected outcomes. Trace preparation and compiler byte equality remain independently recorded. [Evidence](validation/part-1923/README.md).

Part 1922 records 466 Equal, 900 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked ASN.1, wx and SSH witnesses verify selected results, effects and errors. [Evidence](validation/part-1922/README.md).

Part 1921 records 462 Equal, 904 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked S/MIME, wx and SSH witnesses verify selected results, effects and failures. [Evidence](validation/part-1921/README.md).

Part 1920 records 458 Equal, 908 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked CMS, OCSP, wx and SSH witnesses verify selected results, effects and failures. [Evidence](validation/part-1920/README.md).

Part 1919 records 456 Equal, 910 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Linked PKIX, wx and SSH witnesses verify selected results, effects and failures. [Evidence](validation/part-1919/README.md).

Part 1918 records 453 Equal, 913 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent configuration, PKCS-10 and wx driver witnesses verify selected effects and failures. [Evidence](validation/part-1918/README.md).

Part 1917 records 449 Equal, 917 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent wx callback and ASN.1 witnesses verify selected effects and failures. [Evidence](validation/part-1917/README.md).

Part 1916 records 446 Equal, 920 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent wx event, driver option and bound environment witnesses verify selected effects and failures. [Evidence](validation/part-1916/README.md).

Part 1915 records 443 Equal, 923 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent ASN.1, SNMP and boot callback witnesses verify selected effects, failures and source stacks. [Evidence](validation/part-1915/README.md).

Part 1914 records 439 Equal, 927 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent HTTP and SNMP witnesses verify selected effects and failures. [Evidence](validation/part-1914/README.md).

Part 1913 records 436 Equal, 930 Different, zero Unsupported and zero SourceRejected. All 1,366 effective profiles agree. Independent Megaco and wx witnesses verify selected effects and failures. [Evidence](validation/part-1913/README.md).

Part 1912 records 434 Equal, 932 Different, zero Unsupported and zero SourceRejected. Effective profiles agree for all 1,366 images. Independent ERTS observations cover HTTP ESI, SSH supervisor arguments and generated ASN.1 codecs and factories. [Release evidence](validation/part-1912/README.md).

Part 1911 records 431 Equal, 935 Different, zero Unsupported and zero SourceRejected. Effective profiles agree for all 1,366 images, pinned ERTS prepares all 32 changed images, and independently generated exact outputs reproduce the selected FTP, Diameter and Megaco outcomes. [Release evidence](validation/part-1911/README.md).

Part 1910 yields 428 Equal, 938 Different, zero Unsupported and zero SourceRejected with all 1,366 effective release profiles preserved. Pinned ERTS prepares all 71 changed outputs. Local wx command effects and controlled Megaco socket cleanup agree on the two new exact images. [Release report](validation/part-1910/README.md).

Part 1909 yields 426 Equal, 940 Different, zero Unsupported and zero SourceRejected on Windows OTP 29.1.1. Pinned ERTS prepares 334 ordinary images, runs zstd separately and reproduces the bound Xmerl evaluation and SSH local I/O behavior. [Release report](validation/part-1909/README.md).

Part 1908 yields 424 Equal, 942 Different, zero Unsupported and zero SourceRejected on Windows OTP 29.1.1. Strongly bound native comparisons cover the four new exact files, including inclusive-size and record failure stacks. All 61 incremental outputs prepare in the pinned ERTS. [Evidence](validation/part-1908/README.md).

Part 1907 produces 420 byte-identical release images, 946 Different and no source rejection or unsupported format. The new KEM and SNMP supervisor images preserve native tests and raw metadata. Sixty changed images load in pinned ERTS. The corrected ASN.1 type constraint retains binary size unit eight. [Proof](validation/part-1907/README.md).

Part 1906 reports 418 exact Windows OTP 29.1.1 release images, 948 Different and zero Unsupported or SourceRejected. The two new whole hashes are Debugger and Mnesia Frag Hash. All 45 changed images prepare in pinned ERTS. The source-generated images for both exact files retain the recorded value and error observations. [Native proof](validation/part-1906/native-early-records/receipt.json) · [Raw results](validation/part-1906/README.md).

Part 1905 has 416 byte-identical Windows OTP 29.1.1 images, 950 Different and zero Unsupported or SourceRejected. Remaining raw differences include 950 Code, 902 Line, 851 Type and one Dbgi section. Native execution agrees for Et viewer including its failure line, and for the crypto and zstd on-load checks. [Residuals](validation/part-1905/full-uncached/residual-sections.json) · [Native evidence](validation/part-1905/native-early-records/receipt.json).

Part 1904 has 415 byte-identical Windows release images, 951 Different and zero unsupported or rejected sources. The residual set includes 951 Code, 904 Line, 851 Type and one Dbgi mismatch. CInf, Docs and Meta remain exact across the corpus. The corrected ASN.1 malformed-input cases and Megaco calls agree in pinned ERTS. [Residual chunks](validation/part-1904/full-uncached/residual-sections.json) · [Native evidence](validation/part-1904/native-early-records/receipt.json).

Part 1902 retains 412 exact Windows OTP 29.1.1 files. Across the remaining 954 files, 904 Line, 851 Type and one Dbgi chunks differ. CInf, Docs and Meta are exact across all 1,366. Strong initialization checks pass on the 20 affected typed record modules. Original ERTS prepares or executes all 749 newly changed images. [Raw section inventory](validation/part-1902/full-release/full-uncached/residual-sections.json) · [Native and raw results](validation/part-1902/full-release/README.md).

Part 1898 matches 412 of the 1,366 Windows OTP 29.1.1 release files byte-for-byte. CInf, Docs and Meta are exact for the full corpus. The remaining differences include 954 Code, 912 Line, 853 Type and six Dbgi sections. Windows ERTS confirms the repaired typed record inputs and exact Megaco failure-stack result on their scopes. The generated assembly fallback and debug companion are included in the pinned release profiles. [Corpus](validation/part-1898/full-release/README.md) · [Raw section inventory](validation/part-1898/full-release/full-uncached/residual-sections.json).

Part 1875 retains 410 byte-identical release images. All 75 incremental images prepare, and exact native message witnesses agree. All previous Part 1870 normalized losses restore. Frame width, raw chunk, native runtime and whole-file counts are recorded separately. The complete local 9,830-case regression and configured source and packaged catalog pass. Windows whole-file parity is still partial with 956 differing release images. [Full scope](validation/part-1875/full-uncached/README.md) · [Local gates](validation/part-1875/local-gates/README.md).

Part 1874 verifies 410 byte-identical Windows OTP 29.1.1 release images. Both SCTP send bodies gain normalized equality and the generated inet6_sctp image is byte-identical. Pinned ERTS prepares all 161 images changed from Part 1870 and the native fixture outcomes agree. [Full evidence](validation/part-1874/full-uncached/README.md).

Part 1873 verifies the observer, reltool, et and inets Windows source trace and the projected argument schedules on their declared scopes. The exact relative, in-tree and bootstrap source metadata agrees in 58 additional Dbgi sections. All affected images prepare. [Evidence](validation/part-1873/README.md).

Part 1872 verifies the strict one-qualifier list generator's order, malformed-input reasons and stack lines on the reference and generated BEAMs. Constructor, fun operand and GC controls pass. The 49-file selection retains all byte statuses. [Evidence](validation/part-1872/README.md).

Part 1871 restores the pinned framed local tails, ordinary argument copies and nested SCTP cleanup selector schedules in the selected release images. Native file and synthetic cleanup tests agree. The complete byte-equal count is from Part 1870. [Scoped evidence](validation/part-1871/README.md).

Part 1870 retains 409 byte-identical release files. Pinned ERTS prepares or loads all 406 changed images. Native crypto and tail argument witnesses agree and 88 sections gain raw equality. Twelve normalized function losses remain under correction. [Full evidence](validation/part-1870/full-uncached/README.md).

Part 1865 retains 409 byte-identical release files. Pinned ERTS prepares 355 changed images and loads and executes the changed crypto image with matching hash observations. The full normalized comparison has 36 gains and six tail-wrapper losses. [Full evidence](validation/part-1865/README.md).

The Part 1864 selection restores the source-constrained keyfind annotation and verifies direct local atom-or-tuple return typing at 60 release sites. It retains all eight byte-equal controls and both native fixture pairs agree. [Scoped evidence](validation/part-1864/README.md).

Part 1862 retains 409 byte-identical Windows OTP 29.1.1 files and 957 differences. All 364 changed files prepare in pinned ERTS. Sixty-five functions gain normalized equality and one loses it due to a constrained keyfind result test. Part 1863 verifies tagged fallback, suffix trim, local integer facts and shared receive tails in focused release and native checks. [Full comparison](validation/part-1862/README.md) · [Focused comparison](validation/part-1863/README.md).

Part 1860 restores direct producer argument projections and improves ordinary tuple field list helpers without losing any complete Windows release match. The uncached corpus retains 409/1,366. Pinned ERTS prepares all 82 changed images and reproduces the generated fixture values, errors and ordering. [Evidence](validation/part-1860/README.md).

Part 1858 verifies terminal tuple projection lifetimes and ordinary conditional list helper generation in 73 release images. The generated Mnesia image remains byte-identical, three Megaco helpers have matching typed instructions and native malformed-input stacks, and the SCTP closure reaches the reference frame and tail widths. The complete Windows comparison confirms 409/1,366 whole-file matches, with one Mnesia gain and zero losses. [Evidence](validation/part-1858/README.md).

The full uncached Part 1855 Windows OTP 29.1.1 comparison confirms 408 Equal, 958 Different, 0 Unsupported and 0 SourceRejected. It gains ssh_channel_sup.beam and preserves all previous equal files. All 412 changed images prepare or load in pinned ERTS. The current full .NET regression remains pending. [Evidence](validation/part-1855/README.md).

The full uncached Part 1853 comparison confirms 407 Equal, 959 Different, 0 Unsupported and 0 SourceRejected on Windows OTP 29.1.1. megaco_tcp_sup.beam is the only new exact file. All 471 changed images prepare or load in pinned ERTS. The linked full .NET run passes 9,783 of 9,784 cases. The original Jaro timeout matches the isolated Part 1839 baseline. Canonical readiness retains the previous passed report. [Evidence](validation/part-1853/README.md).

The uncached full Part 1845 comparison reports 406 Equal, 960 Different, 0 Unsupported and 0 SourceRejected on Windows OTP 29.1.1. It adds exact SSL and SNMP images. The pinned ERTS load checks pass for all 351 changed images. The full .NET regression completed with six deadline-related failures and leaves readiness pending. [Evidence](validation/part-1845/README.md).

Part 1840 verifies one additional fully equal Windows release image, ssl_dh_groups, within the 30-module selection. The full-corpus count remains the measurement from Part 1839. [Evidence](validation/part-1840/README.md).

The full uncached Part 1839 corpus retains 404 of 1,366 byte-identical Windows OTP 29.1.1 images. There are zero Unsupported and zero SourceRejected results. ERTS prepares all seven changed files and twelve normalized functions gain equality. [Evidence](validation/part-1839/README.md).

The full uncached Part 1833 corpus retained 404 of 1,366 exact Windows OTP images. Part 1837 recovered the SSL instructions, and Part 1839 recovered the subsequently identified argument placement losses. [Full result](validation/part-1833/README.md) · [SSL retake](validation/part-1837/README.md).

Part 1835 has 7 Equal and 17 Different on its sample with no unsupported or rejected sources. Megaco start_accept_child/2 matches pinned instructions and the three execution observations. [Evidence](validation/part-1835/README.md).

On the Part 1834 sample, 7 images are Equal and 33 are Different. There are zero Unsupported or SourceRejected results. Later complete corpora confirm the same count. [Scope](validation/part-1834/README.md).

Part 1833 has 10 Equal and 34 Different in its Windows sample, with zero Unsupported and zero SourceRejected. The Part 1833 full corpus independently reports 404 byte matches. [Candidate](validation/part-1833/README.md).

Part 1832 reports 404 Equal and 962 Different on the full Windows corpus, with zero Unsupported and zero SourceRejected. ERTS admitted all 578 changed images across batch preparation and ordinary on-load execution. [Evidence](validation/part-1832/README.md).

The Part 1831 Windows release comparison has 402 Equal, 964 Different, zero Unsupported and zero SourceRejected. All 467 changed images were admitted by ERTS through the relevant load path. [Evidence](validation/part-1831/README.md).

Part 1830 adds seven normalized instruction matches and retains the 400 whole-file matches. The guard fallback and errors passed ERTS controls. [Evidence](validation/part-1830/README.md).

Part 1829 adds 45 normalized function matches with zero losses and retains all 400 byte matches. The existing list-closure layout was preserved after correcting pass order. [Evidence](validation/part-1829/README.md).

Part 1828 gains 71 normalized function matches and retains all 400 whole-file matches. ERTS confirms the list forwarding, record error, and transcode controls. [Evidence](validation/part-1828/README.md).

Part 1827 adds two normalized instruction matches. The full-file count stays at 400 of 1,366. Both on-load controls and the ordinary batch preparation checks completed. [Evidence](validation/part-1827/README.md).

Part 1826 removes 89 frames in functions whose pinned counterparts are frameless and adds six normalized instruction matches. The full-file count remains 400 of 1,366. [Evidence](validation/part-1826/README.md).

Part 1825 adds seven normalized instruction matches across six changed BEAM images. ERTS admitted all six. Full-file parity remains 400 of 1,366. [Evidence](validation/part-1825/README.md).

Part 1824 emits frameless code for 106 more functions where OTP has no frame and adds 15 normalized instruction matches. The whole-file count stays at 400 of 1,366. [Evidence](validation/part-1824/README.md).

Part 1823 matches the pinned OTP frame size for a list projection in `dtls_handshake:reassemble_fragments/2`. The changed images passed focused ERTS controls. Full-file parity is measured separately. [Evidence](validation/part-1823/README.md).

Part 1821 retained 400 whole-image byte matches out of 1,366 Windows OTP 29.1.1 release modules. Every module kept its previous equality status. [Validation](validation/part-1821/results.json).

Part611 adds the selectable error_logger backend with all 29 exports. Both backends pass 143 targeted observations and 10 upstream tests. [Publication evidence](validation/error-logger-port-20261105/publication/README.md).

The selectable supervisor backends match the focused OTP 29.1.1 corpus on Windows. Full-suite, distributed, platform and resource coverage remain open. [Validation scope](supervisor-backends.md).

Part604 verifies sys against OTP 29.1.1 in 137 focused observations per backend, including five original testcases and actual file logging. Distributed peers, platform and resource stress, and full Common Test integration remain unverified. [Scope](sys-backends.md).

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


gen_event Part584: all44 non-metadata exports have explicit C#/original BEAM alternatives. Primary105/105 per backend passes; Managed depth3 is104/105 because an upstream zero-timeout assumption races an already queued response. Whole-module/scheduling compatibility remains partial. [Finite evidence](validation/part-584/README.md).

[Part583](validation/part-583/README.md) repairs Windows checkout conversion of the Part582 source freeze. Raw source admission remains strict; no compatibility status is promoted.

[Part582](validation/part-582/README.md) reconciles file PR110 with code main, retains both backend selections and refreshes source/producer identities. Connected validation and final-head hosted CI apply; compatibility classifications remain unchanged.

[Part581](validation/part-581/README.md) repairs PR110 source admission and producer pins; runtime behavior and compatibility classifications are unchanged. Final-head hosted CI remains required.

Part574 consolidates the final Linux descriptor poll source and audits stale branches. Exact-head Linux/original replay, CI, review and merge remain pending; no API/full-contract promotion. See [branch decisions and acceptance gates](validation/part-574/README.md).

Draft Part568 prepares the bulk physical-occurrence runtime patch in a separate PR to main. Ordsets stays6 Verified/15 KnownDifferences; current whole ETF replay remains RED. See [evidence and open acceptance gates](validation/part-568/ordsets-bulk/README.md).

## Current state and sources

The [analysis consumer boot repair](validation/code-testanalysis-ci-20261104/README.md) matches all2463 unchanged original outcomes/stacks locally and in PR114 CI. Remaining layout/main reconciliation and final-head gates do not alter compatibility classifications.

The [file alternative](file-backends.md) retains the original Erlang image beside the 69-export C# surface. Literal extraction preserves pinned values and exception frames. Both implementations match 408 exact focused observations; five independent complete filesystem cycles still fail in each backend because native/provider closure is incomplete. This is not 100% compatibility. See [Part580](validation/part-580/README.md).

The [code backend](validation/code-port-20261104/README.md) retains original Erlang beside69 selectable C# exports (62 library/7 shared native signatures). Both backends match156 complete outcomes and25 lifecycle results;17 connected groups pass. Native JIT capability, full release/docs/platform/resource acceptance remain separate.
- gen_statem has forty selectable exports, with semantic constants for protocol/function/status/format/source/record and validation contracts. [gen_statem publication](validation/gen-statem-port-20261104/README.md) tracks finite focused comparisons; no universal compatibility or ledger promotion is claimed.

- [Downstream CI producer repair](validation/part-577/README.md): reconcile the remaining native/integrated producer identities and monitor completed final-head workflows.

- [Unicode CI repairs](validation/part-576/README.md): linear conversion accumulation, 20 focused groups, retained OTP buffer observations and refreshed source-plan bindings; final-head CI remains the delivery gate.

- [Unicode alternatives](validation/unicode-port-20261104/PUBLICATION.md): complete 22-export C# surface and retained original Erlang; focused validation and prior working-corpus evidence are tracked separately.


- [String integration](validation/string-otp-merge-20261104/README.md): both71-API alternatives retain explicit selection;9706 full tests and separate8522/depth comparisons per backend pass. Source identities and limitations remain explicit; final delivery is tracked in [PR105](https://github.com/develmax/Erlang.Net/pull/105).

The integration also retains accepted main [PR103 native async/cancellation work](validation/part-557/REPORT.md). Its bounded controls and remaining public statistics contracts keep their original scope; [all incoming compatibility records](history/main-103-compatibility/index.md) remain intact. A new combined-source CI report is required before treating the earlier PR102 full report as current.

Current [ordsets verification](ORDSETS_COMPATIBILITY.md) covers all 21 APIs with exact outcomes/stacks/effects and repairs native reverse source frames. Universal acceptance remains open.

Compatibility is baseline-bound and tracked per command. A registered API, a prepared original image, a finite comparison and full contract acceptance are separate claims. Read each source with its revision and recorded limitations.

- [API compatibility index](API_COMPATIBILITY.md): command classifications, complete scopes, ordered evidence and hashes.
- [Module readiness](MODULE_READINESS.md) and [machine-readable readiness](module-readiness.json): generated registration/component snapshot.
- [Compatibility ledger](mfa-compatibility.json): authoritative command records. Rendering documentation does not refresh runtime or source-binding acceptance.
- [Known semantic boundaries](semantic-differences.md): limitations and their history.
- [Backend selection](RUNTIME_LIBRARY_SELECTION.md) and [math backends](math-backends.md): explicit alternatives and scoped comparisons.
- [Remaining work](remaining-work/INDEX.md) and the [active changelog](../CHANGELOG.md): later checkpoints, incomplete gates and delivery evidence.

The sources may represent different checkpoints while work is in progress. Resolve differences against their exact source/report revisions; do not combine stale counters into a new acceptance claim. This documentation split changes no API classification or runtime behavior.

## Baseline and acceptance

The pinned baseline is defined in [reference-baseline.json](../reference-baseline.json). Follow the [architecture decisions](decisions/index.md) and current [project rules](../AGENTS.md). Full compatibility needs the complete supported observable contract and authentic reference evidence; finite local regression or image availability alone is insufficient.

## Historical checkpoints

Every prior paragraph, result, failed attempt and unfinished scope is retained in [ordered compatibility history](history/compatibility/index.md). Old headings labelled current refer to their recorded checkpoint. Put new results in the active changelog and update the owning ledger/report instead of appending historical narratives here.

The [Part569 hosted receipts](validation/part-569/ci-integrated-pins-and-reuse/hosted-results/README.md) retain complete9687 unit results and separately scoped native/async focused gates. The original overall main pipeline is RED; repair-head delivery acceptance remains pending. No ledger status or complete-module credit changes.


Timer PR113: the user explicitly requested a full C# timer port with retained Erlang/BEAM and selectable implementation. This is the overriding authorization for this module; the general pure-OTP policy remains. See [timer backend and review evidence](timer-backends.md).
