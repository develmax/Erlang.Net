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
| ErlangBackend | Clr by default. Beam embeds module images. Both generates both implementations. |
| ErlangSource | Automatically includes src/**/*.erl. Set Backend or DefaultBackend on individual items with Update. |
| ErlangDefaultBackend | Chooses Clr or Beam for dual-format modules. A launch option overrides this default for modules with both implementations. |
| ErlangModuleOverride | Executable item with Include set to a user module and Backend set to Clr or Beam. Takes precedence over the launch option. Unavailable choices fail at startup. |
| ErlangOtp | With Erlang.Otp.Sdk, declare a library requirement or override an inherited OTP backend in the host. See [transitive restore](OTP_PACKAGES.md#pass-requirements-through-nuget). |
| ErlangHost | DotNet by default. Otp exports standalone ebin files. Both adds otp/ebin alongside the .NET host. Use a fresh output directory. |
| ErlangPackageLayout | Ordinary pack creates a single library package. Split creates a metapackage and version-matched .Clr and .Beam packages for a Both library. |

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

```powershell
dotnet pack SdkPricing/Pricing.erlproj -c Release -o packages -p:ErlangPackageLayout=Split
```

Use a fresh feed and cache for each rebuild of an unchanged package version. Install Example.Pricing.Clr or Example.Pricing.Beam for one representation, or Example.Pricing for the pair. Each variant has its own assembly and intermediate output. Split targets a single library at a time. Package dependent libraries separately.

For dynamic compilation reference Erlang.Net.Compiler explicitly. For hybrid projects Erlang.Net brings in Erlang.Net.CSharp. The existing explicit OTP compiler admission workflow for ErlangBeamSource remains separate.

## Boundaries

Erlang.Runtime.Beam.dll owns instruction execution, registers, stack frames, matching and receive execution. The core binds a typed provider once through the .NET assembly resolver. An absent engine raises NotSupportedException on attempted execution. Loading an engine after the first binding attempt is unsupported. The common runtime retains linking, validation, module lifecycle, shared primitives and the dispatch bridge. Its BEAM format dependency supports these host services in CLR-only applications. The core has no assembly reference to the interpreter. The deployment contract does not include arbitrary engine replacement. Both variants include the managed bootstrap. The SDK host does not start an OTP supervision tree, stage on_load callbacks, run native releases or implement arbitrary rebar3 builds. OTP output consists of the participating BEAM images. External OTP applications and native dependencies must be supplied by that installation. The exported files alone are not a self-contained ERTS release. No trimming, NativeAOT or single-file guarantee is made.

The compiler and CLR assembly share the existing Erlang.Compiler namespace. Recompile consumers that referenced moved types directly in an earlier Erlang.Compiler.dll. Source definitions, local functions and module fingerprints retain the canonical representation. The parser, compiler passes, CLI and Roslyn stay outside ordinary SDK application output.
