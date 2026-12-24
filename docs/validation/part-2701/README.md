# Inline Erlang on Windows

## Reproduce the checks

1. Use the repository SDK, PowerShell 7, Node.js, Visual Studio 2026 Community with the editor SDK and VS Code. Run from the repository root.
2. Build both examples, run the positive tests and check missing prerequisites. The process test waits for printing before sending the stop tuple. The negative builds must report a C# syntax error in the unprocessed file. The isolated runtime probe must fail loading Erlang.Runtime.
3. Build the language server and stage both extensions. Run the classifier probe in a fresh PowerShell process. It loads the packaged extension against installed VS 18 editor assemblies and uses internal constructors that can change across VS updates.
4. Run the host probe on a Windows desktop. Set `-Ide` to the Common7/IDE folder and `-Code` to Code.exe if installed elsewhere. It uses a fresh Code data directory, an extension development host and a separate Visual Studio root suffix. Logs are under the printed artifacts directory.

```powershell
pwsh -NoProfile -File tests/Erlang.Hybrid.Tests/verify.ps1
dotnet build src/Integration/Erlang.LanguageServer -c Release -m:1
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj -t:Pack -m:1
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj -t:Pack -m:1
pwsh -NoProfile -File tests/Erlang.Hybrid.Tests/classifier.ps1
pwsh -NoProfile -File tests/Erlang.Hybrid.Tests/verify-editors.ps1
```

## Local results

| Check | Result |
| --- | --- |
| SDK verification | Passed. Both greeting projects, missing runtime, disabled preprocessing, 300 CLR comparisons, tuple and nested generators, guard failure, editor maps, PDB and runtime bindings |
| Visual Studio MSBuild 18.11.1 | Built InlineErlang with prebuilt references and shared compilation disabled |
| VSIX packaging | Both pack targets passed |
| Visual Studio component | Packaged classifier passed against a real editor text buffer in PowerShell |
| VS Code desktop | Failed before host assertions. Repeated launches with new profiles and crash reporting disabled hit Mojo platform channel access denied (0x5), exit -2147483645 |
| Visual Studio desktop | Failed before project build. A fresh root suffix and redirected writable profile directories still produced registry root hive initialization failure (0x80070005), exit -1 |

## Desktop retry

The first run from a regular user shell loaded C# in VS Code 1.133.0 and passed capture completion. Definition lookup returned no matching location despite a valid map on disk. The provider now checks project obj directories directly before falling back to workspace search. A Node regression test covers excluded build output. The host test logs trust, document state and returned locations.

Visual Studio treated quoted command switches as file names. The runner now puts the project first, quotes only arguments containing spaces and puts /Log last. The Windows PowerShell argument check passed. The next run identified the actual VS Code blocker. The new profile reported an untrusted workspace and the provider declined symbol lookup before reading maps. The automated check now opens only a temporary copy of Program.cs and its matching map, with trust prompts disabled for that fixture. The extension retains its trust guard. Visual Studio accepted the arguments and started building the full repository solution, including missing projects in a sparse checkout. The script now creates a one-project solution and uses prebuilt dependencies. Both revised paths need a fresh desktop run.

## Open interactive windows

Run this from the repository root after staging the extension and building the sample.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/Erlang.Hybrid.Tests/verify-editors.ps1 -Interactive
```

The interactive mode opens the original project with normal trust prompts. VS Code uses the staged development extension. Visual Studio opens a separate ErlangInlineUI profile without installing the VSIX. Open Program.cs from Solution Explorer. This mode leaves the windows open and skips the automated assertions. Omit the switch for the background tests.

## Remaining desktop checks

The host script checks VS Code capture completion, definition, references and rename preview. The Visual Studio command checks a project build through devenv. It does not install a VSIX or exercise the UI.

Install the built extension in a disposable Visual Studio profile. Open InlineErlang/Program.cs, check keyword completion inside the block and verify that C# outside the block keeps its original classification. Repeat in VS Code with C# tooling enabled. Edit the list without rebuilding and verify that stale rename edits are unavailable. Rebuild and check the preview again.

In each IDE, debug InlineProcesses with a managed debugger. Break on io:format, inspect Name in __erlBindings, continue and verify one greeting and normal termination. Record actual stepping locations and any C# parser diagnostics. The PDB and callback tests alone cannot verify the interactive debugger.
