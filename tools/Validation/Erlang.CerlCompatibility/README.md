# Core Erlang syntax compatibility

The C# implementation in [Compiler/CoreErlang](../../../src/Otp/Managed/Erlang.Otp.Stdlib/Compiler/CoreErlang) belongs to the existing managed library assembly. It implements the compiler application's `cerl` module and uses ordinary immutable Erlang terms with the tuple layouts in `core_parse.hrl`. Select `Managed("cerl", ["erlang", "lists"])` and explicitly select both dependencies before runtime startup. Neither the compiler's generated pass nor a BEAM image supplies these C# exports.

The [snapshot runner](../../../docs/validation/part-2748/cerl/run.ps1) requires PowerShell 7.4+, .NET SDK 10.0.400, a local OTP Git repository containing tag OTP-29.2.1, and a matching OTP installation. From the repository root, pass the actual oracle binary directory in `$OracleBin`.

```powershell
& ./docs/validation/part-2748/cerl/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -WithTests
```

A shorter development run uses local ordinary artifacts. The OTP tools are needed for fixture generation only.

```powershell
$run = 'artifacts/cerl'
$tool = 'tools/Validation/Erlang.CerlCompatibility'
$stdlib = 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp'
$compiler = 'src/Otp/Original/Development/Erlang.Otp.Compiler.Beam/Otp/ebin'
$runner = "$tool/bin/Release/net10.0/Erlang.CerlCompatibility.dll"
dotnet build $tool -m:1 -c Release
escript "$tool/capture.escript" $run
dotnet $runner "$run/cerl.etf" Managed
dotnet $runner "$run/cerl.etf" Beam $stdlib $compiler
foreach ($source in 'core_SUITE.erl','compile_SUITE.erl','core_SUITE_data/nif.erl') {
    $name = Split-Path $source -Leaf
    git -C ../otp show "OTP-29.2.1:lib/compiler/test/$source" > "$run/$name"
}
escript "$tool/suites.escript" $run
dotnet $runner "$run/cerl-suite.etf" Suite
```

## What is checked

- The strict runtime enforces the selected C# owners. The runner checks the set of captured MFAs against the oracle and selected exports and checks each source owner. The isolated replay additionally excludes the BEAM interpreter, original images and pinned helper resources. It runs without PATH or Erlang settings.
- The original replay selects the repository's `cerl`, `io_lib`, `maps` and `lists` images, plus shared `erlang` and `erts_internal` primitives. All direct `cerl` imports must be exported. `io_lib` is a trusted original with registry imports for its unrelated functions. The exercised path uses its self-contained Unicode character and string quoting clauses. There is no general `io_lib` selection in the managed replay.
- Compare exact values including annotations, integer and float map keys, signed zero, list tails, tuple and cons folding, bit sizes, pattern variables, opaque records and nested metaprogramming trees. Local and external ETF functions are identity-only inputs to `is_literal_term/1`. An attempted invocation fails the run.
- Exceptions include the class, reason and complete stack up to depth 32, including the distinction between argument lists and arities, BIF error metadata and OTP source locations. Only the capturing escript itself and its callers are dropped from the oracle stack.
- The tag has no dedicated `cerl_SUITE`. The separate mixed run publishes the original `cerl_trees` image and digest-checked `core_SUITE` and `compile_SUITE`, compiled with `export_all` and unchanged helper bodies. The selected target remains managed. The oracle supplies real Core trees produced by compilation of the suite's `nif.erl` with three flag sets. The .NET run inspects these trees without invoking any NIF. Additional helpers exercise variable translation, comparison of maps and compiler annotations. This is bounded helper coverage. Full Common Test and whole-compiler round trips remain separate work.
- Recorded allocation and peak working set include host work. They do not measure guest heap usage or establish throughput.
