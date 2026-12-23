# Part 2664 validation

Windows x64, .NET SDK 10.0.400, Visual Studio Community 2026 18.11, isolated Visual Studio and VS Code profiles. The language server reads the pinned OTP 29.2.1 inventory and retained source files during build. This gate uses the matching part 2663 local SDK feed. No package upload or installation into a normal editor profile.

## Reproduce

Use the repository root, a restored solution, and the Release build of the existing dependencies. Feed points to the part 2663 packages. Work and EditorWork are fresh isolated directories.

```powershell
dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q
dotnet build src/Integration/Erlang.LanguageServer -c Release --no-restore -m:1 -p:BuildProjectReferences=false
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
py -3 tools/validate-erlang-language.py
pwsh -NoProfile -File tools/validate-erlang-ide.ps1 -Feed $Feed -Work $EditorWork
pwsh -NoProfile -File tools/validate-erlang-vs2026.ps1 -Feed $Feed -Work $Work
```

For the Visual Studio host test, deploy the unpacked VSIX to the dedicated experimental profile and run devenv /RootSuffix ErlangNetValidation /UpdateConfiguration. Copy examples/SdkCompilerDebug into a disposable Sample directory. Use a NuGet.Config pointing at Feed and empty Directory.Build.props and Directory.Build.targets projects. Add [insight.erl](../../ERLANG_SDK.md#shared-language-service) at the sample root. Start that instance with the absolute Sample/src/demo.erl path. Wait for the document to open and use its process ID as TestId.

```powershell
pwsh -NoProfile -File tools/validate-erlang-visualstudio.ps1 -ProcessId $TestId -Sample $Sample -IntelliSense
py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output artifacts/otp2664/bindings.json
dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2664/readiness
```

## Results and limits

| Area | Evidence |
| --- | --- |
| Protocol | [17 checks](language.txt). The synthetic 250-module case asserts parse counts on repeated references and a single unsaved edit. Three additional runs produced identical check logs. These are functional assertions without a timing claim. |
| VS Code | [11 checks](editor.txt) with the actual extension host, including semantic tokens, signature help, cross-file rename edits, code actions and two debugger runs. |
| Visual Studio | [8 checks](visualstudio.txt) against the IDE, covering CLR/BEAM stops, step into the header, variables, continuation, signature documentation and the completion list. Other LSP methods have protocol coverage. No assertion of color rendering or interactive rename approval in Visual Studio. |
| Template regression | [2 checks](vtest.txt) including desktop MSBuild and both EUnit rows. |
| Payload | [Package hashes and counts](packages.json). Checked ZIP integrity and compared the 94 server files by relative path and SHA-256. Verified the server against the Release binary. The final VS Code archive differs from the extension host test only in README.md. |
| Build | [Solution build](build.txt) and scoped C# source layout checks. |
| Runtime evidence | [5423 raw evidence bindings](bindings.json), [nine plans](plans.json) with 21167 input checks. Regenerated [readiness](../../MODULE_READINESS.md) from the existing 10746-test report, retaining the previous immutable part-2636-literals comparison. No new runtime test or compatibility claim. |

The first Visual Studio fixture had mixed line endings and blocked automation with a modal prompt. Declined normalization in the disposable profile and used consistent CRLF for the scripted run. The completion command can return E_FAIL when the popup is already present. The test requires actual list content. Simple spec extraction missed typed parameters in gen_server:start_link. The final catalog uses compiler tokens to split nested parameter types.

The catalog describes declared APIs, including entries lacking a source spec. See the [editor guide](../../ERLANG_SDK.md#shared-language-service) for conditional processing, static reference and rename limits.
