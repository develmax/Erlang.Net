# Generated assembler dictionary

OTP 29.2.1 [beam_dict.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_dict.erl) maintains the state consumed by the assembler. The [compiler plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/compiler-inputs.json) adds 24 public entries, four private source functions and one closed callback. The [generated C#](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_beam_dict.cs) preserves the Ericsson notice and references the [OTP license](../../../../licenses/OTP-LICENSE.txt). A caller explicitly chooses the dictionary and its type encoder together. Selecting either implementation leaves the original distribution unchanged.

## Reproduction

Use PowerShell 7.4+, SDK 10.0.400, a git checkout containing tag `OTP-29.2.1` and a Windows installation of ERTS 17.1.4. Run from the repository root.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

The explicit generation command checks source and image digests and regenerates the C# files. The previous-profile check compares the 123 earlier modules with their stored code and graph hashes. A normal build consumes the checked-in C# files.

| Input or output | SHA-256 |
|---|---|
| `beam_dict.erl` | `703C99A580CAC1B0867EC12CD594BB646ED0FF8A294F72B3D03431756A1886F8` |
| `beam_types.hrl` | `8CA3D58B154829FD35BBBFB9DAEF9BE0CC217E86B61093AA9D322F16348FB7A9` |
| `beam_dict.beam` | `ECF341B35FAF580764AA66052B58A7B471B835912B5DD6638E6B09A2E0C5DCF0` |
| `DirectOtp_beam_dict.cs` | `793BE6F06388E9D2136DD5A578FDFE59B9D25ABCA3967C9117EC2770245F9B44` |
| Manifest for 124 generated modules | `7FEDB43F49C09D79C444E47B5B4119D6815C87D03D50FFB2241C8A7CD5AFF143` |
| Direct dictionary and encoder capture | `DADB748331B146B2456A8304EE7CA2065D1D90D206977C84D94ADC752DEF835D` |

## Boundaries

The dictionary directly depends on `beam_types`, `binary`, `erlang`, `gb_trees`, `lists`, `maps` and `sofs`. The paired type module adds `erts_internal` and `ordsets`. The explicit SOFS selection includes `digraph`, with `ets` and `queue` as additional dependencies. Both generated modules run in the same backend. The BEAM profile loads their original images into the .NET runtime and explicitly selects the managed supporting modules.

The emitter accepts the six big-endian 32-bit words of a lambda record and the four-byte literal length prefix. It checks the source declaration suppressing the specific improper-list warning on `literal/2`. Positive and negative floating zero use the original sign-preserving external encoding. The release checks cover all eight comprehension names and arities, the folded `my_term_to_binary/1` helper and the private `literal_table/1` callback. Validation can compare the inert callback identity in a captured exception. The ordinary ETF decoder continues to reject it.

The source-call graph retains the existing normalization of `is_map_key/2` as `maps:is_key/2`. Its registry target is the `erlang:is_map_key/2` primitive. The same graph distinguishes source `maps:size/1` from the primitive `erlang:map_size/1`. Both are checked against the image imports.

## Evidence and limits

The [capture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/assembler_capture.hrl) constructs immutable dictionary snapshots and tests table readers and updates. The inputs exercise indexed atoms, UTF-8, duplicate labels and imports, substring reuse, literal bit patterns, wide integers, source lines, type encodings, debug metadata and malformed states. The paired controls include one successful direct call for each of the 28 public type operations.

The [initial managed measurement](assembler-first-Managed.json) matched all 851 results and 311 of 312 exception traces. With an invalid number of free variables the projection body raised the right failure at line 320. Its suspended caller reported line 320 where the release used the generator at line 321. The [initial image run](assembler-first-Beam.json) matched all 851 cases. The emitter now records the generator site for that suspended caller. A [second run](assembler-intermediate-Managed.json) added a failure after one valid record. Its intermediate comprehension frame also needed the line of the generator. Both suspended frames now retain line 321, while the active body still reports line 320.

The direct OTP capture contains 824 dictionary calls and 28 encoder controls. For each of Managed, original BEAM on .NET and isolated Managed, all 852 results matched. All 313 exception traces also matched, including the source locations and arguments. The generator rejected 98 negative cases in the compiler profile. Removing each required direct dependency in turn produced 12 explicit rejections in both managed builds.

The [history](assembler-history.json) records normalized and raw report digests plus the focused named checks for both builds. The [profile](assembler-results.json) reports each exported function and dependency selection. The isolated run excludes original images and the BEAM engine and clears PATH and Erlang environment variables. Earlier [compiler](assembler-compiler-regression.json), [types](assembler-types-regression.json) and [XML](assembler-data-regression.json) profiles are recorded separately. Earlier ambient atom ordering observations remain distinct from the controlled runs. This proof concerns the dictionary and its public dependency calls. It does not measure full assembler execution or byte equivalence of assembled modules.
