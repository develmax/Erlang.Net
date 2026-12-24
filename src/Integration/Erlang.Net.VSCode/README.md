# Erlang.Net for VS Code

Navigate Erlang modules, inspect processes and step through the same function on the CLR or the Erlang.Net BEAM runtime.

[Documentation](https://develmax.github.io/Erlang.Net/) · [Examples](https://github.com/develmax/Erlang.Net/tree/main/examples) · [SDK on NuGet](https://www.nuget.org/packages/Erlang.Net.Sdk) · [Source](https://github.com/develmax/Erlang.Net) · [Report an issue](https://github.com/develmax/Erlang.Net/issues/new)

## Try it with a breakpoint

1. Install [VS Code](https://code.visualstudio.com/) 1.95 or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run `dotnet --list-runtimes` in the integrated terminal and check for `Microsoft.NETCore.App 10.x`.
2. Open the [SdkDebug sample](https://github.com/develmax/Erlang.Net/tree/main/examples/SdkDebug) as a trusted folder. Run `dotnet build DebugDemo.erlproj`.
3. In [src/demo.erl](https://github.com/develmax/Erlang.Net/blob/main/examples/SdkDebug/src/demo.erl#L7), set a breakpoint on `Total = price:add(Order)`. Open the Command Palette and run **Erlang.Net: Debug on Clr**.
4. Expand `Order` in Variables and step into `price:add/1`. Run **Erlang.Net: Debug on Beam** to compare the same call on the other backend.

## In the editor

| Task | How |
| --- | --- |
| Explore a module | Use **Go to Symbol in Editor** for functions, **Go to Definition** for static calls and **Find All References** for callers. |
| Write Erlang | Get OTP completions, signature help, semantic highlighting and syntax diagnostics from the bundled language server. |
| Refactor | Use scoped rename and code actions. Review generated and dynamic calls separately. |
| Inspect a running application | Search processes, switch to the supervisor tree or sample the Observer view. |

## Save a debug configuration

In a workspace with several projects, specify the executable explicitly in `.vscode/launch.json`.

```json
{
  "version": "0.2.0",
  "configurations": [
    {
      "type": "erlang-net",
      "request": "launch",
      "name": "Debug Demo on CLR",
      "project": "${workspaceFolder}/DebugDemo.erlproj",
      "backend": "Clr",
      "stopOnEntry": true
    }
  ]
}
```

Set `ErlangBackend` to `Both` in the project to switch between `Clr` and `Beam`. A library needs an executable host. Debug sessions rebuild local sources with probes, which can affect process timing. Rebuild normally before shipping.

## Compatibility

One VSIX serves desktop VS Code on Windows, Linux and macOS where the extension host can run .NET 10. For remote workspaces, install .NET on the remote host. A browser-only session cannot start the language server. Debugging targets Erlang.Net applications running on .NET. Attaching to a standalone Erlang/OTP VM is unsupported.

[Application guide](https://github.com/develmax/Erlang.Net/blob/main/docs/handbook/Applications.md) · [Cookbook](https://github.com/develmax/Erlang.Net/blob/main/docs/handbook/Cookbook.md) · [Visual Studio edition](https://marketplace.visualstudio.com/items?itemName=erlang-net.ErlangNet)
