# SSA utilities from the OTP compiler

The [generated module](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_beam_ssa.cs) follows [beam_ssa.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_ssa.erl) and its record definitions. It carries the source notice and points to the [OTP license](../../../../licenses/OTP-LICENSE.txt). The emitter compiles 36 public functions, 56 private bodies and eight release callback entries. `rename_label/3` is the only named private body folded out of the release local-function table. Sixteen synthetic comprehension labels and the alternate function-clause identity for the renaming callback are checked against that table.

## Reproduction

From the repository root, use PowerShell 7.4 or newer with SDK 10.0.400, a local checkout of OTP-29.2.1 and Windows ERTS 17.1.4.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

Generation and oracle capture are explicit validation steps. Ordinary builds compile the checked-in C# files. The [comparison against the preceding generation](ssa-previous-125.json) checks each old source entry, call graph and generated file. The complete plan in this measurement contains 126 generated modules and 659 public functions. Six compiler modules account for 190 public functions and 269 private bodies.

| Input or output | SHA-256 |
|---|---|
| `beam_ssa.erl` | `37DB1F87366E88D1FDA7C41B4CC9F25C8D1AB905FC292E977F2C3D237D9F1117` |
| `beam_ssa.hrl` | `7ED5C591458EF6EF260FE8FD4591D797ACEE48D2A38A54B5EF1737A955AFAD62` |
| `beam_ssa.beam` | `5BB9688A3F3DB1B2047200E6F60E963170F3A637EEFA252F0D37AEA8C7D32652` |
| `DirectOtp_beam_ssa.cs` | `7016E3B58922CBF10DC170B8A12E47D5ED19C3622FD14EF55A17BC2421E81BFD` |
| Manifest | `80F3E88CCD3F0AE5901420848BB62EBE5A58F05854B03440923430CAFED6E4BC` |
| Fixture | `E79AA3AF1FF28A3E416E7D46A490865538962542E37A24545AC6C489150D3AA4` |

## Calls and controls

The [fixture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/ssa_cases.hrl) contains 1,095 calls to `beam_ssa` and 95 calls to `erl_bifs`. The oracle builds real SSA records and block maps. It exercises branches, loops, predecessor sets, dominance, variable use and renaming, instruction folds, edge insertion and invalid control-flow graphs. Eleven calls reconstruct one of six named external callbacks in the selected runtime. The nested predecessor projection uses the map iterator and local successor list. The dominator filter drops keys that are absent from the partial map.

The literal evaluator checks `erl_bifs:is_pure/3` before invoking the selected `erlang:apply/3`. The emitter ties that guard to the same function name and the measured length of the same argument list. It also verifies the one-, two- and three-element literal patterns, their order and the result and error branches. The [report](ssa-results.json) lists all 92 covered pure Erlang operations at those arities. Some deliberately receive invalid inputs to exercise `failed`. The host tests use a live PID and an external function identity to check successful operations that would otherwise require transporting VM-local values.

The first [Managed](ssa-default-Managed.txt) and [BEAM](ssa-default-Beam.txt) replays stopped at ordinary ETF decoding. The oracle retains a closed callback in four function-clause traces from `definitions/2` and `uses/2`. The [comparison reader](../../../../tools/Validation/Erlang.DirectOtpCompatibility/SsaCaptureAdmission.cs) admits only those four positions. It checks both function indices, image identity, arity, empty environment, source label list, block map and accumulator size. The resulting comparison terms cannot execute. Eleven rejection checks cover invalid identities, environments and frame membership. The ordinary decoder rejects the original fixture both before and after the comparison read.

## Observations

In each of Managed C#, original BEAM on .NET and isolated Managed C#, all 1,190 values or exception reasons and all 134 exception traces matched the oracle. Each Managed run rejected eight incomplete dependency selections. The isolated runner has no BEAM engine, original images or compiler assemblies and runs with PATH and Erlang variables cleared. Both Managed host runs passed 118 focused checks, including nine for SSA. The compiler generator rejected 135 invalid forms, including 20 new controls.

The [measurement history](ssa-history.json) preserves the input and result hashes. Separate reports cover [sharing](ssa-sharing-regression.json), [compiler utilities](ssa-compiler-regression.json), [types](ssa-types-regression.json), [assembler](ssa-assembler-regression.json) and [XML](ssa-data-regression.json). The [atom-order experiment](map-transport/README.md) describes the separate ambient observations. These checks cover compiler utilities. End-to-end compilation through every SSA optimization pass remains outside this measurement.
