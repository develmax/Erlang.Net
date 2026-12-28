# Generated SSA sharing state

The compiler uses [beam_ssa_ss.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_ssa_ss.erl) to track ownership, extraction and aliasing across compiler operations. The [translation](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_beam_ssa_ss.cs) retains the Ericsson notice and points to the [OTP license](../../../../licenses/OTP-LICENSE.txt). It contains 19 public entries and 35 private bodies. Nine release function identities are checked against FunT. The private bodies include eight lifted anonymous functions and the named helper `set_alias/2` serves as the ninth callback.

## Running the checks

Use PowerShell 7.4+, SDK 10.0.400, a local checkout of `OTP-29.2.1` and a Windows distribution with ERTS 17.1.4. Run this command from the repository root.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

The explicit generator run reads the [input plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/compiler-inputs.json) and verifies the reported hashes against the pinned checkout. Ordinary builds compile the committed C# files. The [comparison against 124](sharing-previous-124.json) checks all earlier per-module graphs, input digests and generated bodies. The profile now covers 125 generated modules and 623 public functions across all groups. The proof below exercises the sharing state and its graph dependency.

| Input or output | SHA-256 |
|---|---|
| `beam_ssa_ss.erl` | `402AB917C25651B9124B46E9A82C6917DA75896FFFBCC7DAE7AB8C69C8A674A7` |
| `beam_ssa.hrl` | `7ED5C591458EF6EF260FE8FD4591D797ACEE48D2A38A54B5EF1737A955AFAD62` |
| `beam_types.hrl` | `8CA3D58B154829FD35BBBFB9DAEF9BE0CC217E86B61093AA9D322F16348FB7A9` |
| `beam_ssa_alias_debug.hrl` | `8729F3B0E3DFA0AD2852C8AF49EF160D7454E9AB794D397B125DB0803D17BD23` |
| `beam_ssa_ss.beam` | `5F5FDD02F346B570884DF2EB4EAC3FF68F2731D9D7E57AD54560F479520A09EB` |
| `DirectOtp_beam_ssa_ss.cs` | `F9897FCC9E5F3E8CCCAEF8D01E53C455FF789F3812454DFAEFE810A52EB562BF` |
| Manifest for 125 generated modules | `DA15E228BC8ACD715344A5AB43FD1951A59B2D6A53F7BADD696FB5E3A4EBD8D0` |
| Sharing and graph ETF | `BF9235274F17DB6A8ACB3F0E0CBB573F11666569B1B78AE1D14FFB8855F57131` |

## What the differential exercises

The [OTP fixture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/sharing_capture.hrl) produces 2,026 distinct direct calls to the sharing module and one successful control for each of the 63 graph exports. States include shared and nested tuples, lists, repeated extractions, conflicting labels and pruning with both supported set representations. The depth checks exercise both `throw(too_deep)` paths. A non-map input in a `map_size/1` guard falls through to the next clause. A malformed input without a matching clause raises `function_clause`.

Every scenario explicitly selects both generated modules with their dependencies or both original images on .NET. Removing each direct dependency in turn yields 12 rejections for each Managed build. The isolated build excludes BEAM execution, original images and compiler components, then clears PATH and the Erlang environment before replay. The fixture uses no atom-table seeding.

Twelve exception traces include a local function in an argument to a failed list or map fold. The [fixture reader](../../../../tools/Validation/Erlang.DirectOtpCompatibility/SharingCaptureAdmission.cs) accepts the exact image fingerprint, index pair, old identifier, arity and single captured argument. It checks the exact position and site of every function against the failing call. Its delegates cannot execute. Eleven rejection tests cover invalid identity fields, arity, environment and frame membership. The ordinary ETF decoder rejects the capture before and after this validation.

## First observation and correction

The [first generated run](sharing-first-Managed.json) agreed on all 2,089 values or exception reasons. Only 149 of 237 exception traces matched. The [original images](sharing-first-Beam.json) matched all 237. Forty failing `embed_in/3` traces lost the non-tail caller of the inlined graph update. The other 48 retained a continuation that the compiler removes when forwarding a result through disabled checks. The translation now uses the graph helper's source line for the folded call. It drops the redundant caller frame for the forwarded result while preserving argument evaluation and the tuple match in `new/3`.

The [final report](sharing-results.json) records 2,089 matching results and 237 matching traces in each mode. The generator rejects 115 invalid compiler cases, including 17 introduced here. The [measurement history](sharing-history.json) includes the raw and normalized digests and two 109-case host runs. Ten host tests use the public sharing API, including exceptions on malformed inputs. Separate reports cover the older [compiler utilities](sharing-compiler-regression.json), [types](sharing-types-regression.json), [assembler dictionary](sharing-assembler-regression.json) and [XML](sharing-data-regression.json). The [ETF transport experiment](map-transport/README.md) documents why the historical ambient atom-order profiles are reported separately. This measurement does not exercise the complete SSA optimizer.
