# OTP application packages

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

The C# example selects queue and lists on CLR. Switching queue to Beam selects both on BEAM. Explicitly pinning lists to Managed changes only lists. Selecting erl_comment_scan on Managed brings in string, unicode, unicode_util and lists across SyntaxTools and Stdlib. In a library ecosystem, declare entry modules in the final host project. The resolver does not scan user code or merge separate projects' startup plans.

## How restore works

1. The SDK reads ErlangOtp items before CollectPackageReferences. Names and backend values are case sensitive. Each item is both a root and an optional pin. Duplicate roots and missing variants fail the build.
2. ErlangOtpDefaultBackend sets the policy for unpinned modules. Supported values are Auto, Managed, Clr and Beam. Without this property, a single distinct explicit Clr or Beam choice propagates to dependencies. Other configurations use Auto, which prefers Managed where available and uses Beam elsewhere. An explicit Managed choice always requires a real implementation.
3. The resolver visits each module once. Managed edges follow runtime startup requirements. Beam and Clr use reviewed dependency sets for 11 Stdlib modules and static image imports elsewhere, excluding self and the built-in erlang and erts_internal providers. Calls computed at run time can require additional explicit roots. Optional external imports such as proper_types and eqc_gen are diagnosed when reached.
4. Restore requests only the selected variant packages and their bootstrap dependencies. Build writes requests.txt, packages.txt, plan.json and OtpApplication.g.cs under obj/&lt;configuration&gt;/net10.0/otp. The plan records the first requesting edge. Cyclic module graphs such as sets and proplists do not require cyclic NuGet dependencies.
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
```

An existing verified release preparation directory containing headers and public-key can be passed via -PreparedRoot instead of -OtpRepository. The pack script verifies the pinned queue, compiles the source corpus, checks generated outputs and validates original image bytes and CLR identities before adding 71 local archives. No upload step is included. See [Windows evidence](validation/part-2650/README.md).
