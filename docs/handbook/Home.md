# Erlang.Net developer handbook

Compile Erlang to BEAM, generate C# for a .NET application, or host Erlang processes in a C# service. The compatibility baseline is OTP 29.2.1. Coverage varies by module and execution path.

## Start with a working program

Use a Windows x64 checkout, PowerShell 7 and .NET SDK 10.0.400. From the repository root run

```powershell
$env:DOTNET_PROCESSOR_COUNT = '4'
$env:DOTNET_DefaultStackSize = '2000000'
pwsh -File examples/Interop/run-sketches.ps1
```

Expect a typed list containing 6, 4, 6, a timed gate with two passes, an explicitly closed gate with one pass and two successful host runs. Each assertion throws on a mismatch. The second host loads bytecode compiled from the same policy. The [cookbook](Cookbook.md) explains the messages and failure cases.

## Choose an integration

| Goal | Entry point | First decision |
| --- | --- | --- |
| Ship an Erlang application | [SDK walkthrough](Applications.md) | Which backends must run after deployment? |
| Call Erlang from C# | [Cookbook](Cookbook.md) | Does the function require a mailbox or a runtime? |
| Extend the compiler or runtime | [Component catalog](Components.md) | Which layer owns the change? |
| Work with an editor | [Visual Studio and VS Code](Editors.md) | Which project and backend will the debugger launch? |
| Prepare packages | [Release guide](Releases.md) | Dry run, full tag or individual component? |

## Check compatibility

Start with the [project guide](https://github.com/develmax/Erlang.Net/tree/main/docs/project-guide.md) for compiler flags and test commands. Check the [module readiness report](https://github.com/develmax/Erlang.Net/tree/main/docs/MODULE_READINESS.md) and [known semantic differences](https://github.com/develmax/Erlang.Net/tree/main/docs/semantic-differences.md) before depending on a function. A matching BEAM file demonstrates compiler output for that input. It does not establish that all instructions, native calls or operating system integrations run on .NET.

## Maintain these pages

Edit [docs/handbook](https://github.com/develmax/Erlang.Net/tree/main/docs/handbook) in the main repository. Use relative Markdown filenames for other chapters and absolute GitHub URLs for sources. Run `python -m pip install Markdown==3.8.2` then `python tools/Build/handbook.py`. Open artifacts/handbook/site/index.html locally. The same run prepares a Wiki mirror. The generated Handbook-Index lists the mirrored chapters.
