# Erlang.Net for VS Code

Open a trusted folder containing an executable Erlang.Net.Sdk project. Configure its NuGet feed and install .NET 10. Select ErlangBackend Both in the project to use either engine. Use the Command Palette commands **Erlang.Net: Debug on Clr** or **Erlang.Net: Debug on Beam**. Set a breakpoint on the first line of a body expression. Inspect bound variables, expand terms, hover or add a variable name to Watch. Step into calls, over expressions and out of functions.

A launch.json configuration can specify type erlang-net, request launch, project, backend, args and stopOnEntry. F12 navigates static calls by module, name and arity. Shift+F12 finds references. Ctrl+Shift+O lists functions.

This profile rebuilds local .erlproj sources with probes. It targets the .NET host. Original ERTS debugging, conditional breakpoints, expression evaluation and arbitrary nested expression stops are outside this profile. Debugging can change process timing and tail-call behavior. Rebuild normally before publishing.
