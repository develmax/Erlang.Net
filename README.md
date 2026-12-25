<img src="docs/brand/erlang-net.svg" alt="Erlang.Net" width="96" />

# Erlang.Net

[![Build and test](https://img.shields.io/github/actions/workflow/status/develmax/Erlang.Net/validate.yml?branch=main&label=build%20and%20test&logo=github)](https://github.com/develmax/Erlang.Net/actions/workflows/validate.yml)
[![Code quality](https://github.com/develmax/Erlang.Net/actions/workflows/code-quality.yml/badge.svg?branch=main)](https://github.com/develmax/Erlang.Net/actions/workflows/code-quality.yml)
[![Latest release](https://img.shields.io/github/v/release/develmax/Erlang.Net?label=release)](https://github.com/develmax/Erlang.Net/releases/latest)
[![NuGet SDK](https://img.shields.io/nuget/v/Erlang.Net.Sdk?label=NuGet&logo=nuget)](https://www.nuget.org/packages/Erlang.Net.Sdk)
[![SDK downloads](https://img.shields.io/nuget/dt/Erlang.Net.Sdk?label=SDK%20downloads)](https://www.nuget.org/packages/Erlang.Net.Sdk#versions-body-tab)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue)](LICENSE)

Erlang.Net is an Erlang compiler and runtime for .NET 10 and .NET 11, written in C#. Compile Erlang to BEAM or C# and run supported modules on .NET.

The runtime includes Erlang terms, local processes and selective receive. See [Contributing](CONTRIBUTING.md) to report a difference from OTP, improve an example or submit a patch.

| Goal | Start here |
| --- | --- |
| Produce a `.beam` file for an Erlang VM | [Compiler inputs and release comparison](docs/project-guide.md#erlang-to-beam) |
| Load bytecode and call an exported function in .NET | [BEAM host and dependencies](docs/project-guide.md#beam-on-net) |
| Build generated `.g.cs` into a .NET application | [C# generation and registration](docs/project-guide.md#erlang-to-c) |

**Compatibility target** — [Erlang/OTP 29.2.1](reference-baseline.json). In the [Windows release comparison](docs/validation/part-2641/README.md#repeated-image-checks), the target compiler passes matched **1,201/1,366 BEAM files** byte for byte. Reproducing the prebuild with a separate compiler profile and regenerated schemas matched **1,366/1,366**. See [runtime and C# validation](docs/validation/part-2643/README.md) for coverage and limitations.

## Developer handbook

[Start here](docs/handbook/Home.md) · [Erlang.Net Web roadmap](docs/implementation-roadmap.md#erlangnet-web-roadmap) · [Components](docs/handbook/Components.md) · [Six executable sketches](docs/handbook/Cookbook.md) · [Release engineering](docs/handbook/Releases.md) · [Wiki](https://github.com/develmax/Erlang.Net/wiki) · [Pages](https://develmax.github.io/Erlang.Net/)

## Pure Erlang projects

[Build the local Erlang.Net.Sdk feed](docs/ERLANG_SDK.md) to run .erlproj applications and pack libraries for CLR, BEAM or both. See the [orders application](examples/SdkOrders) and [pricing library](examples/SdkPricing). The SDK defaults to .NET 10 and uses the OTP 29.2.1 reference baseline. For .NET 11, use `dotnet new erlang-console --Framework net11.0` with the dual-target templates or set `<TargetFramework>net11.0</TargetFramework>` in the `.erlproj`. See [building both targets](docs/handbook/Releases.md#build-without-publishing).

## Quick start

Use PowerShell 7 on Windows x64 and the .NET SDK pinned in [global.json](global.json) (10.0.400) or the [tested 10.0.404 setup](docs/project-guide.md#sdk-selection). Start at the checkout root in a new PowerShell session with no existing `artifacts/quickstart` folder. This example uses the compiler in the checkout and requires no Erlang installation.

```powershell
$env:DOTNET_DefaultStackSize = '2000000'
$env:DOTNET_PROCESSOR_COUNT = '4'
New-Item -ItemType Directory artifacts/quickstart | Out-Null
Set-Location artifacts/quickstart
dotnet build ../../tools/Build/Erlang.Tool -c Release -m:1 -p:RunAnalyzers=false -p:UseSharedCompilation=true
$tool = '../../tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll'
@'
-module(answer).
-export([value/0]).
value() -> 40 + 2.
'@ | Set-Content answer.erl -Encoding ascii
dotnet $tool compile-beam answer.erl answer.beam
dotnet $tool compile answer.erl answer.g.cs
Get-Item answer.beam, answer.g.cs
```

The build limits CPU use, increases the .NET thread stack and skips analyzers for this smoke test. Both files should have nonzero lengths. The commands leave you in `artifacts/quickstart`. Continue with [Run both outputs](docs/project-guide.md#run-both-outputs) to call `answer:value/0` and check for **42**.

## Explore the project

- [Embed Erlang in C#](examples/Embedding) · Choose a syntax, run six independent examples or configure an existing .NET project.

- [Inline Erlang with Roslyn](examples/InlineErlang) · Use `erl { ... }`, capture C# variables or implement a partial method.
- [Embedded Erlang in C# step by step](examples/HybridBasics) · Start with an expression, receive a message, then greet a caller and stop.
- [Four runnable scheduler projects](examples/Schedulers) · Reserve inventory, analyze logs, replay a booking race and switch a live ledger between policies.
- [Build and test](docs/project-guide.md#build-and-test) · [Hybrid application example](examples/HelloHybrid) · [Project layout](docs/project-layout.md)
- [Architecture](docs/architecture.md) · [Runtime library selection](docs/RUNTIME_LIBRARY_SELECTION.md) · [Scheduler strategies and live switching](docs/scheduler-strategies.md) · [Module readiness](docs/MODULE_READINESS.md)
- [Compatibility](docs/COMPATIBILITY.md) · [Semantic differences](docs/semantic-differences.md) · [Progress](docs/PROGRESS.md) · [Next steps](docs/NEXT_STEPS.md) · [Changelog](CHANGELOG.md)

## Support development

If you use Erlang.Net, you can support its maintenance, testing, and documentation. Donations are optional.

[Patreon](https://www.patreon.com/develmax) · [Boosty](https://boosty.to/develmax/donate) · [YooMoney](https://yoomoney.ru/to/4100119529133322) · [PayPal](https://paypal.me/develmax)

## License

Original Erlang.Net code is licensed under the [Apache License 2.0](LICENSE). Third-party code and data retain their own terms. See the [license texts and notices](licenses/README.md) and [OTP port register](docs/OTP-PORTS.md).
