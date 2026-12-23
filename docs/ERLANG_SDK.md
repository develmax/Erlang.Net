# Erlang.Net.Sdk on .NET 10

The local SDK builds pure Erlang projects with the repository compiler. The reference release is OTP 29.2.1. The toolchain stays in the SDK package. Published applications reference the runtime and the execution components selected at restore.

For per-module Managed, Clr and Beam dependencies, see [OTP application packages](OTP_PACKAGES.md).

A local ProjectReference and an installed PackageReference use the same OTP requirements. See [switching references](OTP_PACKAGES.md#switch-between-a-local-project-and-a-package) for conditional references and commands.

## Package the solution locally

Run the two commands in order. The pack project consumes the existing configuration outputs. The default path is artifacts/erlang-feed. Pass -p:IncludeOriginalOtp=false on the second command to omit the original OTP application packages.

```powershell
dotnet build Erlang.Net.slnx -c Release -m:1
dotnet msbuild tools/Build/PackErlang.proj -m:1
```

For a standalone workspace, add the absolute feed path to a workspace-local NuGet.Config before creating the first project. Pick a fresh NUGET_PACKAGES directory to avoid reusing earlier local builds of 0.1.0. The SDK is resolved before the project can set its own restore sources.

```powershell
dotnet new install <feed>/Erlang.Net.Templates.0.1.0.nupkg
dotnet new erlang-console -n Demo
dotnet new erlang-lib -n Maths
dotnet run --project Demo/Demo.erlproj
dotnet pack Maths/Maths.erlproj -c Release -o packages
```

### Debug symbols

Keep the matching `.nupkg` and `.snupkg` together when archiving a build. The SDK emits Portable PDBs for managed libraries by default. Single and Unified each produce one pair. Split emits a pair for each implementation and a catalog with no symbols. Templates and dependency-only packages have no assemblies to debug. Use `-p:IncludeSymbols=false` to skip symbol packaging for normal MSBuild packs.

For original OTP libraries, run `tools/pack-otp.ps1` with fresh inputs. The CLR generator emits a Portable PDB per generated assembly. The BEAM packages contain symbols for the .NET host assembly. Native binaries, third-party dependencies and original BEAM instructions are outside this symbol set. PDBs alone do not deliver the generated source files. Retain the matching source tree and generated files for local debugging.

Verify a dedicated local feed with `dotnet run --project tools/Validation/Erlang.PackageSymbols -c Release -- artifacts/erlang-feed`. The check compares package identities, paths and the CodeView GUID and stamp with each Portable PDB.

## Visual Studio 2026

In **Colors and values**, hover over a debugger color to see when it applies to inline values and DataTips. Click a swatch to choose a preset or adjust RGB, then select **Use color**. You can also edit the hex value directly. The example uses sample variables. **Apply** saves the changes.


Build the Windows x64 VSIX using the installed Visual Studio 2026 editor assemblies and .NET Framework 4.8 targeting pack. The default installation path is Community. For another installation pass `-p:VsRoot="C:\path\to\Visual Studio\18\Professional"`.

```powershell
dotnet build src/Integration/Erlang.LanguageServer -c Release
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
```

Install artifacts/vs2026/Erlang.Net.VS2026.vsix, restart the IDE and check that **Erlang.Net for Visual Studio 2026** is enabled. The extension and the VS Code VSIX are separate packages. Both require the updated SDK on the configured NuGet feed. Use a fresh package cache when reusing a local version.

### Projects in Solution Explorer

Use a trusted folder with a NuGet.Config pointing at a feed containing Erlang.Net.Sdk 0.1.0 and its matching runtime, compiler and test packages. Install the .NET desktop build tools, NuGet and Test Explorer. Visual Studio Community 18.11 x64 was exercised with desktop MSBuild 18.11 and .NET 10. The SDK uses the .NET task host for compiler tasks. Older Visual Studio and MSBuild versions are unverified.

1. Choose **Create a new project**, search for Erlang and select **Erlang Console**, **Erlang Library** or **Erlang EUnit Tests**. To reuse an existing project, open its .erlproj or use **Add > Existing Project**. Save the solution to preserve the project type.
2. Expand src or test and Dependencies. Use **Manage NuGet Packages** on the project for PackageReference packages. Configure SDK resolution through NuGet.Config before opening the project. Keep the SDK version in the Project Sdk attribute. ProjectReference entries such as `<ProjectReference Include="../Calc/Calc.erlproj" />` belong in an ItemGroup.
3. In **Properties > Erlang**, select Clr, Beam or Both, then set the default engine for Both. Optional settings include the entry point, OTP application, comparison flag, OTP root and test timeout. Edit module overrides in the project XML.
4. Build the solution to generate test catalogs. Open **Test Explorer** and run the discovered cases. A test project with both backends can show two rows for a single EUnit function. Rebuild after changing test sources. Use the editor margin below to launch the Erlang debugger.

For tools writing .slnx directly, use the type saved by Visual Studio.

```xml
<Solution>
  <Project Path="Demo/Demo.erlproj" Type="89329eb4-1664-4e2d-bfc1-5881f97f1d01" />
</Solution>
```

Run `pwsh -File tools/validate-erlang-vs2026.ps1 -Feed $Feed` to check the VSIX template files, desktop MSBuild and EUnit in a new folder. This script does not install an extension. See the [IDE validation record](validation/part-2663/README.md) for interactive checks.

### Shared language service

Both VSIX packages launch Erlang.LanguageServer on .NET 10 over standard input and output. Keep dotnet on PATH. Opening a source file never builds a project or runs Erlang code. See the [validation record](validation/part-2664/README.md) for the tested commands and boundaries.

| Task | Example |
| --- | --- |
| Complete a call | Type `lists:` and choose `map/2`. The inserted text is the function name. Use `(` and `,` to request the signature and active parameter. |
| Inspect code | Hover over `map`, a macro or a record. Use F12 for workspace declarations and Shift+F12 for references. Search workspace symbols by a substring of `module:name/arity`. |
| Use header definitions | Include a header, then type `?`, `#`, `#user{` or `U#user.`. File buffers take precedence over saved files. |
| Refactor | Rename a static function or variable with the editor rename command. Review edits before applying. Use code actions on a local function to export it or on an undefined export to create a stub raising `not_implemented`. |
| Highlight | Use an editor theme with semantic highlighting enabled. The server supplies full and range tokens for functions, variables, modules, macros, records, fields, literals, keywords, operators, comments and inactive forms. Rendering and shortcuts depend on the IDE. |

The build derives a local catalog from [the OTP inventory](otp-inventory.json), retained OTP source specifications and available short descriptions. The two clients share the same data and bundled public headers. No external OTP installation or network lookup is required for these suggestions. OTP API presence is independent of execution support on either .NET engine. Parameters without a usable spec are numbered. BIF suggestions can include functions requiring explicit qualification.

### Higher-order functions and polymorphic contracts

The same analyzer runs for local source forms and restored public interfaces. It creates new bindings for each call and overload. An occurrence of a type variable in a result can refer to an ordinary argument, an element in a nested tuple or list, or the return value of a callback. The exported table retains those relationships.

```erlang
-type box(T) :: {box,T}.
-export_type([box/1]).

-spec unbox(box(T)) -> T.
unbox({box,X}) -> X.

-spec dispatch(fun((A) -> B), A) -> B.
dispatch(F,X) -> F(X).

-spec project(F, L) -> R when F :: fun((A) -> B), L :: [A], R :: [B].
project(F,L) -> lists:map(F,L).
```

Given an integer-only function add/1, calling add(unbox({box,bad})) reports ERL1006. Two calls dispatch(fun(X) -> X end, 42) and dispatch(fun(X) -> X end, ok) retain distinct results. For a function such as forward(F,X) -> dispatch(F,X), an inferred summary can retain the symbolic application of F to X even without an explicit spec. The [producer and bridge fixture](../tools/validate-erlang-polymorphism.ps1) demonstrates the complete chain.

The supported cases include anonymous and named funs, captured values, local and remote references, direct variable invocation, apply/2 and apply/3 with literal argument lists, and lists:map, flatmap, filter, partition, all, any, foreach, foldl, foldr, mapfoldl and mapfoldr. Short literal folds follow the accumulator through up to 32 elements in traversal order. Other folds use an element summary. Named lambdas use up to eight refinement passes, nested callback application has a depth limit of 16 and shape widening limits recursion.

Dynamic module names and dynamically assembled argument lists may yield unknown results. Repeated variables may widen to unions. Correlations across arbitrary guards, recursive aliases and overloaded higher-order returns can lose precision. Callback checking uses disjoint types. It does not prove totality or equivalence to Dialyzer. See [validation](validation/part-2668/README.md).

### Value constraints and successful paths

An inferred signature describes inputs that may return normally. For example, checked/1 inherits the integer bounds required by its call to bounded/1 even though the function returns only ok.

```erlang
bounded(X) when is_integer(X), X >= -2, X < 5 -> X.
checked(X) -> bounded(X), ok.
ordered(A,B) when is_integer(A), is_integer(B), A < B -> A.
byte(<<X:8>>) -> X.
field(#{id:=X}) -> X.
```

Consumers can diagnose checked(7), ordered(5,3), field(#{}) and the impossible match 256 = byte(<<1>>) from the public table alone. See the [source and restored package checks](../tools/validate-erlang-polymorphism.ps1).

* Integer limits are inclusive and may be unbounded. Literal arithmetic and bounded addition, subtraction and multiplication refine values. Integer division and remainder exclude zero on success. Ordering by itself does not imply integer type in Erlang.
* Guard sequences narrow branch environments. Simple complementary comparisons constrain later alternatives in if and boolean case expressions. A single mandatory conjunction can export direct argument comparisons. Disjunctive guards widen independently.
* Binary sizes use a base and step in bits. Fixed integer segments infer signed or unsigned ranges through 256 bits. byte_size rounds up and bit_size counts individual bits.
* Literal atom keys distinguish known maps from open patterns. Required and optional fields, exact updates, maps:get and map_get retain available value information. Records use tagged tuples, field defaults, updates and declared types in record contracts.
* Dynamic keys, computed sizes, floating-point intervals, nested boolean formulas and arbitrary correlations after joins can lose precision. Explicit contracts remain the public interface for specified functions. A successful check does not prove a function cannot fail.

### Persistent lookup tables

The independent [Erlang.Analysis](../src/Compiler/Erlang.Analysis/Erlang.Analysis.csproj) package targets .NET 10. It accepts Erlang abstract forms and has no compiler, language server or MSBuild dependency. The SDK and the two editor extensions supply the compiler adapter. Installing the package directly is optional for application developers.

Build a library with the updated SDK and consume it using the normal NuGet graph.

```powershell
dotnet pack Numbers.erlproj -c Release -o ./feed
dotnet build App.erlproj -p:ErlangAnalysis=Error
```

Make the feed available to the consuming project and reference the library in its project file.

```xml
<ItemGroup>
  <PackageReference Include="Test.Bridge" Version="1.0.0" />
</ItemGroup>
```

If Test.Bridge depends on Test.Numeric, NuGet selects both versions. The analyzer reads project.assets.json and resolves tables from the selected target and package folders. It does not execute dependency assemblies or require library sources. For example, if bridge:value/0 returns an atom and numeric:accept/1 accepts integers only, numeric:accept(bridge:value()) produces ERL1006. A call that conflicts with an explicit spec produces ERL1002.

| Location | Contents |
| --- | --- |
| Intermediate erlang/project.plt.json | Private module and function summaries, input identities, dependency edges, external digests and clean snapshot metadata |
| Intermediate erlang/analysis.v3.json | Public interface used for packaging |
| Package erlang/net10.0/analysis.v3.json | Exported contracts or inferred signatures, public aliases including parameterized templates and required callbacks |
| Intermediate erlang/analysis.sarif | Diagnostics and run properties including packages, reused, analyzed and cacheHit |

Each library ships its own interface. Single, Unified, Split catalog and backend packages use the same format. Identical summaries for the same module are coalesced. Conflicting summaries are excluded with ERL1012. Local modules take precedence. Entries can include inferred literal values and types, so review the public projection when publishing sensitive applications. No private function index, local paths or source bodies are included. ErlangAnalysis=Off skips generation and packing.

New tables record Format 3, Engine 3.0 and Otp 29.2.1 separately from the NuGet version. Readers prefer v3 and fall back to public v2 then v1 tables for OTP 29.2.1 when newer files are absent. Local v1 and v2 caches are rebuilt. Upgrade consumers before producers to retain analysis with old SDKs. A missing legacy interface means unknown types. A malformed or incompatible advertised table yields ERL1012 and fails Error mode. Repack the dependency with a compatible SDK. Invalid local caches are regenerated. The format is specific to Erlang.Net and cannot be exchanged with OTP Dialyzer.

A clean hit skips the whole project. Otherwise the SDK reads sources and headers and compares module inputs and package interface digests. Invalidations follow reverse dependency edges through cycles, changes and removals. Unchanged modules reuse inference summaries. Parsing and diagnostic checks can still run, including re-emission of previous warnings. The properties analyzed and reused describe summary inference. Deleting the intermediate erlang directory forces a cold build.

The editors locate the nearest .erlproj and use its default obj/project.assets.json after restore. They select the first non-RID framework target and refresh on a changed assets timestamp during a subsequent request. Custom assets paths, multi-target selection and source-free analysis of older packages without tables need explicit project support. Public results describe the library build. Changing a provider downstream cannot reconstruct already compiled intermediate bodies.

#### Using the standalone package

```powershell
dotnet add package Erlang.Analysis --version 0.1.0
```

```csharp
using Erlang.Analysis;

var resolved = NuGetAnalysis.Load("obj/project.assets.json", "net10.0");
foreach (var warning in resolved.Warnings)
    Console.Error.WriteLine(warning);

foreach (var module in resolved.Table.Modules)
    foreach (var fn in module.Functions)
        Console.WriteLine($"{module.Name}:{fn.Name}/{fn.Arity}");
```

Use AnalysisModule.Analyze for a collection of forms, or AnalysisModule.Update with a previous PersistentLookupTable and one input identity per module. The caller must include every relevant source, header and compilation option in the identity. Save UpdateResult.Cache privately with Write and distribute only UpdateResult.Exports. For a runnable round trip and source-free example see the [fixture](../tools/validate-erlang-plt.ps1) and [evidence](validation/part-2667/README.md).

### Static analysis in the SDK and CI

Both extensions and the SDK use the same Erlang.LanguageServer assembly. It reads compiler EPP forms without running application code. For ordinary builds the default is Warning. Use Error to fail CI on findings or Off to skip the analysis step. Design-time MSBuild skips this step because the editor analyzes open buffers. These properties control the build, not the editor.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <ErlangAnalysis Condition="'$(ContinuousIntegrationBuild)' == 'true'">Error</ErlangAnalysis>
  </PropertyGroup>
  <ItemGroup>
    <ErlangAnalysisInput Include="../shared/src/**/*.erl;../shared/include/**/*.hrl" />
  </ItemGroup>
</Project>
```

Inputs contain ErlangSource, ErlangHeader and headers under src. ErlangAnalysisInput adds source or header files to the analysis graph only. Findings in those files count. Avoid duplicate module names. A referenced project builds with its own graph. Include source explicitly for cross-project inference when a package interface is unavailable. Restored packages produced by this SDK supply public type summaries automatically.

```powershell
dotnet build example.erlproj -p:ErlangAnalysis=Error -p:ErlangAnalysisReport=reports/analysis.sarif
dotnet msbuild example.erlproj -t:AnalyzeErlang -p:ErlangAnalysis=Error
```

Restore the SDK before standalone analysis. The first command also builds the application. Keep the exit status and archive the SARIF 2.1.0 report on failure. The default file is analysis.sarif in the intermediate erlang directory. Use distinct paths per project and configuration. Off skips report generation, so do not consume an older report after a disabled build. The SDK ships the analyzer as a build tool. No OTP installation or PLT is needed.

| Code | Meaning |
| --- | --- |
| ERL1001 / ERL1002 | Disjoint return or call arguments |
| ERL1003 | No inferred clause accepts the declared domain |
| ERL1004 / ERL1005 | Callback type conflict or missing callback |
| ERL1006 / ERL1007 | Impossible call or match |
| ERL1008 | Invalid arithmetic operands |
| ERL1009 / ERL1010 / ERL1011 | Unreachable clause, contradictory guard or unreachable expression |
| ERL1012 | Incompatible, missing advertised or conflicting package interface |
| ERL1013 | Callback is incompatible with the supplied arguments or arity |
| ERL1014 | Unexpected callback result for a list operation |
| ERL1015 | Missing map key for lookup or exact update |
| ERL1016 | Incompatible record access or update |
| ERL1017 | Invalid segment value or bitstring size argument |
| ERL1099 | Incomplete analysis or source error |

For example, if leaf:fetch/0 returns {ok, bad}, middle:read/0 extracts the second element, and leaf:accept/1 guards on is_integer, the call below produces ERL1006 without any explicit specs.

```erlang
run() -> leaf:accept(middle:read()).
```

The work queue revisits callers when inferred clause domains or returns change. IDE summaries are invalidated transitively after edits. Batch mode reuses only clean input sets by digest of source, headers, analyzer assemblies and callback catalog. The SARIF run properties include cacheHit. An input change invalidates affected summaries and their callers. Warnings are checked again.

Inference covers literal and structural types, selected BIFs, list elements, atom-keyed literal maps, tuple destructuring, guarded alternatives, branch joins, simple aliases, bounded type variables and recursion. It widens large unions, deep results and nonconverging cycles to unknown. Dynamic calls, external libraries, higher-order functions, dependent overloads, integer ranges, arbitrary bitstrings and transforms can lose precision. This is a bounded source analysis. The [comparison with OTP Dialyzer](validation/part-2666/README.md) covers a specific fixture.

### Semantic analysis and safe edits

The language server uses the same translated EPP parse pass as the compiler, followed by erl_lint. Analysis uses the current text of open buffers, local includes and bundled OTP headers. Nested and parameterized macros, conditional expressions, include guards and file annotations reach the compiler before type and binding analysis. Source-oriented completion still uses the lexer and a lightweight directive index for incomplete text. Build with the SDK to apply project-specific definitions, additional search paths and parse transforms. The editor does not execute project transforms.

For example, paste the following into a file called semantic.erl.

```erlang
-module(semantic).
-behaviour(gen_server).
-export([run/0]).
-spec run() -> integer().
run() -> bad.
```

1. Inspect the three missing callbacks and the incompatible return in Visual Studio Error List or VS Code Problems.
2. Invoke Quick Actions on `-behaviour` (Ctrl+. with the default shortcuts). Choose **Implement gen_server callbacks**. The editor adds exports and stubs for init/1, handle_call/3 and handle_cast/2. Replace each `erlang:error(not_implemented)` with real logic before calling the server. Existing definitions are preserved. An unexported existing callback only needs an export.
3. Replace `bad` with `42` to clear the independent type warning. On an unused variable, the editor can prefix the name with an underscore if that name is available.
4. Hover over a typed argument or a local call. The editor follows local specs, type aliases, tuple and list shapes, unions and selected remote contracts. It checks simple arguments and returned values and keeps exported opaque representations private across modules. Unknown values and unsupported flows remain conservative. This is not a proof of type safety. OTP behaviour matching uses required names and arities. Typed callback comparisons use source contracts from the workspace.

Rename uses compiler clause bindings, including simple fun shadowing, joined and independent case branches, receive, try/catch and list comprehensions. The compiler rechecks the affected source after proposed edits. The editor refuses unsafe or ambiguous cases such as macro-generated references, colliding names and unsupported patterns. Review changes before applying them. Dynamic calls, generated functions and references outside the indexed project may not be identifiable. When EPP cannot finish, partial source navigation can remain available.

See the [semantic validation record](validation/part-2665/README.md) for scope and host tests.

The server applies UTF-16 edits in sequence, relexes the changed document and invalidates dependents of changed headers. It watches the workspace roots supplied at initialization, falling back to the first document directory. Reopen the workspace after changing roots. A first global query can populate the index lazily. Discovery excludes typical build directories, links and hidden entries. Disk files above 2 MiB and very large workspaces (8192 discovery budget) may produce partial results. Workspace symbol queries return up to 512 matches.

To reproduce the Visual Studio IntelliSense smoke check, copy the following into `insight.erl` next to the isolated sample project, outside src. Use consistent line endings. Run the existing Visual Studio validation script with `-IntelliSense` as described in the validation record.

```erlang
-module(insight).
-export([run/1]).
run(X) -> lists:map(fun(A) -> A end, X).
```

### Debugging in Visual Studio

Open the application folder and [src/demo.erl](../examples/SdkCompilerDebug/src/demo.erl) in the text editor. The top margin provides a function list, **Project…**, **Debug CLR** and **Debug BEAM**. If a folder has a single .erlproj the extension finds it by walking up from the source file. Select the executable project explicitly when starting from a library. Save other files before launching. The extension saves the active file and invokes dotnet build on the chosen project. Only launch projects you trust.

Set a breakpoint on line 6, then click either debug button. The extension writes a launch profile next to the instrumented executable and uses the installed Visual Studio Debug Adapter Host. Visual Studio resumes entry events automatically, so this profile stops on explicit breakpoints. Inspect Args in the frame for main/1. F11 enters [include/steps.hrl](../examples/SdkCompilerDebug/include/steps.hrl) at line 9 with N equal to 20000.

## Erlang Observer

Use the matching SDK, Runtime.Core and IDE extension and rebuild the local debug target. In Visual Studio 2026 click **Observer** on the Erlang toolbar. In VS Code expand **Run and Debug → Erlang Observer**. Select **Sample** or the refresh icon for a single observation. **Live · 2 s** in VS and **Start or Pause Observer Sampling** in VS Code enable periodic collection while the view is visible. The default is manual. The adapter keeps the most recent 60 samples per session. Horizontal spacing represents samples, so manual observations can have irregular time intervals.

* **Managed heap** estimates current managed allocation. **Working set** includes resident pages outside the managed heap. **Live after full GC** uses the most recent completed full collection and excludes reported heap fragmentation. The observer does not request a collection. These metrics describe the .NET process, including the adapter.
* **Busy schedulers** shows the fraction of online managed scheduler lanes executing work at the instant sampled. **Scheduler queue** counts pending normal, cleanup and auxiliary entries. The observer leaves scheduler wall-time flags unchanged. Native dirty pools, interval utilization and CPU percentages are outside these metrics.
* **Processes** and **Mailbox messages** count local processes and admitted messages. Find the largest queue in the footer and search for its PID in Erlang Processes. A separate read is needed to inspect messages.
* **ETS objects** counts entries across up to 4096 tables. **ETS array payload** measures bytes tracked by the array accounting subsystem. The eight largest inspected tables show name, owner and count. No table contents are copied. A host must already provide ETS to use ETS functions.
* Three successive observed full-GC intervals with at least 1 MiB additional live memory trigger a retention warning. Five consecutive increases in process count, mailbox volume, ETS object count or ETS payload trigger separate warnings. Investigate the owners and repeat under stable load. Growth alone cannot establish a leak.

A sample reads process and table metadata under short runtime locks. A busy snapshot can be skipped. Sampling has a cost that depends on population. Use a normal build for throughput benchmarks. See the [local validation](validation/part-2673/README.md).

## Erlang Processes

Rebuild with the matching SDK and use Debug CLR or Debug BEAM. In **Visual Studio 2026**, click **Processes** above the Erlang editor to open the dockable **Erlang Processes** window. In **VS Code**, open **Run and Debug → Erlang Processes**. If the view is hidden, use **View: Open View**. Both views are read-only.

* Choose **Refresh** to sample a running or stopped session. The timestamp belongs to the last snapshot. A visible view also requests a snapshot after a stable stop. No continuous polling is required.
* Expand a supervisor to see children, or toggle the tree for a flat list. Search by PID, registered name, state or function. Filter by state, **Queued** or **Attention**. Filtering shows a flat list so a matching child remains visible even if its parent does not match. Clear search and choose **All** to restore the tree.
* Expand a row and **Mailbox** to fetch up to 32 previews. This is a separate read and can differ from the count at snapshot time. Message contents can contain sensitive data. Close the view before sharing your screen.
* Compare two samples at least five seconds apart. Queue growth is reported immediately. **Waiting with queued messages** means the same probe was observed in receive with a nonempty queue. **No new probe** means the last recorded source probe did not advance. Normal selective receive, a long calculation or a native call can explain these results. Paused and suspended processes are excluded from warnings. Inspect the selected process and its peers before diagnosing a deadlock.
* The first 8192 rows are available per snapshot. The tree uses the first OTP ancestor, resolves registered names and avoids cycles. Missing parents and overlong chains appear at the root. Rendering is paged. VS connects to the latest toolbar launch through a per-user local Windows pipe. VS Code uses the active session and the erlang/overview request. The SDK monitor is compiled only for instrumented builds.

## Editor color schemes

**Harbor** is the original sand, mint and lilac palette. **Orchard** uses honey, sage and rose. **Dusk** uses coral, sky and olive. Each has light and dark variants. The three roles are local function, external function and variable. The theme supplies remaining syntax colors.

In Visual Studio open **Colors and values…** and select a preset. To make a copy, type a new name under **Save as**, edit the six #RRGGBB values and click **Apply**. Select a personal scheme by name to edit it. Presets cannot be overwritten. Presets and custom schemes follow theme changes. Personal schemes are saved in the editor registry key. Inline previews remain optional.

In VS Code run **Erlang.Net: Choose Color Scheme** or **Erlang.Net: Create Color Scheme**. To edit a named scheme use the following settings. Each array lists local functions, external functions and variables, in order. The palette must be enabled.

```json
{
  "erlangNet.highlighting.scheme": "Studio",
  "erlangNet.highlighting.schemes": {
    "Studio": {
      "dark": ["#E0BD89", "#90C8B4", "#D4BBE5"],
      "light": ["#864915", "#146450", "#60427A"]
    }
  }
}
```

## Debugging Erlang processes

Use the matching SDK and Runtime.Core from the same feed. Rebuild the debug project. Select **Threads** in Visual Studio or **Call Stack** in VS Code and choose the Erlang PID and frame. Thread labels include registration, state and queue length from a snapshot. A thread follows an instrumented call chain. The **Erlang processes** scope also lists runtime processes without an instrumented frame. Only a stopped process has a stable stack. A running process can move past its last recorded probe.

A breakpoint suspends the process reaching it. Other processes can reach their own breakpoints. Step operates on the selected process. Standard Continue resumes all stopped processes unless the client requests DAP singleThread. To target a worker, use a breakpoint condition such as `$thread =:= 3` or `$pid =:= '<nonode@nohost.2.0>'`, substituting the actual identifier. A process waiting in receive cannot service a pause until a probe runs.

Visual Studio **Autos** asks the language service for up to 32 candidate names on the current and preceding two lines. **Locals** shows bound values. Use **Add Watch** on a selection, or enter a read-only path in **Watch 1** or another Watch window. In VS Code use **Variables** and **Watch**. The DAP Autos group exposes the frame bindings. The adapter never evaluates Erlang calls for these views.

| Watch expression | Meaning |
| --- | --- |
| `Order.base`, `Packet.payload.0`, `Items.1` | Record field, atom-key map and first byte, first list item. Tuple/list positions start at 1, bytes at 0. Paths have up to 16 components, indices up to 4096, map lookup scans the first 256 keys. |
| `$pid`, `$thread`, `$processes` | Selected process details, DAP ID and process browser. Follow the continuation for more rows. |
| `$mailbox` | Up to 32 ordinary messages from the first 128 entries. Reading does not dequeue messages. |
| `$links`, `$monitors` | Linked processes and ports, observed targets and observers. Up to 128 entries, monitor scan limited to 8192. |
| `$ancestors`, `$supervision` | Up to 32 OTP ancestors from the first 128 dictionary keys and direct parent groups for up to 8192 processes. Groups use the first ancestor. Each level displays up to 128 entries. |
| `$traffic` | Expanding starts a rolling history of 32 send/receive previews on this mailbox until it exits. Busy observations can be skipped. |

A snapshot can be incomplete or stale under contention. These views work locally in .NET. A pause can affect scheduling, timeouts and message order. Use an ordinary build for performance measurements. The debugger does not add a background poller to the application.

## Debugger previews and colors

Build the app and its debug libraries with the matching SDK. Hover shows values by default. Enable inline values to draw short previews beside the paused statement without inserting source text. On resume the editor removes the labels. Locals and Watch still use the adapter when inline previews are off. Hover over a bound variable to inspect it. Watch supports the read-only paths above.

### Visual Studio 2026 settings

Open **Colors and values…** on the Erlang editor toolbar. Toggle **Inline values**, **Highlight changes**, **DataTips** and **Code colors** separately. Choose current, new and changed preview colors with #RRGGBB. The settings persist per user under HKCU\Software\Erlang.Net\Editor. The code switch controls the extension classifier. Customize **Erlang local function**, **Erlang library function** and **Erlang variable** in Fonts and Colors. The Visual Studio classifier uses the call syntax, including a module qualifier for external calls. Configure standard syntax categories in **Tools → Options → Fonts and Colors**. Other language services and theme settings can still supply color.

Hover over a variable or click its inline label. Expand a node to request children. The custom tree shows up to 32 children per level through 12 levels. Use Locals for more. At most six local previews are shown on the paused line. The extension reads the selected frame after a 120 ms delay.

### VS Code settings

In Settings search for Erlang.Net. The following is an example for settings.json.

```json
{
  "erlangNet.highlighting.enabled": true,
  "erlangNet.highlighting.palette": true,
  "erlangNet.debug.inlineValues": false,
  "erlangNet.debug.highlightChanges": true,
  "erlangNet.debug.dataTips": true,
  "erlangNet.debug.maxValues": 5,
  "workbench.colorCustomizations": {
    "erlangNet.localFunction": "#E7BB83",
    "erlangNet.libraryFunction": "#91C9BA",
    "erlangNet.variable": "#D4C2E9",
    "erlangNet.currentValue": "#B0B8C4",
    "erlangNet.newValue": "#89D185",
    "erlangNet.changedValue": "#FFD166"
  }
}
```

The palette uses visible semantic tokens. Disable the palette to use theme token rules. The extension requests up to 64 bindings on hover or inspection. Inline mode waits 70 ms after a stop. The inline limit is 1–12. Use the built-in debugger hover or **Erlang.Net: Inspect Paused Variables** to browse nested values. Disabling DataTips affects this extension. Native IDE windows and static language information remain available. The semantic switch controls Erlang.Net tokens independently of other extensions.

### Interpretation and limits

* Colors compare displayed previews by variable name within a process, function and stack depth across consecutive stops. A new invocation or branch may rebind the same name. A changed preview does not imply mutation in Erlang. Changes outside truncated prefixes may be invisible.
* The SDK bounds nesting to five levels and shares a 48-node preview budget. The preview visits at most 12 entries per collection. Ellipses indicate omitted data. Expansion reads at most 128 children per request. A list tail continues the list. For non-paging clients large indexed values expose a continuation. Suspension-local handles are capped at 8192 and cleared on resume.
* Tuple positions are one-based. Record labels use the tag and arity when the loaded layouts agree. An ordinary tuple with the same tag can match a record. Binaries use zero-based indices. A partial final byte includes its width. Large integers over 1024 bits use a placeholder. Opaque values can display their runtime type.
* Current values can include secrets. Disable inline labels and DataTips before sharing your screen. Debugger windows can still display values.

## Compiler debug maps and conditions

Debug compilation now instruments Erlang forms after EPP, before backend lowering. There are no rewritten source copies. The file annotations and include resolver map function locations back to source paths, lines and columns. The generated DebugMap associates probe IDs with visible variable names. The two backends supply live values. Inactive forms are absent. Macros use the effective form location and have no separate expansion stack.

The [compiler debugger sample](../examples/SdkCompilerDebug) exercises the same workflow in VS Code and Visual Studio. Set a conditional breakpoint on line 10 of steps.hrl with `Next =:= 1 andalso Acc > 100`. It fires after 19,998 recursive calls. Only the current loop and main remain in the displayed stack. On line 9 of demo.erl, `Sum == 20001` selects the closure containing Inc and the captured Total.

Conditions accept bound variable names, signed integer literals and simple atoms. Operators are `=:=`, `=/=`, `==`, `/=`, `<`, `=<`, `>` and `>=`. Combine comparisons with whitespace-separated andalso and orelse. Invalid expressions or names unavailable at every location on that line produce an unverified breakpoint. No function calls, arithmetic, side effects or arbitrary evaluation are allowed. Regular breakpoint matching works without conditions.

Clients supporting DAP exception filters can select **caught** to stop on entry into a matching try/catch handler and **uncaught** to stop when an Erlang exception leaves the entry call. Inspect handler bindings or request exceptionInfo. The sample catches error:trapped and finishes with 20001 without arguments. Pass one argument to produce error:unhandled and a failure exit code. These stops do not intercept every first-chance throw, old-style catch expression, exit signal or failure in an independent spawned process. The native Visual Studio UI checks cover ordinary breakpoints and stepping. Filters and comparison conditions are exercised directly over DAP.

The compiler keeps direct tail calls in final position and replaces the corresponding debugger frame. The sample's BEAM loop uses call_last. Stepping follows executable body expressions in function clauses, branches, ordinary anonymous functions, try handlers and included functions. Guards, comprehensions, named fun recursion, variables introduced inside arbitrary nested expressions and generated parse-transform code can have incomplete scope or location information. Debugging retains additional values and can change scheduling. See [compiler and editor validation](validation/part-2662/README.md).

## Debug Erlang applications in VS Code

Use a trusted workspace, .NET 10 on PATH and the local SDK feed described above. Use a fresh NUGET_PACKAGES directory when reusing version 0.1.0. Build and install the extension from the repository root.

```powershell
dotnet build src/Integration/Erlang.LanguageServer -c Release
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
code --install-extension artifacts/vscode/erlang-net-0.1.0.vsix
```

Copy [SdkDebug](../examples/SdkDebug) into the workspace and open the copied project folder. Set a breakpoint at [demo.erl line 7](../examples/SdkDebug/src/demo.erl#L7). In the Command Palette choose **Erlang.Net: Debug on Clr** or **Erlang.Net: Debug on Beam**. The extension uses dotnet build and the selected project's TargetPath. The project must produce an executable. Set ErlangBackend to Both to switch engines between sessions. The SDK preserves module overrides. For repeatable F5 launches save the following as .vscode/launch.json.

```json
{
  "version": "0.2.0",
  "configurations": [
    {
      "name": "Erlang CLR",
      "type": "erlang-net",
      "request": "launch",
      "project": "${workspaceFolder}/DebugDemo.erlproj",
      "backend": "Clr",
      "args": [],
      "stopOnEntry": false
    },
    {
      "name": "Erlang BEAM",
      "type": "erlang-net",
      "request": "launch",
      "project": "${workspaceFolder}/DebugDemo.erlproj",
      "backend": "Beam"
    }
  ]
}
```

1. On line 7 inspect Base and expand Order. The value of Base is 40. Total is still unbound.
2. Press F11 to enter price:add/1. The stack shows the actual engine for each frame. Inspect Fee and Rest, or select the caller to inspect Order.
3. Press F10 and watch Result become 42. Step into the case branch to see Amount and Items bound by its pattern. Shift+F11 returns to demo with Total bound. F5 continues execution.
4. In the editor use F12 on add, Shift+F12 for references and Ctrl+Shift+O for functions. See the [shared language service](#shared-language-service) for OTP completion, navigation and refactoring limits.

### Debug build and execution

A debug adapter client can build with `dotnet build DebugDemo.erlproj -c Debug -p:ErlangDebug=true` and launch `dotnet bin/erlang-debug/Debug/net10.0/DebugDemo.dll` with the project directory as its working directory. The application speaks DAP over standard streams and waits for initialize, launch and configurationDone. Use 1-based line and column numbers and absolute local paths. No listening port or debugger service is needed. The adapter supports source breakpoints, breakpointLocations, loadedSources, threads, stackTrace, scopes, variables, read-only evaluate, pause, continue, next, stepIn, stepOut, terminate and disconnect.

The opt-in profile consumes expanded compiler forms with a source map and probes. Both .NET engines execute the probes through the same host module. ProjectReference projects also receive the build flag. A normal precompiled package has no probes. The default debug paths are bin/erlang-debug and obj/erlang-debug. Pack and publish reject the debug profile. Omit ErlangDebug to rebuild for delivery. Keep the reserved erl_net_debug module name free.

**Boundaries.** Stops occur before expressions and a line with multiple probes can stop more than once. See [compiler debug maps and conditions](#compiler-debug-maps-and-conditions) for scope rules and limitations.

Suspension is cooperative at probes. A process blocked in receive or native code may remain there until it reaches another probe. Each thread represents an active instrumented Erlang call chain. The stack omits uninstrumented calls. Instrumentation can change memory consumption and timing. Use this profile for diagnosis only. Watch accepts bound names and read-only paths. Tuple, map and list children are expandable. The default page is capped at 128 items and previews at 512 characters. This profile covers local .NET applications. Attaching to running programs, original ERTS, test-host debugging and remote debugging remain separate work.

See the [IDE and DAP checks](validation/part-2661/README.md).

## Test Erlang projects with VSTest

Install the templates as above and run `dotnet new erlang-test -n DemoTests`. Alternatively copy [SdkTests](../examples/SdkTests) to a clean workspace. A minimal test project needs no C# or main function.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>
</Project>
```

The SDK adds a private Microsoft.NET.Test.Sdk dependency (17.14.1 by default, adjustable with ErlangTestSdkVersion). Configure a NuGet source or mirror for its dependency closure alongside the Erlang feed. The SDK package contains the adapter and unchanged OTP headers. A normal application or library has no implicit test packages. Test projects default to Both and disable packing.

Place this module in `test/example_tests.erl` in a minimal project.

```erlang
-module(example_tests).
-include_lib("eunit/include/eunit.hrl").

sum_test() -> ?assertEqual(42, 40 + 2).
values_test_() -> [?_assert(true), ?_assertEqual(6, 2 * 3)].
```

Discovery reads compiled exports from src, test, tests and explicit ErlangSource items. Include eunit.hrl to auto-export EUnit functions or export them yourself. The adapter discovers zero-argument functions ending in `_test` or `_test_` without running user code. Reference a production library using ProjectReference or PackageReference. Put the tests in the test project. Dependency exports are available for calls and do not create extra tests.

From inside the [sample](../examples/SdkTests), run these commands.

```powershell
dotnet test SdkTests.erlproj -c Release --list-tests
dotnet test SdkTests.erlproj -c Release -p:ErlangBackend=Clr
dotnet test SdkTests.erlproj -c Release -p:ErlangBackend=Beam
dotnet test SdkTests.erlproj -c Release --filter "Backend=Beam&FullyQualifiedName~sum_test"
dotnet test SdkTests.erlproj -c Release -p:ErlangCompareOtp=true "-p:ErlangOtpRoot=$OtpRoot" --results-directory TestResults --logger "trx;LogFileName=eunit.trx"
```

* Both reports six results for the sample. Comparing adds three Otp results. A name such as `math_tests.sum_test.Beam` identifies a test function and engine. Use Backend, Name or FullyQualifiedName filters. ErlangModuleOverride pins individual modules. Each local case starts a separate .NET process with the indicated preference for dual modules.
* Each generator is one test in discovery and TRX. Its children run at execution time. Local support covers lists, zero-argument funs, labels, line wrappers, module/function pairs, test, generator fun, inorder, integer timeout, setup and foreach with optional cleanup. The local runner executes children sequentially in one Erlang process and stops on failure. Unsupported descriptors fail. Parallel scheduling, distributed fixtures, per-child results and the complete EUnit API remain outside this adapter.
* The comparison profile needs original erl, erlc and EUnit. Set OtpRoot above to the installation directory or omit the property to resolve tools on PATH. The adapter recompiles the test project's sources with erlc and uses BEAM images from referenced libraries. Supply Beam or Both versions of those libraries. Rebuild after changing sources or settings. With --no-build the local catalog and binaries stay fixed while erlc reads current sources.
* Original EUnit runs once per selected function per session, even when filtering to a local engine. A failing or unavailable reference fails comparison. For ordinary tests the local host decodes the successful reference result from ETF and compares Erlang terms. Choose deterministic values and avoid PIDs, references, clocks and other machine-specific data. Generators compare success of the group. Console text, exception equivalence and generated child counts are outside the comparison.
* ErlangTestTimeoutSeconds defaults to 30 per external process (1 through 86400). The adapter terminates the child tree on cancellation or timeout. Native EUnit also enforces its own timeouts. Test code and referenced dependencies must be trusted.
* For CI preserve the dotnet exit code and collect TestResults/*.trx even on failure. Use unique report names per job. For VSTest tools keep the test DLL, its .erltests.json sidecar, Erlang.TestAdapter.dll and dependencies together. Discovery provides file and line information when available. The adapter targets .NET 10 VSTest. IDE project-system support for .erlproj varies. Microsoft.Testing.Platform integration is separate.

See [validation](validation/part-2660/README.md) for successful runs and intentional failures.

## OTP applications in .erlproj

Copy [SdkApplications](../examples/SdkApplications) into a workspace configured with the local feed. A project owns one OTP application. The price library supplies [src/pricing.app.src](../examples/SdkApplications/price/src/pricing.app.src). The shop executable opts in by name alone.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangBackend>Both</ErlangBackend>
    <ErlangApplicationName>shop</ErlangApplicationName>
    <Version>3.0.0</Version>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../price/price.erlproj" />
  </ItemGroup>
</Project>
```

Run from the copied directory. Use a fresh output path. Only the last command needs an OTP installation.

```powershell
dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Both -o out
dotnet out/shop.dll --erlang-backend=clr
dotnet out/shop.dll --erlang-backend=beam
erl -noshell -pa out/otp/lib/pricing-1.2.3/ebin out/otp/lib/shop-3.0.0/ebin -config out/otp/sys -eval 'ok=application:load(pricing),ok=application:load(shop),{ok,customer}=application:get_env(pricing,mode),42=shop:main(),halt().'
```

### Inputs and generated files

| Project input | SDK item | Destination below lib/&lt;app&gt;-&lt;vsn&gt; |
|---|---|---|
| src/*.app.src | ErlangAppSource | ebin/&lt;app&gt;.app |
| include/** | ErlangHeader | include/**, usable with -include_lib("pricing/include/price.hrl"). |
| priv/** | ErlangPriv | priv/**, including nested arbitrary data |
| ebin/** | ErlangEbin | ebin/**, with .app reserved for generation |
| config/** | ErlangConfig | config/**, with *.config also merged into the host sys.config |

One UTF-8 descriptor may supply a literal `{application,pricing,[{vsn,"1.2.3"},{env,[{limit,7}]}]}.`. The file stem supplies the default name. An explicit name must match the application atom. Use simple lowercase-initial module and application identifiers. ErlangApplicationVersion takes precedence over a literal vsn, then project Version supplies the fallback. The NuGet PackageVersion is independent. The SDK regenerates modules from project sources and named ebin BEAM files, retains other metadata including registered, env and mod, and checks callback ownership. Prebuilt images are resources for OTP. Supply ErlangSource for automatic .NET module registration.

Use standard MSBuild Remove, Update or Include operations to customize resources. Relative LogicalPath is rooted inside the selected resource directory. An extra Include without LogicalPath uses its filename.

```xml
<ItemGroup>
  <ErlangPriv Remove="priv/local/**" />
  <ErlangPriv Include="../shared/prices.csv" LogicalPath="data/prices.csv" />
  <ErlangApplicationDependency Include="pricing" Version="1.2.3" />
  <ErlangApplicationDependency Include="crypto" External="true" />
  <ErlangApplicationDependency Include="metrics" Optional="true" />
</ItemGroup>
```

### Dependencies and configuration

ProjectReference or PackageReference delivers code and resources. Direct application providers extend applications, which defaults to kernel and stdlib when omitted. A library can defer missing requirements to its executable. ErlangApplicationDependency adds a requirement or constrains an existing one by exact OTP version. It does not install packages. External allows a host-provided application, as assumed for kernel and stdlib. Optional records optional_applications. Included applications keep their distinct role. The SDK rejects cycles, conflicting providers, mismatched versions, duplicate ownership and missing required applications in executables.

Single and Unified carry the application index and resources under erlang/net10.0. Split stores them with each implementation. Identical sibling resources are combined once. For the example, pack price and replace its ProjectReference with `<PackageReference Include="Demo.Price" Version="[2.0.0]" />` after adding the package directory to the feed.

The build and .NET publish directories contain lib, a dependency-ordered applications.json and, when configured, sys.config. Otp places generated BEAM images in each owner's ebin. Both repeats the application tree with those images below otp. Unowned images keep the flat ebin layout. Projects without a descriptor or application name can consume dependencies without generating their own .app.

Each *.config contains one literal list such as `[{pricing,[{mode,customer}]}].`. Files apply in dependency order and then by case-insensitive relative path within each application. Later keys override earlier values. The example keeps limit 8 from the library and replaces mode with customer. The original files ship too. Keep secrets outside these inputs.

The .NET host installs a build-time snapshot of local application metadata and merged settings before main. Rebuild for changes. It uses available controller or environment exports, supplying missing application:get_env/2,3, application:get_key/2, code:lib_dir/1 and code:priv_dir/1 lookups. Configuration for external applications travels in sys.config for OTP. Loading metadata does not start callbacks or supervision trees. There is no general rebar preprocessing or config script execution. Bundling ERTS requires release mode.

## Standalone OTP release

Use this profile for an OTP application with a descriptor or ErlangApplicationName. The default Otp export still produces application resources and BEAM images without requiring installed OTP. Setting ErlangOtpRelease selects a release built with the original OTP 29.2.1 tools. Use a trusted full installation with sasl. Set ErlangOtpRoot to the installation directory containing bin, releases, lib and erts-* or make erl available on PATH. This is a build dependency. A bundled release runs without dotnet or an Erlang installation.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangOtpRelease>true</ErlangOtpRelease>
    <ErlangIncludeErts>true</ErlangIncludeErts>
    <ErlangReleaseArchive>true</ErlangReleaseArchive>
    <ErlangReleaseName>orders</ErlangReleaseName>
    <ErlangReleaseVersion>1.0.0</ErlangReleaseVersion>
  </PropertyGroup>
</Project>
```

An OTP release starts application callbacks declared in the .app files. A console main is not required or called automatically. A server should provide a mod callback that starts its root process. For a combined publication, the .NET host still uses its normal entry point or ErlangStartApplication setting.

| Setting | Behavior |
|---|---|
| ErlangOtpRelease | Default false. Set true to select Otp when ErlangHost is omitted and Beam when ErlangBackend is omitted. |
| ErlangHost | Otp publishes the release at the output root. Both adds it under otp alongside the .NET application. DotNet alone conflicts with release mode. |
| ErlangReleaseName | Defaults to the project application atom. Use a lowercase initial followed by letters, digits or underscores. |
| ErlangReleaseVersion | Defaults to the application version. Release and application versions can differ. |
| ErlangIncludeErts | Default true. False requires a matching erl on PATH at startup. The boot script uses the shipped libraries via RELEASE_LIB. |
| ErlangVmArgsFile | Path relative to the project or absolute. Defaults to vm.args in the project root. If absent, the SDK writes an empty argument file with a comment. |
| ErlangReleaseArchive | Default false. True adds a portable directory archive named &lt;name&gt;-&lt;version&gt;.tar.gz. |
| ErlangOtpRoot | Full OTP 29.2.1 installation used by the publisher. The SDK validates releases/29/OTP_VERSION. |

### Build and run the example

Copy [SdkRelease](../examples/SdkRelease), [SdkLifecycle](../examples/SdkLifecycle) and [SdkApplications/price](../examples/SdkApplications/price) with the same relative paths to a workspace configured with the local feed. The release project reuses the orders callback and the pricing library. The example vm.args sets +S 2.

```powershell
dotnet publish SdkRelease/orders.erlproj -c Release -o out
mkdir installed
tar -xzf out/orders-1.0.0.tar.gz -C installed
.\installed\bin\orders.cmd -eval '42=orders:main(),2=erlang:system_info(schedulers),erlang:display(init:script_id()),erlang:display(orders:main()),halt().'
```

On Windows, run `out\bin\orders.cmd` without arguments to keep the server running. Unix targets use `./out/bin/orders`. Build on the intended platform. Only Windows x64 was validated here. No cross-target runtime download or conversion is performed. Preserve executable file modes. Native dependencies of the selected OTP build and NIFs must be available on the target system.

Use fresh output paths for each profile. These alternatives create a release using installed ERTS, or deliver both .NET engines and the bundled OTP release.

```powershell
dotnet publish SdkRelease/orders.erlproj -c Release -o external -p:ErlangIncludeErts=false
dotnet publish SdkRelease/orders.erlproj -c Release -o dual -p:ErlangHost=Both -p:ErlangBackend=Both -p:ErlangStartApplication=true
```

### Release files and configuration

```text
bin/orders.cmd
bin/erl.exe
erts-17.1.4/bin/
lib/{kernel-*,stdlib-*,sasl-*,pricing-1.2.3,orders-1.0.0}/
releases/RELEASES
releases/start_erl.data
releases/1.0.0/orders.rel
releases/1.0.0/orders.script
releases/1.0.0/orders.boot
releases/1.0.0/sys.config
releases/1.0.0/vm.args
licenses/OTP-LICENSE.txt
```

The launcher reads sys.config and vm.args from the versioned release directory on each start. The root sys.config, when present, is the original SDK export. Edit the versioned files for deployment. Keep secrets out of published inputs and archives. For example, use a project vm.args file with these lines.

```text
+S 2
+P 262144
```

The SDK resolves required applications from project and package references, then from installed OTP. It includes kernel, stdlib and sasl, uses load for included applications and skips absent optional applications. External=true permits an installed provider during release assembly. Declare additional OTP libraries explicitly, for example `<ErlangApplicationDependency Include="crypto" External="true" />`. Dynamic module calls are not scanned for undeclared dependencies. Supply a BEAM implementation for every user module. Raw standalone BEAM libraries without an application descriptor remain under ebin and use on-demand code loading. Other releases run in embedded mode.

OTP systools generates the boot instructions, and release_handler writes the local RELEASES index. The launcher resolves paths from its location. The archive contains the runnable tree, excluding the archive itself. It is intended for extraction and startup. Hot upgrades, relup generation, service installation, signing and automatic NIF dependency discovery are separate concerns.

## Application lifecycle

Set `ErlangStartApplication` on an executable to start the project application and its required dependencies before entering Erlang code. The application name comes from the .app.src file or ErlangApplicationName. Use a current matching SDK and Erlang.Otp.Kernel.Managed build in the feed.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangBackend>Both</ErlangBackend>
    <ErlangStartApplication>true</ErlangStartApplication>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../SdkApplications/price/price.erlproj" />
  </ItemGroup>
</Project>
```

Copy [SdkLifecycle](../examples/SdkLifecycle) and [SdkApplications/price](../examples/SdkApplications/price) into the same relative locations in the feed workspace. The [descriptor](../examples/SdkLifecycle/src/orders.app.src) defines the callback, its arguments, one phase and an environment setting. The [callback](../examples/SdkLifecycle/src/orders.erl) starts a linked process and uses it to answer a request from main.

```powershell
dotnet publish SdkLifecycle/lifecycle.erlproj -c Release -p:ErlangHost=Both -o out
dotnet out/lifecycle.dll --erlang-backend=clr
dotnet out/lifecycle.dll --erlang-backend=beam
erl -noshell -pa out/otp/lib/pricing-1.2.3/ebin out/otp/lib/orders-1.0.0/ebin -eval 'logger:set_primary_config(level,emergency),{ok,[pricing,orders]}=application:ensure_all_started(orders),42=orders:main(),ok=application:stop(orders),ok=application:stop(pricing),io:format("42~n"),halt().'
```

All three print orders ready, orders stopped and 42. The last command runs on installed OTP. ErlangStartApplication controls the generated .NET host. ERTS uses its own application controller.

| Host mode | Behavior |
|---|---|
| Default console | Install application data and call the entry point. The program chooses when to start applications. |
| Automatic with main | Ensure the project application with temporary restart policy. Enter main only on success. On completion stop remaining local applications in reverse start order. |
| Automatic without main | Wait for the project application master. A normal exit succeeds. An abnormal exit fails the service. Ctrl+C requests orderly shutdown in the local host. |

For manual control leave the setting unset and use the ordinary functions.

```erlang
main() ->
    {ok, Started} = application:ensure_all_started(orders),
    {ok, Root} = application:get_supervisor(orders),
    ok = application:stop(orders),
    {Started, Root}.
```

* `application:start/1,2` requires already running dependencies and reports repeated starts. `ensure_started/1,2` accepts an already running application.
* `ensure_all_started/1,2,3` starts dependencies first and returns newly started names. The third argument selects serial or concurrent execution. Concurrent startup releases a dependent once its prerequisites finish. A failed attempt drains outstanding starts and rolls back its own successful starts. Already running dependencies survive.
* Optional missing applications are skipped. Included applications have their specifications loaded and do not automatically receive a separate master. The local bootstrap satisfies kernel and stdlib. Loaded and running lists describe locally supplied applications.
* A callback receives `start(normal, Args)` and returns `{ok, Pid}`, `{ok, Pid, State}` or `{error, Reason}`. The controller links the root, runs declared local `start_phase/3` calls and preserves callback state. Without a state value it uses `[]`. A code-only application needs no callback.
* `stop/1` stops the named application. Optional `prep_stop/1` can replace the state. The controller sends shutdown to the root, waits for termination and invokes `stop/1`. A process trapping exits must handle shutdown. Unloaded project specifications can be loaded again by name.
* Temporary applications may exit independently. An unexpected permanent application exit or abnormal transient application exit signals a nonzero .NET host exit. An explicit stop is orderly. These policies control host termination, not child restart strategies.

The local controller reuses the managed kernel with CLR, BEAM or mixed callback modules. Existing external controllers retain their own protocol. Distributed placement, release upgrades, coordinated phases through application_starter and full OTP boot are outside this local host contract.

## Validate a private feed

From the repository root with the SDK pinned in global.json, run

```powershell
pwsh -File tools/validate-erlang-sdk.ps1
```

The script creates an isolated directory under artifacts/sdk-validation. Its NuGet.Config uses only the feed in that directory. To check the exported modules on a separate ERTS installation, supply -Oracle with the absolute path to OTP 29.2.1 erl.exe. The script does not install or publish packages globally.

From the generated directory, the two samples work together as follows.

```powershell
dotnet run --project SdkOrders/Orders.erlproj -- customer
dotnet publish SdkOrders/Orders.erlproj -c Release -p:ErlangHost=Both -o delivery
dotnet delivery/Orders.dll --erlang-backend=clr customer
dotnet delivery/Orders.dll --erlang-backend=beam customer
erl -noshell -pa delivery/otp/ebin -eval 'io:format("~p~n",[orders:main(["customer"])]), halt().'
```

Each successful run prints 42. The SDK passes arguments to main/1 as Erlang strings. main/0 takes no arguments. A two-element error tuple or abnormal process exit returns a nonzero status. The console host prints normal non-ok values. Use -- before a literal application argument that begins with --erlang-backend=.

## Automatic entry point

An executable can leave ErlangEntryPoint unset. The console template does so. For example, use this project with an exported main/1.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
</Project>
```

The SDK checks the effective exports of the application's own sources. Clr generation returns the preprocessed module exports. Beam generation exposes the image export table. The same candidate in both formats counts once. The SDK picks a unique main/1, falling back to a unique main/0 only when no main/1 exists. Private functions, comments and referenced libraries do not participate. Ambiguous candidates produce ERLSDK001. A missing entry is allowed only in automatic application mode. Set ErlangEntryPoint to an explicit exported function such as orders:start/1 to override discovery. Libraries need no entry point.

## Project settings

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangEntryPoint>orders:main/1</ErlangEntryPoint>
    <ErlangBackend>Both</ErlangBackend>
    <ErlangDefaultBackend>Clr</ErlangDefaultBackend>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../SdkPricing/Pricing.erlproj" />
  </ItemGroup>
</Project>
```

| Setting | Effect |
| --- | --- |
| OutputType | Library by default. Exe generates a .NET entry point. |
| ErlangStartApplication | Set true to ensure the OTP application before main or run it as a service without main. Default false. |
| ErlangEntryPoint | Optional module:function/0 or module:function/1. Explicit settings take precedence. |
| ErlangBackend | Clr by default. Beam embeds module images. Both generates both implementations. |
| ErlangSource | Automatically includes src/**/*.erl. Set Backend or DefaultBackend on individual items with Update. |
| ErlangDefaultBackend | Chooses Clr or Beam for dual-format modules. A launch option overrides this default for modules with both implementations. |
| ErlangModuleOverride | Executable item with Include set to a user module and Backend set to Clr or Beam. Controls split delivery and takes precedence over the launch option. Missing child packages fail restore. Unavailable implementations in ordinary packages fail at startup. |
| ErlangOtp | With Erlang.Otp.Sdk, declare a library requirement or override an inherited OTP backend in the host. See [transitive restore](OTP_PACKAGES.md#pass-requirements-through-nuget). |
| ErlangHost | DotNet by default. Otp exports BEAM files in ebin or application-specific lib directories. Both adds an otp subtree alongside the .NET host. Use a fresh output directory. |
| ErlangPackageLayout | Single, Unified or Split. If omitted, the SDK infers Single or Unified from the effective source backends. |
| ErlangLibraryBackend | Default delivery policy for user library catalogs. Choose Clr, Beam or Both. Inherits ErlangBackend in Erlang applications. |

The include directory is passed to both compilers. Module filenames must match simple unquoted Erlang names. The SDK inspects managed reference metadata at build time and registers matching catalogs on startup. Duplicate modules are rejected except for complementary implementations of the same split package family and version. Use trusted dependencies. A library records its own module defaults.

## Execution packages

| SDK source selection | Packages requested by the SDK | Execution assemblies for the sample |
| --- | --- | --- |
| Clr | Erlang.Net.Runtime.Clr | Erlang.Runtime.Clr.dll |
| Beam | Erlang.Net.Runtime | Erlang.Runtime.Beam.dll |
| Both or mixed | Both of the above | Both assemblies |

Dependencies contribute their own requirements. A CLR application referencing a BEAM-only library needs both engines. The aggregate Erlang.Net.Runtime brings in Erlang.Net.Runtime.Beam, the core, managed kernel and standard library. The CLR package uses the core through the managed libraries. A host can take Erlang.Net.Runtime.Beam directly for the register interpreter and core. Hybrid Erlang.Net.CSharp retains both engines for compatibility. Dynamic invocation of code supplied later requires shipping its engine up front.

## Inspect a BEAM file without executing it

Reference `Erlang.Net.Beam.Format` to read a module's structural metadata. Its only Erlang dependencies are Terms and Serialization. For example, inspect the OTP export from the sample.

```csharp
using Erlang;

var module = BeamFile.Read(File.ReadAllBytes("delivery/otp/ebin/orders.beam"));
Console.WriteLine(module.Module);
foreach (var import in module.Imports)
    Console.WriteLine($"{import.Module}:{import.Name}/{import.Arity}");
```

This reads chunk and atom tables, imports, exports and code header information. It does not resolve imports, validate the complete instruction stream, publish code or invoke on_load. The runtime loader still performs its own admission checks.

## Library distribution

| ErlangPackageLayout | Effective source backends | NuGet artifacts |
| --- | --- | --- |
| Single | All Clr or all Beam | One package and one implementation assembly |
| Unified | Both formats across the library, including a per-module mix | One package and one assembly carrying the configured implementations |
| Split | ErlangBackend=Both and every source Both | One catalog and independently restorable .Clr and .Beam packages |

Use separate output directories for alternate layouts of the same library. These commands illustrate mutually exclusive versions of one release.

```powershell
dotnet pack SdkPricing/Pricing.erlproj -c Release -o single -p:ErlangBackend=Clr -p:ErlangPackageLayout=Single
dotnet pack SdkPricing/Pricing.erlproj -c Release -o unified -p:ErlangBackend=Both -p:ErlangPackageLayout=Unified
```

Single and Unified keep their ordinary dependency graphs. A Unified package with per-module backends only offers both choices for sources compiled with Both. Incompatible layouts fail with ERLPACK001. Omitting the layout preserves the existing one-package behavior. Choose Split explicitly to let the consuming application omit entire variants.

```powershell
dotnet pack SdkPricing/Pricing.erlproj -c Release -o packages -p:ErlangPackageLayout=Split
```

Pack each library with every module set to Both. A ProjectReference to a second split library becomes a dependency on its catalog. Pack that dependency separately. Publish all three packages at one version. The root carries the module list in `erlang/net10.0/modules.v1.txt` and ordinary dependency edges. Each child carries its own assembly and engine requirements. Use a new version when migrating an old split family. Old roots still depend on both children. Use fresh caches and feeds when testing local rebuilds of the same version.

For example, Sample.orders depends on Sample.mathlib, which contains price and fee. Reference just the orders catalog in the executable.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangEntryPoint>app:main/0</ErlangEntryPoint>
    <ErlangBackend>Clr</ErlangBackend>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Sample.orders" Version="[1.2.3]" />
    <ErlangModuleOverride Include="price" Backend="Beam" />
  </ItemGroup>
</Project>
```

| Application policy | Sample.orders | Sample.mathlib |
| --- | --- | --- |
| Clr without overrides | .Clr | .Clr |
| Beam without overrides | .Beam | .Beam |
| Clr with price on Beam | .Clr | .Clr and .Beam |
| Beam with price on Clr | .Beam | .Clr and .Beam |
| Beam with price and fee on Clr | .Beam | .Clr |
| Both without overrides | .Clr and .Beam | .Clr and .Beam |

NuGet resolves the catalog graph first. The SDK adds exact child versions for each family during restore. Both catalogs stay in the cache. The publish directory receives the selected assemblies. In a mixed family the SDK pins unassigned modules to the single delivery policy. Choose Both for runtime switching of unpinned modules. ErlangHost=Otp needs Beam and ErlangHost=Both adds Beam for export. Use a fresh publish directory after changing policy and allow restore to run.

Use the updated SDK for catalog references. Explicit child references such as Example.Pricing.Clr work independently. Existing single packages and local project outputs retain their compiled contents. Selection operates on whole package variants, including transitive catalog references. It does not trim methods or remove explicit dependencies. Run `pwsh -File tools/validate-erlang-variants.ps1 -Feed <feed>` to reproduce the table.

For dynamic compilation reference Erlang.Net.Compiler explicitly. For hybrid projects use `dotnet add package Erlang.Net.Hybrid --version 0.1.0`. This metapackage depends on Erlang.Net.CSharp. Replace earlier references to the bare Erlang.Net identifier. The project folder, namespaces, runtime packages and Erlang.Otp.* packages retain their existing names. The existing explicit OTP compiler admission workflow for ErlangBeamSource remains separate.

## Shared build tasks

Erlang.Net.Sdk and Erlang.Otp.Sdk each include Erlang.Build.Tasks.dll. The SDK imports register the same MSBuild tasks. The standalone Erlang.Build.Tasks package is for custom build integrations. Use a private build dependency without adding either SDK when only the tasks are needed. The standalone package does not include a compiler.

```xml
<ItemGroup>
  <PackageReference Include="Erlang.Build.Tasks" Version="0.1.0" PrivateAssets="all" />
  <Source Include="math.erl" Backend="Clr" />
  <Source Include="vat.erl" Backend="Beam" />
</ItemGroup>
<Target Name="CheckLayout">
  <Erlang.Build.Tasks.ValidatePackageLayout Sources="@(Source)">
    <Output TaskParameter="EffectiveLayout" PropertyName="Layout" />
  </Erlang.Build.Tasks.ValidatePackageLayout>
  <Message Importance="high" Text="$(Layout)" />
</Target>
```

The example returns Unified. ResolveVariants and GeneratePublishReport use the SDK request files and resolved assets. RunSdkTool launches the compiler and OTP commands through MSBuild ToolTask with separate arguments. The runtime application does not need MSBuild, Erlang.Build.Tasks or the compiler. See [validation](validation/part-2656/README.md).

## Explain a publication

Publish an executable with Erlang.Net.Sdk or Erlang.Otp.Sdk. For a Release net10.0 build, the default reports are `obj/Release/net10.0/erlang-publish/report.md` and `report.json`. A runtime identifier adds its usual intermediate directory. Publish prints the Markdown path. To choose a different output directory for the two reports, use the following command.

```powershell
dotnet publish app.erlproj -c Release -p:ErlangPublishReportDirectory=reports
$report = Get-Content reports/report.json -Raw | ConvertFrom-Json
$report.Engines | Where-Object Name -eq Beam | Select-Object -ExpandProperty Paths
$report.Modules | Where-Object Selected -eq Beam
$report.Packages | Where-Object Id -eq Sample.mathlib.Beam
```

For the mixed orders example, price runs on Beam because of ErlangModuleOverride. Fee stays on Clr under the library policy. The Beam dependency path is `Sample.mathlib.Beam -> Erlang.Net.Runtime -> Erlang.Net.Runtime.Beam`. The format reader alone does not imply an interpreter. [Local project and OTP example](validation/part-2654/local.md) shows two independent paths to the Beam engine. [Sample Markdown](validation/part-2654/mixed.md) and [JSON](validation/part-2654/mixed.json) show the same publish.

* **Engines** records whether the corresponding DLL is present in the publish items. Paths show one shortest NuGet chain per retaining root. For an ERTS-only export these describe build dependencies even though both .NET engines are absent from the output. The package table preserves all immediate parents, including alternative routes. Managed OTP modules use the shared runtime and do not need a separate Managed engine.
* **Modules** describes the planned startup without launch flags. The report distinguishes source or library defaults, pins, single implementations and the OTP request origin. An OTP export has separate ERTS rows. C# user registrations are host-controlled. For old catalogs, generated types and resources can establish availability. An unknown preference or unreadable inventory is marked explicitly.
* **Packages** includes the restore graph, project references, versions, parents, reasons, dependency IDs and attributed publish files. A catalog can have zero files in the publish directory. **Files** lists the complete MSBuild publish items, including application files with no package owner.

JSON schema 1 describes ordinary application publication. The report does not execute dependency code, inspect dynamic registrations, infer runtime flags or audit stale files in an existing output directory. Trimming, bundling, native loading and custom changes after Publish are outside this contract. Keep a distinct report directory per simultaneous build. Archive only report.md and report.json. Intermediate input.txt contains local paths. Set `-p:ErlangPublishReport=false` to skip generating reports. Existing files remain in place.

## Find removable dependencies

Open the **Publication size and alternatives** section of report.md. In report.json, `Optimization` contains the measured length of each publish item, total bytes, direct references that also have a transitive path, independent alternatives and an optional comparison. Existing schema 1 fields are unchanged.

* **Keep startup selections** suggests module pins that let NuGet omit unused split siblings. It keeps the startup choices in this report. Review launch flags and dynamic loading before giving up a format.
* **Use planned OTP packages** considers removing explicit OTP family metapackages when the plan roots the required variants. Keep the ErlangOtp declarations and check any calls or registrations outside that plan.
* **Remove Clr** and **Remove Beam** show the source settings, library policy and module pins to review. Update existing overrides instead of adding duplicates. Apply source backend changes to the corresponding ErlangSource items. ChangedModules lists startup choices affected by the alternative. Blockers identify requirements that survive or a replacement whose availability needs a fresh restore. A blocked alternative gives no byte estimate.
* A redundant direct reference still has another route in the current graph. Check version constraints, compile assets, build targets and package metadata before removing it. The analyzer assumes no file savings from this alone.

Each alternative simulates reachability from the other restore roots, including active OTP choices and explicit references. EstimatedRemovedBytes counts only currently published files attributable exclusively to disappearing packages. A file counts once per alternative. Do not add the alternatives together. Changing policy can resize remaining assemblies or change the restore graph. The SDK never rewrites a project or removes a file.

### Measure a proposed change

Use separate, clean output and report directories for the same application, framework and runtime identifier. Keep the configuration and toolchain the same. The example assumes a Both application with dual-format dependencies and no conflicting overrides.

```powershell
dotnet publish app.erlproj -c Release -o ../out-before -p:ErlangPublishReportDirectory=../reports/before
$baseline = (Resolve-Path ../reports/before/report.json).Path
dotnet publish app.erlproj -c Release -o ../out-after -p:ErlangBackend=Clr -p:ErlangLibraryBackend=Clr -p:ErlangPublishReportDirectory=../reports/after "-p:ErlangPublishBaseline=$baseline"
(Get-Content ../reports/after/report.json -Raw | ConvertFrom-Json).Optimization.Comparison
```

SavedBytes is the previous total minus the current total, including changes to retained files. A negative value means growth. AddedFiles and RemovedFiles compare relative paths. Totals are uncompressed file lengths of the MSBuild publication, excluding the diagnostic reports. Missing files prevent complete sizing. Use a baseline produced by a sizing-aware SDK. An incompatible baseline fails report generation with ERLRPT001.

See [before](validation/part-2655/both.md), [after](validation/part-2655/optimized.md) and [measured examples](validation/part-2655/measurements.json).

## Boundaries

Erlang.Runtime.Beam.dll owns instruction execution, registers, stack frames, matching and receive execution. The core binds a typed provider once through the .NET assembly resolver. An absent engine raises NotSupportedException on attempted execution. Loading an engine after the first binding attempt is unsupported. The common runtime retains linking, validation, module lifecycle, shared primitives and the dispatch bridge. Its BEAM format dependency supports these host services in CLR-only applications. The core has no assembly reference to the interpreter. The deployment contract does not include arbitrary engine replacement. Both variants include the managed bootstrap. An application callback owns its process tree. The SDK does not stage on_load callbacks, run native releases or implement arbitrary rebar3 builds. OTP output includes participating BEAM images and declared application resources. Plain exports require an OTP installation. See [standalone OTP release](#standalone-otp-release) for bundled ERTS and application delivery. No trimming, NativeAOT or single-file guarantee is made.

The compiler and CLR assembly share the existing Erlang.Compiler namespace. Recompile consumers that referenced moved types directly in an earlier Erlang.Compiler.dll. Source definitions, local functions and module fingerprints retain the canonical representation. The parser, compiler passes, CLI and Roslyn stay outside ordinary SDK application output.
