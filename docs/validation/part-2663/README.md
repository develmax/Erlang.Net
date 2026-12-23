# Part 2663 validation

Windows x64, .NET SDK 10.0.400, Visual Studio Community 2026 18.11, desktop MSBuild 18.11.1, local OTP 29.2.1. All extension experiments used dedicated profiles. No public package push or Marketplace installation. Reuse the matching local package set from part 2662 with Erlang.Net.Sdk rebuilt from this part. Use a fresh cache for 0.1.0.

## Visual Studio project checks

These observations are separate from the counted script checks. Build the VSIX, deploy its unpacked content to a private experimental extension directory and run devenv /RootSuffix ErlangNetValidation /UpdateConfiguration. Launch only that instance. Use a local NuGet.Config and a new solution under the cache-isolated test root. The [guide](../../ERLANG_SDK.md#visual-studio-2026) supplies the solution type. The project UI was exercised with DTE and UI Automation.

* Open a solution with Calc, Demo and Unit. Both consumers reference Calc by relative ProjectReference. Calc exports arithmetic:add/2. Demo calls arithmetic:add(20, 22) and Unit asserts the result is 42 using EUnit. All three loaded. Source files, project and NuGet dependencies were visible. Build Solution returned LastBuildInfo 0.
* Run All Tests showed two passed rows for the addition case. In Demo properties, the Erlang page displayed the compile target combo box. Manage NuGet Packages showed Browse, Installed, the package source selector and installed version 0.1.0. No interactive package edits or property save round trips claimed.
* Open Demo/src/hello.erl, place the caret at line 5 column 17 and invoke Edit.GoToDefinition. The active document changed to Calc/src/arithmetic.erl. The experimental devenv process launched the packaged language server. The first plain code content type did not activate LSP. Using the VS remote code content type fixed activation.
* File > New Project, search Erlang. The results contained Erlang Console, Erlang Library and Erlang EUnit Tests. The initial nested template lost the source during creation. With explicit target filenames, creating NewConsole wrote the .slnx, .erlproj and src/hello.erl. Build Solution returned 0 and dotnet NewConsole.dll printed hello_world. Library and test template checks use archive expansion and desktop MSBuild. They were not separately created through the wizard.
* The VS Code host exposed a drive-letter URI escaping issue. Reproduced with file:///d%3A/ and corrected file lookup and outgoing URIs. Both VSIX packages passed ZIP checks and contain byte-identical server files. The SDK package contains Sdk/Erlang.xaml.

## Commands

From the repository root with Release prerequisites built, set Feed to the local package directory, OtpRoot to the installed OTP root and Oracle to its bin/erl.exe. For each Work argument use a fresh directory. For the Visual Studio debugger test use the isolated process ID launched with the compiler debug sample src/demo.erl and pass the sample directory as Sample.

```powershell
dotnet pack src/Integration/Erlang.Net.Sdk -c Release -m:1 --no-restore -p:BuildProjectReferences=false -o $Feed
dotnet build src/Integration/Erlang.LanguageServer -c Release -m:1 --no-restore -p:BuildProjectReferences=false
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj
pwsh -NoProfile -File tools/validate-erlang-vs2026.ps1 -Feed $Feed -Work $Work
```

| Check | Command and evidence | Result |
| --- | --- | --- |
| Visual Studio | `pwsh -NoProfile -File tools/validate-erlang-visualstudio.ps1 -ProcessId $TestId -Sample $Sample`, [checks](visualstudio.txt) | 6 PASS |
| DAP | `pwsh -NoProfile -File tools/validate-erlang-debug.ps1 -Feed $Feed -Python py -Work $Work`, [checks](debug.txt) | 39 PASS |
| VS Code | `pwsh -NoProfile -File tools/validate-erlang-ide.ps1 -Feed $Feed -Work $Work`, [checks](editor.txt) | 7 PASS |
| Test SDK | `pwsh -NoProfile -File tools/validate-erlang-tests.ps1 -Feed $Feed -OtpRoot $OtpRoot -Work $Work`, [checks](tests.txt) | 21 PASS including deliberate failures |
| Release | `pwsh -NoProfile -File tools/validate-erlang-release.ps1 -Feed $Feed -OtpRoot $OtpRoot -Work $Work`, [checks](release.txt) | 12 PASS |
| Applications | `pwsh -NoProfile -File tools/validate-erlang-applications.ps1 -Feed $Feed -Oracle $Oracle -Work $Work`, [checks](apps.txt) | 33 PASS |
| Lifecycle | `pwsh -NoProfile -File tools/validate-erlang-lifecycle.ps1 -Feed $Feed -Oracle $Oracle -Work $Work`, [checks](life.txt) | 35 PASS |
| Layouts | `pwsh -NoProfile -File tools/validate-erlang-layouts.ps1 -Feed $Feed -Work $Work`, [checks](layouts.txt) | 25 PASS |
| Variants | `pwsh -NoProfile -File tools/validate-erlang-variants.ps1 -Feed $Feed`, [checks](variants.txt) | 15 PASS |
| Language SDK | `pwsh -NoProfile -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle`, [checks](base.txt) | 17 PASS |
| Solution | `dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q`, [build](build.txt) | 0 errors and warnings |
| Source | `py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output artifacts/otp2663/bindings.json`, [bindings](bindings.json) and [plans](plans.json) | 5,423 rows and 21,167 inputs |


Desktop template checks: [vtest.txt](vtest.txt). The first debugger automation pass observed the correct line before frame values became available. After confirming the actual stopped frame and Args, automation now waits for the expected frame and value on both steps. The same assertions passed for both engines.

Regenerated readiness using the existing artifacts/tests.json report (10746 passed) and the previous immutable part-2636-literals comparison. The full runtime suite was not rerun. All nine [plan digests](plans.json) were checked against 21167 inputs. The separate raw source check covers 5423 rows. Scoped source layout and whitespace checks cover the change.
