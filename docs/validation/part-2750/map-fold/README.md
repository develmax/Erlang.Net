# maps fold boundary

Run from the repository root in PowerShell 7.4+ with SDK 10.0.400. Supply the OTP git checkout containing tag `OTP-29.2.1` and the `bin` directory of the corresponding Windows installation with ERTS 17.1.4.

```powershell
& ./docs/validation/part-2750/map-fold/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -WithTests
```

The reference is [maps.erl at lines 881–896](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/maps.erl#L881-L896), including the private iteration helper, the separate `try_next/2` wrapper and the error constructors at lines 1300 and 1303. The vendor source has SHA-256 `350C707FF10180E1677CD911A4E981ABCCE2207DB69CE5C986BB1C000D69A816`. The image has SHA-256 `DCDBAF8551AE63258BDA7BC1415C7DCD2D3310AAA9036A34BD09F24E90966454`. Both are checked against the pinned inputs. The C# change uses the existing process context, map iterator and OTP source model. No third-party package is added. The modified source retains the Ericsson notice under Apache-2.0.

## Contract

A value other than an arity-three function raises `badarg` before the source is validated. A valid callback accepts an empty map, exhausted iterator or empty key cursor without any callback invocation. An invalid iterator raises `{badmap, OriginalSource}` with the original initial accumulator and all three arguments in the stack, even after one or more successful callbacks. A callback failure is outside the conversion of iterator errors and precedes the next iterator step. The public entry tail-calls its worker for a map. For an iterator it keeps the public exception continuation. A generated stack frame identifies the worker’s invocation of the callback. The public C# registration and its original image are unchanged.

The [capture](../../../../tools/Validation/Erlang.MapFoldCompatibility/capture.escript) invokes OTP directly and removes only the outer oracle harness frames. The replay compares the exact returned term or the complete exception class, reason, arguments and stack terms, including source files, line numbers and error metadata. A dedicated decoder admits only five explicitly enumerated external identities and binds them through the selected runtime. Ordinary decoding must reject the same capture before and after this step.

The managed runs select only `maps` and `erlang`. The BEAM run selects the unmodified release `maps.beam` and its explicit `erlang`, `erts_internal` and `lists` dependencies. Each mode checks the owner before and after replay. The stripped managed process has empty PATH, no BEAM execution assembly or images and no embedded pinned helper resources.

## Coverage

| Boundary | Cases |
| --- | --- |
| Invalid callback including wrong arities and invalid source precedence | 56 |
| Empty maps and exhausted iterators | 12 |
| Successful map updates, exact keys and custom iterator continuations | 8 |
| Invalid source | 15 |
| Invalid continuation after successful callbacks | 3 |
| Callback failure and precedence over a bad continuation | 8 |
| Successful tuple updates and iteration order | 6 |

The [permanent host cases](../../../../tests/Erlang.Tests/Compiler/Integration/MapFoldBoundaryChecks.cs) also measure callback counts, argument progression, source error order and the lifetime of 4,096 accumulated tuple results under strict managed execution. This proof covers `maps:fold/3` for the named inputs. It leaves other map APIs and arbitrary callbacks outside its acceptance scope.

## Initial replay

The [original comparison](before.json) uses the 111-module build before this map change. [Managed](before-Managed.json) returned the correct value or exception class and reason in all 108 calls. Only 26 calls were exact. All 82 exception stacks differed. The public wrapper supplied `{maps,fold,3,[]}` in place of the three arguments, source location and formatter on bad inputs. It also hid the `fold_1/4` callback site at line 894 and the iterator continuation at line 885. The [original BEAM image](before-Beam.json) was exact in all 108 calls, including 82 stacks. The fixture has SHA-256 `27E75A244D3A6C473EA5DB64F2B7ED58640C37CCBECF8AF97F529D55DA2699E7`. The archive retains every mismatch and both the original Windows byte digest and the UTF-8 LF digest.

## Focused release verification

The [replay index](final.json) records exact matches for all 108 calls and all 82 stacks in each of [Managed](final-Managed.json), [BEAM](final-Beam.json) and [isolated Managed](final-Isolated.json). The oracle [import and group report](oracle.json) records 18 imports and seven input categories. The [isolated output](isolated-assemblies.txt) retained the common BEAM format reader but excluded the BEAM execution engine, compiler and CLR backend. An assembly resource scan rejected embedded pinned helper images. The [five host checks](host-tests.txt) passed with empty PATH.

For this focused run the ordinary comparison program and five registered checks were compiled against the release outputs of the direct OTP compatibility project. The ordinary replay used the same checked-in validation sources as the restricted project build. The restricted project built with both managed-only properties, `NoOriginal.targets`, no shared compilation and one MSBuild worker. Both the ordinary and isolated release builds completed with zero errors and zero warnings. The script above reproduces the checks in fresh directories and can select the same five tests through the repository harness. This report covers the focused run only.
