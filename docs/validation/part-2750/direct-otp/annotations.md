# Managed erl_anno

The existing Part 2703 provider handles all 19 public functions. Its registration and the generated module counts stay unchanged. The [focused report](annotations-results.json) binds the OTP source, BEAM, handwritten C# files and direct inputs to their SHA-256 digests. This comparison used Windows x64, SDK 10.0.400 and OTP 29.2.1 with ERTS 17.1.4.

## Changes and observations

On a raw annotation list, OTP performs arithmetic even when `is_anno/1` would reject the location. For example, `erl_anno:end_location([{location,1.5},{text,"x\n"}])` returns `2.5`. The prior Managed provider raised `badarith`. The updated implementation uses OTP arithmetic on these inputs and keeps the integer fast path.

The old lookup leaked the stack from `lists:keyfind/3`. In the source, only the lookup expression is protected. Lookup failures become `badarg` at `anno_info/3` line 507 or `anno_info/2` line 518. An unexpected successful tuple raises `try_clause` outside that handler. The new code retains the relevant caller continuations, uses the actual failing arguments and honors the runtime backtrace depth. The comparison below uses depth eight.

| Route | Values or exception class and reason | Guest stacks | Exact overall |
|---|---:|---:|---:|
| [Previous Managed](annotations-before.json) | 4,228/4,242 | 0/1,870 | 2,359/4,242 |
| [Managed](annotations-final-Managed.json) | 4,242/4,242 | 1,870/1,870 | 4,242/4,242 |
| [Original BEAM on .NET](annotations-final-Beam.json) | 4,242/4,242 | 1,870/1,870 | 4,242/4,242 |
| [Isolated Managed](annotations-final-Isolated.json) | 4,242/4,242 | 1,870/1,870 | 4,242/4,242 |

The [capture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/annotation_capture.hrl) executes all 12 test functions of OTP's unmodified `erl_anno_SUITE` with empty Config. It observes 1,462 public calls, adds 2,780 controls and applies each input separately for a consistent guest stack boundary. Ten compiler warnings from the upstream test source are recorded. Two captures produced identical bytes. The harness checks the target owner before and after replay and explicitly selects `erlang` and `lists`. Each strict route also rejects two incomplete graphs by omitting a declared provider in turn. The older constructor still permits caller-chosen declarations. The [isolated build](annotations-isolated-assemblies.txt) excludes the BEAM and CLR execution engines, compiler, loose BEAM files and pinned resources. That process had no PATH or ERL-prefixed environment variables.

A separate ordinary build executes the 12 test functions as a compiled BEAM caller with [Managed erl_anno](annotations-suite-Managed.json) and [original erl_anno](annotations-suite-Beam.json). Both runs passed 12/12. The parser tests also load pinned images for `erl_parse`, `epp`, `eval_bits` and `io_lib`, with nine explicit Managed helpers. The report checks each image digest and import owner set. This connected test covers the exercised paths of those dependencies and omits Common Test orchestration. A mutated suite image failed before publication. Reducing the missing-provider rejection count from two to one caused the report verifier to reject the result.

## Reproduction

The [package runner](run.ps1) captures the pinned suite from `lib/stdlib/test/erl_anno_SUITE.erl`, then calls [capture.escript](../../../../tools/Validation/Erlang.DirectOtpCompatibility/capture.escript) with `--annotations`. For the focused check, use the package's ordinary and stripped builds of `Erlang.DirectOtpCompatibility`. From the repository root, set `$out` to a fresh directory containing the exact suite source and run the following PowerShell commands with the pinned oracle and SDK. Clear PATH and ERL-prefixed variables for the isolated command, using the absolute SDK executable.

```powershell
& $escript tools/Validation/Erlang.DirectOtpCompatibility/capture.escript . $out --annotations
& $sdk $ordinary --annotations "$out/annotations.etf" Managed > "$out/Annotations-Managed.json"
& $sdk $ordinary --annotations "$out/annotations.etf" Beam . > "$out/Annotations-Beam.json"
& $sdk $ordinary --annotation-suite $out Managed . > "$out/Annotation-Suite-Managed.json"
& $sdk $ordinary --annotation-suite $out Beam . > "$out/Annotation-Suite-Beam.json"
& $sdk $stripped --annotations "$out/annotations.etf" Isolated > "$out/Annotations-Isolated.json"
& $escript docs/validation/part-2750/direct-otp/report.escript --annotations $out
```

Only focused validation ran for this change. Combined package validation is separate.
