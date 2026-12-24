# Build, deploy and inspect an Erlang application

## Start with a private feed

Run the following in a clean repository at the development version. Use .NET SDK 10.0.400. The build produces the toolchain and runtime assemblies. The pack project consumes those outputs.

```powershell
dotnet build Erlang.Net.slnx -c Release -m:1
dotnet msbuild tools/Build/PackErlang.proj -m:1
$feed = (Resolve-Path artifacts/erlang-feed).Path
$work = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
Copy-Item examples/SdkOrders, examples/SdkPricing $work -Recurse
Set-Location $work
$env:NUGET_PACKAGES = Join-Path $work 'cache'
'<configuration><packageSources><clear/></packageSources></configuration>' | Set-Content NuGet.Config
dotnet nuget add source $feed --name local --configfile NuGet.Config
dotnet publish SdkOrders/Orders.erlproj -c Release -m:1 -p:ErlangBackend=Both -o out
dotnet out/Orders.dll --erlang-backend=clr customer
dotnet out/Orders.dll --erlang-backend=beam customer
```

Both calls should print **42**. Run this in a separate shell so the cache override expires when the shell closes. When using a release archive, extract the feed and change the SDK suffix in both .erlproj files to the release version. The pricing library has its own application version.

## Read the project

```xml
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangBackend>Both</ErlangBackend>
    <ErlangEntryPoint>orders:main/1</ErlangEntryPoint>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../SdkPricing/Pricing.erlproj" />
  </ItemGroup>
</Project>
```

The SDK resolves before project settings. A missing SDK usually means that the parent NuGet.Config cannot see the requested version. Check the absolute feed path and the cache before changing application code. The entry point names a module, function and arity. Changing it requires a matching export.

| Backend | Publish when | Verification |
| --- | --- | --- |
| Clr | All application modules can use generated code | Run the CLR entry point without the BEAM engine |
| Beam | Application bytecode is required | Confirm the image and its dependencies load in the target runtime |
| Both | Operators need a backend choice | Compare the two runs against the same input and expected result |

## Continue with a real project

- [SdkApplications](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkApplications) covers application metadata and dependencies. Keep the OTP application version distinct from a NuGet library version.
- [SdkTests](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkTests) covers EUnit discovery. Allow the required test SDK source when restoring tests. The isolated application feed above intentionally has no public source.
- [SdkLifecycle](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkLifecycle) and [SdkRelease](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkRelease) cover application startup and release layout. Inspect the output directory for runtime dependencies before deployment.
- [SdkCompilerDebug](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkCompilerDebug) and [SdkDebug](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkDebug) help distinguish compiler diagnostics from a debugger launch failure.
- For installed references, split packages, EPP inputs, project templates and analysis options use the [full SDK reference](https://github.com/develmax/Erlang.Net/tree/main/docs/ERLANG_SDK.md).

## Build individual files

From the repository root after the solution build, run

```powershell
$tool = 'tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll'
$source = 'examples/Interop/Host/routing_policy.erl'
dotnet $tool compile-beam $source artifacts/routing_policy.beam
dotnet $tool compile $source artifacts/routing_policy.g.cs
```

The BEAM image goes through the loader. The generated source must be compiled and its module registered. Use [HelloBeam](https://github.com/develmax/Erlang.Net/tree/main/examples/HelloBeam) to inspect prepared images and [HelloHybrid](https://github.com/develmax/Erlang.Net/tree/main/examples/HelloHybrid) for the MSBuild flow. A file with includes needs the header and library search paths used at build time.
