# Erlang.Net for Visual Studio 2026

Create an Erlang project from a template, build it with MSBuild and inspect Erlang terms and processes in Visual Studio.

[Documentation](https://develmax.github.io/Erlang.Net/) · [Examples](https://github.com/develmax/Erlang.Net/tree/main/examples) · [SDK on NuGet](https://www.nuget.org/packages/Erlang.Net.Sdk) · [Source](https://github.com/develmax/Erlang.Net) · [Report an issue](https://github.com/develmax/Erlang.Net/issues/new)

## Start a project

1. Install [Visual Studio 2026](https://visualstudio.microsoft.com/downloads/) on Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) for your machine. Make sure `dotnet` is on your PATH.
2. Close Visual Studio, run the downloaded VSIX and reopen the IDE. Check **Extensions → Manage Extensions**.
3. Choose **Create a new project**, search for **Erlang** and select the console template. Restore from a NuGet source that provides `Erlang.Net.Sdk`.
4. Build the project. Open the generated `.erl` file, set a breakpoint on a body expression and start debugging.

## Choose a template

| Template | Use it for |
| --- | --- |
| Console | Run an Erlang entry point and step through calls. |
| Library | Share modules with another project. Use an executable host to debug the library. |
| EUnit | Write tests and run them with `dotnet test` from the project folder. |

## Explore your application

- **Edit Erlang** with syntax diagnostics, OTP completions and navigation from the bundled language server.
- **Compare backends** using the [SdkDebug example](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkDebug). Set `<ErlangBackend>Both</ErlangBackend>` in the project to build for the CLR and the Erlang.Net BEAM runtime.
- **Inspect processes** in Erlang Processes and follow runtime activity in Erlang Observer.

## Compatibility and troubleshooting

This extension targets Visual Studio 2026 (18.x) on Windows x64 and Windows 11 on Arm64. It runs Erlang.Net projects on .NET. If restore fails, run `dotnet build` in the project directory and check the SDK version and NuGet sources. If a breakpoint stays unbound, confirm the selected backend and rebuild the executable.

[Project guide](https://github.com/develmax/Erlang.Net/blob/main/docs/handbook/Applications.md) · [Cookbook](https://github.com/develmax/Erlang.Net/blob/main/docs/handbook/Cookbook.md) · [Releases](https://github.com/develmax/Erlang.Net/releases)
