# Generated compiler type operations

The [compiler plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/compiler-inputs.json) adds the 28 public functions and 93 private bodies of `beam_types` from OTP 29.2.1. It keeps the release code in place and adds a separately selected [C# implementation](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_beam_types.cs). The generated source carries the Ericsson notice and references the [OTP license](../../../../licenses/OTP-LICENSE.txt).

## Reproduction

Run from the repository root with PowerShell 7.4+, SDK 10.0.400, a git checkout containing tag `OTP-29.2.1` and the corresponding Windows ERTS 17.1.4 installation.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

The script regenerates into a fresh directory, checks every output and the manifest, checks previous profiles, captures direct OTP behavior and runs the public APIs through explicit selections. The focused type proof requires the [maps:to_list/1 boundary](../../part-2751/map-to-list/README.md) and the earlier list traversal changes. Normal builds compile checked-in C# directly. The compiler and oracle are needed only for explicit generation or validation.

## Provenance and closure

| Pinned input or output | SHA-256 |
|---|---|
| [beam_types.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_types.erl) | `68F0C4A54BB01C324BB6525DA3065125AB37D7ACFFB9AD13AAE0493FDC1588A7` |
| [beam_types.hrl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_types.hrl) | `8CA3D58B154829FD35BBBFB9DAEF9BE0CC217E86B61093AA9D322F16348FB7A9` |
| Windows release image | `407428B130E6C174C82B1D6F183EA499B5DC6BD7552FC8A4A8B9A6ED4D8FE559` |
| Generated module | `3FE2E1124D4D381A87D2E2724AA122B13BC1F3B7532C98A4445E79EB3EB12458` |
| Direct oracle capture, identical on three runs | `780F144B943CD19DDB3EE233645A5684F49438F61B937FF74C5916DEA13FD625` |
| Focused 123-module manifest | `06DCFB9F30493021E45D2B92FE2D5BEED0713E9ADEA806786A7C6DD65C5CC65A` |

The upstream check matched all 149 distinct git paths across 180 declared source and header occurrences, including the five shared reference sources. The [manifest](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json) separates source calls, registry calls and dynamic calls for every body. The release image imports 44 MFAs including two metadata queries. The source lowering uses 42 distinct registry MFAs. The [import check](library_report.hrl) reconciles the inlined comparisons, error, map size and map construction against the emitted comparisons, complement, tuple update and tail access. The dynamic sites are `Order/2`, `Rearrange/1` and `ToOtp29/1`. All direct dependencies require explicit selection of `erlang`, `erts_internal`, `lists`, `maps` and `ordsets`. Each individual omission is rejected. The oracle checks the release exports, imports, ten function table entries, six callback failure aliases and the eight folded private helpers against the pinned image.

The generated compiler group now contains three modules with 111 public functions and 173 private bodies. Across all profiles the focused manifest lists 123 modules, 580 public functions and 465 private bodies. [All 122 earlier module pins, graphs and C# digests](types-previous-122.json) were unchanged. The three shared files acquired new dispatch or atom entries. The compiler plan, generator and the new binary construction helper are among the manifest inputs. Any later change to their bytes requires explicit regeneration.

## Compiler and runtime boundaries

The compiler emits direct C# for the admitted `maybe` chains, map generators and filters, map updates, guarded error clauses, signed integer extraction and construction of binary fields. Invalid binary sizes fail matching. Construction errors retain the original source information. A source-pinned expansion of the sole local call to `get_tuple_element/2` keeps the public export and matches the release error stack. Expansion requires the two map clauses, key binding, returned value, literal default and exactly one use. Eight separate negative cases reject altered lookup forms or use sites. The compiler profile accepted 16 additional controls and rejected all 74 negative cases including 39 older controls. The previous data profile still rejects 54 cases. These checks describe the supported syntax in these sources.

The [capture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/types_capture.hrl) invokes the Windows OTP exports, retaining exact successful terms or exception class, reason, arguments and all product stack frames. Every public function has a successful invocation. Inputs cover type lattice operations, arbitrary-precision numbers, maps, nested lists, tuples and native records, bit lengths, signed range boundaries, three external encoding versions, malformed arguments and truncated streams.

Seventy-one `convert_ext/2` failures carry a private converter in the exception arguments. The ordinary ETF reader rejects that data. A [validator-only decoder](../../../../tools/Validation/Erlang.DirectOtpCompatibility/TypeCaptureAdmission.cs) reconstructs exactly the two unary function identities at indices 5 and 6 with release fingerprint `69010E2D6153650FC9F7153A2063C2C0`. The newer function captures nothing. The older captures only the newer function. Invocation is forbidden. [Controls](../../../../tools/Validation/Erlang.DirectOtpCompatibility/TypeCaptureAdmission.Controls.cs) reject other modules, identities, arities, environments and unrelated profiles, and verify default rejection before and after decoding. The runtime ETF policy is unchanged.

## Focused evidence

[The first executable differential](types-history.json) recorded all values and reasons correctly. Managed matched 3,916 of 3,924 complete observations and the original BEAM on .NET matched 3,922. Two mismatches involved an expanded local map lookup and three involved the tail call to `maps:remove/2`. Two more came from the shared `maps:to_list/1` dependency. The last concerned the order in which malformed record fields reach the fold callback.

With the OTP atom order `f,g` established before decoding under the target runtime, [all three profiles](types-results.json) matched 3,924 of 3,924 observations including 267 exception stacks each. The original mode selects the release image. Both managed profiles reject BEAM fallback. The [isolated output](types-isolated-assemblies.txt) has no BEAM execution backend, image, compiler or embedded pinned helper resources and runs with PATH and Erlang environment variables cleared. The binary-format library remains available for reading data.

The [uncontrolled managed](types-ambient-Managed.json) and [uncontrolled isolated](types-ambient-Isolated.json) runs each matched all 3,924 values and reasons and 266 of 267 stacks. The [uncontrolled original](types-ambient-Beam.json) matched all 267. On `limit_depth/1` the malformed field `g` is visited first in the unseeded managed process, so the source frame is `lists:foldl/3` line 2465. The OTP order places it second at `lists:foldl_1/3` line 2470. A separate host check uses numeric keys to force both positions, preserving both exact stacks. The controlled count does not include this unseeded observation.

The previous [graph and prettypr cases](types-compiler-regression.json) matched 3,297 of 3,297 observations including 631 stacks in each mode under the graph profile’s declared atom order. With ambient atom ordering the graph profile retained 50 differing list orders in each managed mode and 45 in the original mode. All 631 stacks remained exact. The [XML regression](types-data-regression.json) used the same nine modules and identical ETF capture as the preceding profile. It matched 10,369 observations including 1,713 stacks per mode.

The [history](types-history.json) records each raw report’s byte digest, its archived LF digest, and the focused host cases run against both ordinary and isolated assemblies. These selected cases include a real external function and the explicit rejection of an opaque host delegate without Erlang identity by `fun_info/2`. A focused host runner used the repository test methods. Full solution and product-wide acceptance are independent gates.
