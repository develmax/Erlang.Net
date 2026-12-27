# Erlang.Net for Visual Studio and VS Code

Open a pure Erlang project, inspect the functions in a module and debug the same code on CLR or BEAM. Both editors start Erlang.LanguageServer over standard input and output. Install .NET 10 for your architecture and make dotnet available to the editor process.

## Visual Studio 2026

Close Visual Studio and install the VisualStudio VSIX. After restarting, check Manage Extensions, then create an Erlang console project. The extension includes console, library and EUnit templates. Select a feed containing the matching Erlang.Net.Sdk before restoring. Build the generated project before starting the debugger. The editor targets the Windows x64 and ARM64 18.x shells. An older shell cannot load this VSIX.

## VS Code

Choose Extensions → Install from VSIX and select the VSCode package. Open the project directory containing the .erlproj. Open src/demo.erl from the SdkDebug sample, set a breakpoint at line 7 and run **Erlang.Net: Debug on Clr**. For a comparison, build with ErlangBackend set to Both and choose the Beam command. An executable project needs a valid entry point. A library alone cannot start a debugging session.

## Diagnose a failure

1. Run dotnet build on the same project from the editor terminal. SDK resolution happens before project properties, so put NuGet.Config in the workspace or a parent folder.
2. If restore succeeds but navigation fails, verify that the VSIX contains server/Erlang.LanguageServer.dll and the API catalog. VS Code keeps these under extension/.
3. If a breakpoint stays unbound, check the launch backend and rebuild the selected project. Debugging a generated module and debugging a loaded BEAM image follow different execution paths.
4. For a managed service callback, debug the C# host separately. An Erlang source breakpoint does not step through arbitrary CLR methods.
