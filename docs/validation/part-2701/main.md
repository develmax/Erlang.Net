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

Visual Studio treated quoted command switches as file names. The runner now puts the project first, quotes only arguments containing spaces and puts /Log last. The Windows PowerShell argument check passed. The next run identified the actual VS Code blocker. The new profile reported an untrusted workspace and the provider declined symbol lookup before reading maps. The automated check now opens only a temporary copy of Program.cs and its matching map, with trust prompts disabled for that fixture. The extension retains its trust guard. Visual Studio accepted the arguments and started building the full repository solution, including missing projects in a sparse checkout. The script now creates a one-project solution and uses prebuilt dependencies. The desktop retry passed completion, definition, references and rename in VS Code 1.133.0 before the mixed language change. Visual Studio 18.11.4 rebuilt the example and produced the expected output. Automatic NuGet restore reported missing project details. A separate forced dotnet restore succeeded.

## Open interactive windows

Run this from the repository root after staging the extension and building the sample.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/Erlang.Hybrid.Tests/verify-editors.ps1 -Interactive
```

The interactive mode opens the original project with normal trust prompts. VS Code uses the staged development extension. Visual Studio opens a separate ErlangInlineUI profile without installing the VSIX. Open Program.cs from Solution Explorer. This mode leaves the windows open and skips the automated assertions. Omit the switch for the background tests.

## Stage the Visual Studio editor component

After creating the profile once, close the test IDE windows. Use the following command only for the isolated test profile. It copies the packaged files into its Extensions directory, registers the package identity and path in the experimental profile’s ExtensionManager\\EnabledExtensions key with VsRegEdit, preserves the previous component cache under a unique backup name, refreshes the profile and checks the VS 18 MEF catalog. The normal Visual Studio profile is untouched.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/Erlang.Hybrid.Tests/verify-editors.ps1 -Interactive -StageVsExtension
```

The initial manual launch had no VSIX. Copying the package subsequently populated extension metadata but left the old editor catalog in place. Rebuilding the catalog alone did not enable the package. The registration step mirrors the value in a working VS 18 experimental profile. Verify discovery and actual rendering separately. Run classifier.ps1 to check both sample files against Visual Studio text buffers. Run editor.js after the sample build for the VS Code token and map checks.

The VS Code TextMate test used the installed C# grammar and tokenizer with the staged injection. Both source.cs and source.erlang-mixed classified the opening erl in plain and process blocks as keyword.control.erl.erlang. The attribute expression classified lists as a function and X as a variable. The Node checks also assert the semantic keyword token and ignore markers in ordinary strings.

## C# coloring without a marker

The desktop screenshots confirmed Erlang coloring in both IDEs but showed reduced C# classification in the Visual Studio mixed view. The updated editor detects raw blocks on open. Ordinary strings, comments, attribute-only files and a class named erl stay in C# mode. The packaged classifier probe tests these boundaries. The VS Code tests cover detection and map offsets with the marker removed.

Run `dotnet run --project tests/Erlang.Hybrid.Roslyn.Tests` from the repository root. The test uses SDK Roslyn workspaces to classify a masked copy of the five-block sample. It checks types, methods, locals and a lambda parameter, plus unchanged offsets, line breaks and source document. It does not verify the active Visual Studio theme or MEF composition.

## Mixed completion and hover

Run `dotnet run --project tests/Erlang.Hybrid.Roslyn.Tests` to exercise Roslyn's completion service, resolved method hover, capture scope and element property lookup. The headless Windows editor script also sends framed requests to the packaged local server. It checks seven completion cases and four hover cases before launching the IDEs. The VS Code host asserts Ctrl+Space suggestions and hover provider results on the sample.

The local server checks passed for Console.WriteLine, numbers.Count, captures, OTP functions and record properties. The packaged Visual Studio assembly returned the lists:sum signature and documentation when loaded in Windows PowerShell. The Visual Studio build reported CS1702 for System.Collections.Immutable version unification. Verify the providers in a running IDE before declaring UI coverage.

## Remaining desktop checks

The host script checks VS Code capture completion, definition, references and rename preview. The Visual Studio command checks a project build through devenv. It does not install a VSIX or exercise the UI.

Open InlineErlang/Program.cs and check the mixed editor colors, keyword completion inside the block and the absence of C# parser errors for Erlang syntax. Check Calculator.cs separately for colored Erlang in the attribute and normal C# services outside it. Repeat in VS Code with C# tooling enabled. Edit the list without rebuilding and verify that stale rename edits are unavailable. Rebuild and check the preview again.

In each IDE, debug InlineProcesses with a managed debugger. Break on io:format, inspect Name in __erlBindings, continue and verify one greeting and normal termination. Record actual stepping locations and any C# parser diagnostics. The PDB and callback tests alone cannot verify the interactive debugger.
