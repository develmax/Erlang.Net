# Part 2665 validation

Windows x64, SDK 10.0.400, OTP 29.2.1, Visual Studio 2026 Community 18.11 and VS Code in isolated profiles. All package checks used a private local feed with fresh caches. Only the experimental profile received the extension. No upload to NuGet or Marketplace.

## Results

| Area | Evidence |
| --- | --- |
| [Language server](language.txt) | 31 checks including EPP conditionals, parameterized macros, header definitions, lint, type warnings, opaque boundaries, branch bindings, edits and reference OTP compilation. |
| [Visual Studio](semantic-vs.txt) | 11 checks including stepping on CLR and BEAM, IntelliSense, the Error List, applying Implement gen_server callbacks via Quick Actions, preserving the return warning and clearing it after a manual source correction. The saved fixture also compiled with erlc -Werror. |
| [VS Code](editor.txt) | 14 checks in the extension host. Applied the callback quick fix and a branch-local rename. Checked diagnostics, type hover and CLR/BEAM debugging. |
| [Debug protocol](debug.txt) | 39 checks with the rebuilt SDK, including mixed projects, tail calls, included source, variables and exception handling. |
| [Templates](vtest.txt) | 2 checks covering desktop MSBuild and both EUnit cases. |
| [Packages](packages.json) | Both archives passed ZIP integrity tests. Compared all 95 server files by SHA-256. The same compiler DLL is in the extensions and local SDK, Compiler, Tool and CSharp packages including both CSharp tool paths. |
| [Solution](build.txt) | Release solution, no warnings or errors. The language server was also rebuilt and both hosts tested after the final callback catalog change. |

The 97 checks count each named assertion group once. Callback contracts cover the 57 modules with callback declarations in the pinned inventory. Compared required name/arity sets with each installed module's behaviour_info(callbacks) minus behaviour_info(optional_callbacks), totaling 210 required callbacks. This is independent of runtime implementation and callback business logic. The original compiler rejected the incomplete gen_server with warnings as errors and accepted the repaired source and separate branch rename fixture.

## Reproduction

From a restored repository root, use a local copy of the part 2663 package feed. Set Feed to its absolute path, OtpRoot to the installed OTP root and use separate new directories for each Work parameter. After building, verify the editor scripts against the generated Release server and packaged extensions.

```powershell
dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q
dotnet build src/Integration/Erlang.LanguageServer --no-restore -c Release -m:1 -p:BuildProjectReferences=false
dotnet build src/Integration/Erlang.Net.Sdk --no-restore -c Release -m:1 -p:BuildProjectReferences=false
dotnet pack src/Compiler/Erlang.Compiler --no-build -c Release -m:1 -o $Feed
dotnet pack src/Integration/Erlang.Net.Sdk --no-restore -c Release -m:1 -p:BuildProjectReferences=false -o $Feed
dotnet pack src/Integration/Erlang.CSharp.MSBuild --no-build -c Release -m:1 -o $Feed
dotnet pack tools/Build/Erlang.Tool --no-build -c Release -m:1 -o $Feed
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
py -3 tools/validate-erlang-language.py --erlc "$OtpRoot/bin/erlc.exe"
pwsh -NoProfile -File tools/validate-erlang-debug.ps1 -Feed $Feed -Python py -Work $DebugWork
pwsh -NoProfile -File tools/validate-erlang-ide.ps1 -Feed $Feed -Work $EditorWork
pwsh -NoProfile -File tools/validate-erlang-vs2026.ps1 -Feed $Feed -Work $TemplateWork
```

Follow the [previous host setup](../part-2664/README.md) with the new VSIX in the dedicated ErlangNetValidation experimental instance. Use a new isolated Sample directory with insight.erl and no semantic.erl. The script creates and edits its own file there.

```powershell
pwsh -NoProfile -File tools/validate-erlang-visualstudio.ps1 -ProcessId $TestId -Sample $Sample -IntelliSense -Semantics
& "$OtpRoot/bin/erlc.exe" -Werror -o $Sample "$Sample/semantic.erl"
py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output artifacts/otp2665/bindings.json
dotnet tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll readiness docs artifacts/tests.json artifacts/otp2665/readiness
```

## Recovery and scope

The first active-form filter hid source directives consumed by EPP. Keep source directives for navigation and use expanded locations for executable forms. Independent branch variables initially merged eagerly. Join their bindings only on subsequent use. The editor host test handles nonbreaking spaces in Markdown. A duplicate unterminated-string report was resolved by retaining the lexer error when no tokens are available. The first OTP comparison found four mismatches. Handle whitespace after terminators, quoted callback names and the tuple syntax for optional callbacks. Final comparison had zero differences.

Updated the affected compiler input hashes in four nested plans. Verified [21167 inputs across nine plans](plans.json) and [5423 raw evidence bindings](bindings.json). Regenerated [readiness](../../MODULE_READINESS.md) using the existing 10746-test report and part-2636-literals comparison. The full runtime suite was not rerun. No byte-equality, complete type proof, dynamically resolved rename or project-specific transform claim. See the [editor guide](../../ERLANG_SDK.md#semantic-analysis-and-safe-edits).
