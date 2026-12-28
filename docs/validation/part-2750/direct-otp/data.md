# Character conversion in xmerl

The [data plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/data-inputs.json) selects [`xmerl_ucs`](../../../../src/Otp/Original/Data/Erlang.Otp.Xmerl.Beam/Otp/src/xmerl_ucs.erl) from OTP 29.2.1. All 31 public entries have generated C# bodies. Eighteen private source functions and a synthetic list comprehension remain internal. The [generated source](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_xmerl_ucs.cs) retains the Ericsson attribution and references the [Apache-2.0 license](../../../../licenses/OTP-LICENSE.txt).

## Execution

The source uses historic ISO-10646, Latin, UCS and UTF rules. For example, the visible Latin-1 predicate can raise `if_clause` at 160. The original UCS-2 decoder reads signed 16-bit input. The replay checks that behavior, including its rejection of code units with bit 15 set. The UTF-8 decoder accepts `<<237,160,128>>` as `[55296]` in this API. Nested lists use `lists:flatmap/2`. [The separate lists check](../../part-2751/list-flatmap/README.md) explains callback order and continuations. Input binaries can be sliced at an unaligned offset. The generated code checks binary shape before matching fixed-width integer fields.

Direct imports are `erlang`, `error_logger` and `lists`. For malformed input the original code calls `error_logger:error_msg/2`. The replay also selects `logger`, `logger_config`, `ets` and `persistent_term` and configures the primary logging level to emergency as on the reference VM. The logger call still executes. A separate host case checks behavior when the configuration module is absent. No original image or compiler is needed to execute the generated methods.

The reference stacks use eleven named, closed unary functions. The test-only ETF factory verifies module, index, legacy index, unique values, arity and capture count. Recovered functions are inert and used solely for structural comparison. The checks reject unrelated functions, mismatched identity fields, unexpected environments and cross-profile acceptance. The default decoder rejects the same local sample before and after the specialized check.

## Evidence

| Input or output | SHA-256 |
| --- | --- |
| OTP source | `164B6FDC2DA3317178FC5BF888FC7662BE125B67079C6C161C5A03D6BDED13B7` |
| Release image | `4544F0125500CC25C5D5B6DAB9D5068BF73953A3D997181FE5507D1616596A50` |
| Generated module | `55A89DD84C03E4783D1F737C4282DFDD71D6ACEBC06741EBBAC5A2363B4E41E1` |
| Combined manifest | `CC9BB6813C15280D13708B31E8549AA76514A34724F1C26E4FB27BEBC3998A35` |
| Oracle capture | `998841CB12031663155740FC14E99B45777E279BB8A61F647E6B6B7B90F39A43` |

[The data report](data-results.json) covers every exported name and arity with at least one value. 3275 calls include 969 exceptions. Managed, Beam and Isolated matched all returned values, exception classes, reasons and guest stack terms. Each mode ran the same captured cases. The earlier [compiler utility profile](data-compiler-regressions.json) also ran on these builds with its controlled atom order. See the [ambient observations](compiler-observations/README.md) for how ambient order affects graphs.

The [initial observations](data-first-pass.json) keep the first discrepancies. Managed returned the expected value or reason in all 3,275 cases. There were 53 additional stack entries, including seven shared with Beam, which also uses the Managed list implementation. Tail comprehensions transfer directly to the synthetic helper. The source wrapper over `lists:all/2` has the same boolean result as the called function, so OTP emits a tail call. Repeated use of the same `flatmap_1/2` callback site shares one return address. The corrected replays compare the original full stacks. The initial host test incorrectly expected the three-byte surrogate to fail and now asserts the oracle value.

The [source regression check](data-previous-113.json) compares the 113 preceding module records and method files with the previous pinned report. The three shared files carry the changed registration and common term tables. The new generator test accepts thirteen cases and refuses 25. The preceding compiler profile still refuses all 39 negative cases.

The [host checks](data-host.json) cover the twelve data cases, twelve compiler utility cases, and six list cases with an empty PATH in ordinary and stripped builds. Each set ran as a focused assembly containing the corresponding test sources. The fixture was captured twice from OTP 29.2.1 with identical bytes. The stripped output scan records the exact assembly names and checks the absence of original images and runtime compiler assemblies.

## Reproduction

From the project root, supply the official OTP tag checkout, OTP 29.2.1 oracle bin directory, SDK 10.0.400 executable and a fresh result directory to [the combined script](run.ps1).

```powershell
$profile = './docs/validation/part-2750/direct-otp'
& "$profile/run.ps1" -OtpCheckout $OtpCheckout -OracleBin $OracleBin -DotNet $DotNet -Output $Output -WithTests -ObserveAtomOrder
& "$profile/Verify-Previous.ps1" -Root . -Output "$Output/previous-113-check.json" -IncludeCompiler
& "$OracleBin/escript" "$profile/report.escript" --data $Output
& "$OracleBin/escript" "$profile/report.escript" --compiler $Output
```

The first command rebuilds the supporting tools explicitly and runs all profiles. Use the [flatmap script](../../part-2751/list-flatmap/run.ps1) separately for its 1,632 list cases. The focused result above covers character conversion, the named regressions and strict execution. No general XML parser or full-release equivalence follows from those comparisons.
