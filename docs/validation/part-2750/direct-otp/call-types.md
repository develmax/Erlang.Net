# Calls to the OTP compiler type classifier

The [generated module](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_beam_call_types.cs) follows [beam_call_types.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_call_types.erl) and [beam_types.hrl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/beam_types.hrl). The C# source carries the upstream notice and links to the [OTP license](../../../../licenses/OTP-LICENSE.txt).

The classifier adds three public functions, 46 private bodies and four release callback entries. The compiler group now has seven modules, 193 public functions and 315 private bodies. The complete plan in this measurement covers 128 generated modules and 664 public functions. The [comparison with 127 modules](call-types-previous-127.json) checks the source record, exported entry points, call graph and generated C# for each earlier module. All 127 records and bodies match. The manifest and the three shared outputs changed.

## Measured behavior

The [oracle fixture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/call_type_cases.hrl) enumerates targets from the OTP abstract code and adds operators, variable arities and missing functions. The initial list has 191 distinct targets. Further cases cover arithmetic bounds, improper lists, records, tuple updates, list projections and invalid terms. Counts below refer to OTP 29.2.1 on Windows with ERTS 17.1.4 and SDK 10.0.400. The [report](call-types-results.json) records exact results and the selected dependencies.

| Public function | Calls | Values | Error stacks |
|---|---:|---:|---:|
| `arith_type/2` | 533 | 533 | 0 |
| `types/3` | 2,445 | 2,414 | 31 |
| `will_succeed/3` | 1,776 | 1,752 | 24 |
| `beam_bounds`, `beam_types`, `erl_bifs` | 36 | 36 | 0 |

| Execution | Exact results | Exact error stacks | Rejected incomplete selections |
|---|---:|---:|---:|
| [Managed](call-types-final-Managed.json) | 4,790/4,790 | 55/55 | 13 |
| [BEAM on .NET](call-types-final-Beam.json) | 4,790/4,790 | 55/55 | — |
| [Isolated Managed](call-types-final-Isolated.json) | 4,790/4,790 | 55/55 | 13 |

The BEAM replay selects the original images for the classifier and the three helper modules. The six other dependencies use the Managed providers in every replay. Both Managed runs enable strict selection and also start each of the four modules with its required dependencies. The [isolated build](call-types-isolated-assemblies.txt) omits the BEAM execution engine, CLR execution engine, compiler and pinned resources. Its replay clears `PATH` and the `ERL*` environment variables. The [ordinary](call-types-host-ordinary.txt) and [isolated](call-types-host-isolated.txt) focused host runs each passed nine classifier checks and the check for owners and private helpers. These observations cover this fixture and the ten named host cases.

The [decoder for the fixture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/CallTypeCaptureAdmission.cs) addresses the initial `badarg` from ordinary ETF decoding. The malformed list `[a|broken]` leaves `fun erlang:is_boolean/1` in one `lists:any_1/2` error frame. The decoder accepts a single inert reference in that frame, verifies the request and rejects different modules, names, arities, safe decoding, missing and duplicate references and a displaced reference. The default decoder rejects the packet before and after the fixture read. Runtime ETF settings stay unchanged.

The emitter validates nine comprehension labels against the release local function table. It accounts for `lists_zip_types/1` inlining and for the alternate clause identity of the native record predicate callback. A bounded proper-list guard checks the tail after at most five cells. The [generator checks](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/DirectOtpCallTypeFixtures.cs) add nine accepted forms and 23 rejected variants. The focused generator checks passed all 158 compiler rejections and 63 data rejections.

## Reproduction

From the repository root, use PowerShell 7.4 or later with a local checkout of OTP-29.2.1 and the Windows oracle. The common validation script regenerates all sources, verifies the prior module records, captures OTP observations and runs each backend.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

For this classifier alone, `capture.escript . $run --call-types` creates `call-types.etf`. The replay uses `--call-types $run/call-types.etf` followed by `Managed`, `Beam .` or `Isolated`. Use the stripped build for the last mode. The report command is `report.escript --call-types $run` with the three replay files and `compiler-rejections.txt` in the same folder. Two independent oracle captures produced the same 740,244 bytes.

| Input or output | SHA-256 |
|---|---|
| `beam_call_types.erl` | `D8D17562DD004D5A5788B8D2F7FAA822D1DD98BFC42A8755C42BBDB7DAB36828` |
| `beam_types.hrl` | `8CA3D58B154829FD35BBBFB9DAEF9BE0CC217E86B61093AA9D322F16348FB7A9` |
| `beam_call_types.beam` | `B66852E44F4A53F6635A51635D435F960D971BB345BB8ED75CD0CDAD30FDAD20` |
| `DirectOtp_beam_call_types.cs` | `56FA0D9B063443613F1B99D6EF938C9D82FF7A6F24BCF19AB479975A52164C91` |
| Manifest | `9891C6473CA31BB22BA171F31C503816B62AA213D70656BFC07923DF3FA3ACD3` |
| Fixture | `27C0A56E5AD9D5F358D892BE217A73AE3BF10DCAE971291B1F5F5989128C7046` |
