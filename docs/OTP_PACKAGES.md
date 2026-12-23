# OTP application packages

For user applications see [OTP applications in .erlproj](ERLANG_SDK.md#otp-applications-in-erlproj). ErlangOtp selects implementations of OTP modules. ErlangApplicationDependency declares requirements in an application descriptor. ProjectReference and PackageReference deliver user application assets.

The local feed targets .NET 10 and OTP 29.2.1. All examples use version 0.1.0. Configure the feed in NuGet.Config before opening the project. Use a fresh NUGET_PACKAGES directory when replacing a local build with the same version.

## Select modules in the application

A pure Erlang application can mix OTP implementations independently of the format of its own modules.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangEntryPoint>probe:main/0</ErlangEntryPoint>
    <ErlangBackend>Clr</ErlangBackend>
  </PropertyGroup>
  <ItemGroup>
    <ErlangOtp Include="queue" Backend="Beam" />
    <ErlangOtp Include="lists" Backend="Clr" />
  </ItemGroup>
</Project>
```

Save the following as src/probe.erl and run `dotnet run --project App.erlproj`. Publish with `dotnet publish App.erlproj -c Release`. The .NET host starts the selected modules. A standalone Erlang/OTP host uses its own installed libraries.

```erlang
-module(probe).
-export([main/0]).
main() -> queue:len(queue:from_list([1,2,3])).
```

A C# application can use the same resolver without the Erlang compiler.

```xml
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ErlangOtp Include="queue" Backend="Clr" />
  </ItemGroup>
</Project>
```

```csharp
await using var runtime = await Erlang.Otp.OtpApplication.StartAsync();
foreach (var module in runtime.LibrarySelection.Modules)
    System.Console.WriteLine($"{module.Module} {module.Backend}");
```

The C# example selects queue and lists on CLR. Switching queue to Beam selects both on BEAM. Explicitly pinning lists to Managed changes only lists. Selecting erl_comment_scan on Managed brings in string, unicode, unicode_util and lists across SyntaxTools and Stdlib. Declare requirements in each library that uses them. The final host combines package declarations and local requests. The resolver does not infer dynamic calls from user code.

## Pass requirements through NuGet

A library can request OTP modules independently of the format of its own Erlang code. For example, put this in Leaf.erlproj and add a leaf module that calls queue:len/1.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <PackageId>Demo.Leaf</PackageId>
    <ErlangBackend>Both</ErlangBackend>
  </PropertyGroup>
  <ItemGroup>
    <ErlangOtp Include="queue" Backend="Beam" />
  </ItemGroup>
</Project>
```

Run `dotnet pack Leaf.erlproj -c Release -o local`. The package contains `erlang/net10.0/otp.v1.json` with `{"queue":"Beam"}`. A library's own runtime references remain ordinary NuGet dependencies. The OTP request is data so that the final application can change it. A C# library can declare the same items with Microsoft.NET.Sdk and Erlang.Otp.Sdk.

Suppose Demo.Middle references Demo.Leaf through a regular PackageReference and calls leaf:main/0. Pack both packages into a configured source. This host references only Demo.Middle.

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangEntryPoint>probe:main/0</ErlangEntryPoint>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Demo.Middle" Version="1.0.0" />
    <ErlangOtp Include="lists" Backend="Clr" />
    <ErlangModuleOverride Include="leaf" Backend="Beam" />
  </ItemGroup>
</Project>
```

Here queue runs on Beam, its lists dependency runs on Clr, and the imported user module leaf runs on Beam. The same OTP declarations work in a C# executable with `OtpApplication.StartAsync()`. The user-module override belongs to the Erlang.Net.Sdk .NET executable host.

* App-level ErlangOtp with an explicit Backend wins for that module, including when two libraries disagree. An item without Backend preserves the inherited choice. An explicit Auto asks for automatic selection.
* Equal package requests merge. A concrete library request takes precedence over Auto or an empty request. Different concrete requests require an application decision. OTP0001 lists the module and requesting package versions.
* ErlangModuleOverride takes precedence over the runtime --erlang-backend flag and the library default. For [split user libraries](ERLANG_SDK.md#library-distribution) it also determines which variants NuGet installs. Set ErlangLibraryBackend to Both to keep both formats available for unpinned modules. Other library types retain their declared outputs. An unavailable module or representation fails at startup. Duplicate or invalid override declarations fail at build.
* Per-module execution choices cannot remove an engine explicitly required by a user assembly. When switching an OTP module, the host recomputes dependencies and drops unneeded OTP variants. Use a new publish directory to check the resulting file set.

The SDK runs an isolated NuGet discovery restore for an executable with project or user package references. It reads the selected versions in the target framework graph and loads each declaration once, including dependencies reached along several paths. The final restore adds the selected OTP dependencies. A normal build reads the final assets file. After changing references or backend pins, restore before using --no-restore. The intermediate discovery files live under obj/otp-discovery. The final host must opt into Erlang.Otp.Sdk. Older packages without manifests and libraries without the declaration target need explicit host items for their own requirements. These examples target net10.0 with standard PackageReference restore.

## Switch between a local project and a package

Use the same OTP SDK version in the application and in each library declaring requirements. A library can use Erlang.Net.Sdk or Microsoft.NET.Sdk. Intermediate projects without requirements can use the ordinary .NET SDK. Put the reference choice in the consuming project.

```xml
<ItemGroup>
  <ProjectReference Include="../Middle/Middle.erlproj"
                    Condition="'$(UseLocalLibraries)' == 'true'" />
  <PackageReference Include="Demo.Middle" Version="1.0.0"
                    Condition="'$(UseLocalLibraries)' != 'true'" />
  <ErlangOtp Include="lists" Backend="Clr" />
  <ErlangModuleOverride Include="leaf" Backend="Beam" />
</ItemGroup>
```

```powershell
dotnet publish App.erlproj -c Release -p:UseLocalLibraries=true -o ../out/local
dotnet publish App.erlproj -c Release -p:UseLocalLibraries=false -o ../out/package
```

The switch is an ordinary MSBuild property defined by these conditions. Pass it to both restore and build if using separate commands. Switching references needs a new restore. The examples use implicit restore and separate publish directories. They do not require deleting obj. Configure the local library with the package's PackageId and Version to keep the same provenance labels. Keep the library's declarations and available user module formats aligned with the package version you are comparing.

The SDK walks the framework graph selected by NuGet. For each local project it asks MSBuild for GetErlangOtpRequirements, the same target used during pack. A project without this target contributes no declarations of its own. Its transitive dependencies are still visited. Local declarations respect evaluated conditions and imports. The host reads only the manifests returned for the active projects. It never scans arbitrary obj folders for old requirements. This supports an all-local chain, packages behind local projects and a mix of local and packaged roots. A shared dependency contributes once. Conflict rules and application pins are identical for both sources.

For diagnostics, the existing Package field in inherited.json identifies each selected NuGet graph node by ID and version, including projects. project-manifests.txt maps active local project files to declaration files under obj. Keep this path index local. The package contains only the library's portable OTP declaration alongside its usual NuGet assets. See [the switching test](../tools/validate-otp-switch.ps1).

## How restore works

1. The SDK reads ErlangOtp items before CollectPackageReferences. Names and backend values are case sensitive. Each item is both a root and an optional pin. Duplicate roots and missing variants fail the build.
2. ErlangOtpDefaultBackend sets the policy for unpinned modules. Supported values are Auto, Managed, Clr and Beam. Without this property, a single distinct explicit Clr or Beam choice propagates to dependencies. Other configurations use Auto, which prefers Managed where available and uses Beam elsewhere. An explicit Managed choice always requires a real implementation.
3. The resolver visits each module once. Managed edges follow runtime startup requirements. Beam and Clr use reviewed dependency sets for 11 Stdlib modules and static image imports elsewhere, excluding self and the built-in erlang and erts_internal providers. Calls computed at run time can require additional explicit roots. Optional external imports such as proper_types and eqc_gen are diagnosed when reached.
4. Restore requests only the selected variant packages and their bootstrap dependencies. Build writes requests.txt, inherited.json, packages.txt, plan.json and OtpApplication.g.cs under obj/&lt;configuration&gt;/net10.0/otp. The inherited list retains package requests even after an override. The plan identifies explicit roots, requesting packages or the first edge to an inferred dependency. Cyclic module graphs such as sets and proplists do not require cyclic NuGet dependencies.
5. ProcessRuntime checks ownership and selected imports before returning a runtime. CLR definitions publish into the same registry as Managed and BEAM. Native primitives are bound to the selected code image for both local and remote calls. The startup snapshot includes the actual backend and declared dependencies. The application backend switch leaves the OTP plan unchanged.

## Install artifacts directly

| Package family | Scope and runtime payload |
| --- | --- |
| Erlang.Otp.Stdlib.Managed, Erlang.Otp.Kernel.Managed | Existing C# implementations and bootstrap services. The runtime requires both bootstrap assemblies. |
| Erlang.Otp.Erts.Managed, Erlang.Otp.SyntaxTools.Managed | Dependency packages exposing existing implementations in Core and the bootstrap assemblies. |
| Erlang.Otp.&lt;App&gt;.Clr | One generated assembly per module in the application and Erlang.Net.Runtime.Clr. No VM requirement. |
| Erlang.Otp.&lt;App&gt;.Beam | Existing original image assembly and Erlang.Net.Runtime with the VM. The archive also contains OTP source for reference. |
| Erlang.Otp.&lt;App&gt; | Convenience package installing all available variants for that application. |
| Erlang.Otp.Sdk | Restore and startup generator. No SDK binary in the application output. |

Direct PackageReference installs assets. Use the SDK items for automatic module resolution or construct RuntimeLibrarySelection yourself with RuntimeModuleSelection.Managed, the original package selectors and ModuleDefinition.SelectClr. Package granularity is an OTP application. Selecting one module can therefore install additional unused DLLs. Managed registration is available for 29 modules across four families. The two engines share Core and bootstrap services. Publishing a pure CLR or Managed sample excludes the BEAM VM. Selecting only BEAM or Managed in a C# host excludes the CLR engine.

The catalog contains 1,323 modules across 34 applications. Another 43 examples in the compiler corpus are excluded. Static imports can overestimate the modules actually invoked. Native libraries, third-party services, dynamic calls and callback ordering need independent validation. Automatic startup rejects modules requiring explicit on_load staging. Package availability and successful CLR initialization do not establish OTP execution parity.

## Build the feed

Build and pack the [base feed](ERLANG_SDK.md) with the original OTP packages enabled. Then run from the checkout on Windows with Python 3, PowerShell 7, Git, tar, .NET SDK 10.0.400, a matching OTP installation with sources and an OTP checkout containing the pinned commit.

```powershell
./tools/pack-otp.ps1 -OtpRoot $Installation -OtpRepository $OtpCheckout -Feed artifacts/erlang-feed
./tools/validate-otp-packages.ps1 -Feed artifacts/erlang-feed
./tools/validate-otp-transitive.ps1 -Feed artifacts/erlang-feed
./tools/validate-otp-switch.ps1 -Feed artifacts/erlang-feed
```

An existing verified release preparation directory containing headers and public-key can be passed via -PreparedRoot instead of -OtpRepository. The pack script verifies the pinned queue, compiles the source corpus, checks generated outputs and validates original image bytes and CLR identities before adding 71 local archives. No upload step is included. See [package evidence](validation/part-2650/README.md), [transitive restore checks](validation/part-2651/README.md) and [project switching checks](validation/part-2652/README.md).

## User library catalogs

Erlang.Net.Sdk and Erlang.Otp.Sdk share a single discovery restore and the [same build tasks](ERLANG_SDK.md#shared-build-tasks). A C# executable using Microsoft.NET.Sdk with Erlang.Otp.Sdk defaults to Clr for user libraries. Set ErlangLibraryBackend to Beam or Both as needed. C# hosts still register user modules themselves. ErlangOtp selects OTP implementations independently. Explicit runtime dependencies can retain additional engines.

For SDK development against a trusted existing local feed from this same OTP baseline, run `dotnet tools/Build/Erlang.Otp.Sdk/bin/Release/net10.0/Erlang.Otp.Sdk.dll pack-sdk . <feed>` after building the tool in Release. This rebuilds only the OTP SDK, indexing reference images and reading generated type metadata from existing CLR packages. Use full pack when changing the corpus or compiler.

## Publication diagnostics

Both SDKs write one [publication report](ERLANG_SDK.md#explain-a-publication) per executable. OTP rows use the same plan as generated startup. RequestedBy identifies the application, an inherited library requirement or the importing module. Dependencies list the selected module edges even when the graph is cyclic. Managed bootstrap, explicit package references and transitive runtime dependencies remain visible independently of the selected module list.

## Review extra OTP variants

The [size analysis](ERLANG_SDK.md#find-removable-dependencies) checks explicit aggregate OTP references against the active OTP plan. In the [aggregate example](validation/part-2655/Meta.md), lists uses Managed while the family reference installs both engines. Keeping the declaration and removing that direct aggregate reference gives [this publication](validation/part-2655/Lean.md). Check host registration and dynamic use before applying the suggestion. A module selected on Beam or Clr requires its engine until its plan changes.
