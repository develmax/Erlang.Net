# Embedded Erlang validation

Local Windows x64 checkout on 2026-12-24. SDK 10.0.400, .NET runtime 10.0.11, two logical processors exposed to .NET and DOTNET_DefaultStackSize=2000000. The local branch starts at the HybridBasics checkpoint. The validation scope is the new integration, the sample applications, the touched formatter inputs and the two editor packages.

## Functional checks

```powershell
pwsh -File tests/Erlang.Hybrid.Tests/verify.ps1
dotnet build src/Integration/Erlang.LanguageServer -c Release -m:1 -p:RunAnalyzers=false
dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj -t:Pack -m:1
dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj -t:Pack -m:1
```

- InlineErlang printed six lines with values `4, 16`, `20`, `7`, `Error`, `808` and `20`. The output directory contained the host, its DLL, symbols and two JSON files. No Erlang assembly was present.
- InlineProcesses printed `Hello World`. The verification mode checked automatic fallback to the process for self/0, list capture, a receive binding of -7 at the callback for erlang:abs/1, and a portable PDB sequence point on the io:format line. The test passed again after formatting DebugChecks.cs.
- HybridBasics printed `Hello World`. The new harness passed 300 comparisons with a C# loop on arrays, lists and lazy enumerables plus checked overflow, case guards, tuple patterns, source mapping and negative diagnostics. The Node test checked regions, references and rejection of a stale map.
- Focused source layout reported zero remaining changes. Both VSIX packages built locally. No IDE was modified, extensions published or Marketplace version changed. The packaging checkout includes only a subset of original OTP source headers, so these files are development artifacts.
- During development the generator omitted generic arguments in partial signatures. Preserving Roslyn type parameters fixed the IEnumerable case. A compiler invocation begun before DebugSites.cs existed failed to include it. Re-evaluation of the project included the new file. Windows sandbox pipe restrictions required file-based diagnostic capture.
- No full repository CI run, independent OTP differential run, interactive editor session or live breakpoint inspection. PDB and callback checks are automated evidence for the debugger plumbing only.

## Release microbenchmark

```powershell
dotnet build tests/Erlang.Hybrid.Tests -c Release -m:1 -p:RunAnalyzers=false
$exe = 'tests/Erlang.Hybrid.Tests/bin/Release/net10.0/Erlang.Hybrid.Tests.dll'
foreach ($i in 1..5) { dotnet $exe bench }
$env:DOTNET_TieredCompilation = '0'
foreach ($i in 1..5) { dotnet $exe bench }
```

Five fresh processes per configuration. Each implementation warmed up with 100 calls and then evaluated 1,000 sums of squared even numbers over the same array of 10,000 integers. The benchmark checks the final checksum. Times are milliseconds per 1,000 calls. Allocations are bytes per call on the current thread, truncated to integers.

| JIT | Method | Five times in ms | Median ms | Bytes per call |
| --- | --- | --- | ---: | --- |
| Default | foreach | 100.81, 126.30, 74.00, 75.55, 104.53 | 100.81 | 32 |
| Default | LINQ | 173.34, 102.41, 151.85, 118.86, 126.27 | 126.27 | 48 |
| Default | Inline | 24.94, 13.55, 25.58, 10.75, 17.46 | 17.46 | 0, 0, 4, 0, 0 |
| Tiering off | foreach | 64.57, 73.08, 65.41, 185.39, 98.58 | 73.08 | 32 |
| Tiering off | LINQ | 114.26, 101.96, 126.37, 199.00, 96.35 | 114.26 | 48 |
| Tiering off | Inline | 199.12, 116.81, 195.01, 232.08, 116.75 | 195.01 | 32 |

The rank reversed with tiering disabled. The fixed run order, JIT adaptation and concurrent host load limit comparisons. These are smoke measurements of one typed operation. Do not infer a general speed advantage or zero overhead.
