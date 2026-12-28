# Generated XML library, renderers and scanners

The [source plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/data-inputs.json) includes nine modules from OTP 29.2.1. Eight of them add 74 public functions and 74 private bodies to the [character conversion profile](data.md). The [manifest](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json) records the original image and source hashes, all expanded headers, per-function calls and generated C# hashes. Each generated file retains the upstream attribution and references the [OTP license](../../../../licenses/OTP-LICENSE.txt).

| Module | Public | Private | Required selections |
| --- | ---: | ---: | --- |
| `xmerl_html` | 7 | 3 | `xmerl_lib` |
| `xmerl_lib` | 41 | 23 | `erlang`, `lists`, `xmerl_ucs` |
| `xmerl_otpsgml` | 6 | 5 | `erlang`, `error_logger`, `xmerl_lib` |
| `xmerl_sgml` | 5 | 0 | `xmerl_lib` |
| `xmerl_ucs` | 31 | 18 | `erlang`, `error_logger`, `lists` |
| `xmerl_uri` | 2 | 27 | `erlang`, `lists`, `string` |
| `xmerl_xml` | 6 | 0 | `xmerl_lib` |
| `xmerl_xml_indent` | 5 | 2 | `erlang`, `lists`, `xmerl_lib` |
| `xmerl_xpath_scan` | 2 | 14 | `erlang`, `lists`, `xmerl_lib` |

A consumer chooses every module explicitly. The [validator](../../../../tools/Validation/Erlang.DirectOtpCompatibility/LinkedReplay.cs) builds the transitive closure separately for each root, checks that unrelated generated modules remain absent and rejects each of the 21 omitted direct dependencies. The URI module has three direct owners. Selecting `string` also requires `unicode` and `unicode_util`, which the replay explicitly selects. The logging fixtures also choose `logger`, `logger_config`, `persistent_term` and `ets` and set the primary level to emergency. The renderer tests call their public callback functions directly. The checks do not establish coverage of `xmerl` dispatch, the document parser, XPath evaluation or network I/O.

## Generated behavior

A source `-import` resolves only admitted functions and arities. Calls to `lists:map/2`, `lists:foldl/3` and `lists:mapfoldl/3` retain the source callback identity and the choice between a tail call and a continuation. The differential checks include invalid callbacks, nested trees, stateful content producers and malformed attributes. The host checks also replace children before traversal and preserve callback results across repeated yields.

The release maps `[F(N+1) ++ X || X <- Data] ++ G(N)` to a helper that receives the suffix. The emitter accepts this narrow shape, evaluates the suffix once and reports the source generator line and helper arity. In `xmerl_xml_indent` a malformed tail produces `bad_generator` at line 84 with the arity-three helper. The URI encoder matches `<<H1:4,H2:4>> = <<H>>`. Its generated method reads the byte from an integer and preserves the original segment-type failure metadata for nonintegers. It does not execute BEAM instructions.

The source and release imports are checked independently. For `xmerl_uri` the release tests the arity of a local result whose alternatives have different tuple sizes. For `xmerl_xml_indent` it implements a negated integer test by comparing against false. The table in [the capture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/library_capture.hrl) and its independent copy in [the report](library_report.hrl) check the exact differences. The [negative fixtures](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/DirectOtpMarkupFixtures.cs) reject unrelated imports, mismatched shapes and invalid segment widths.

## Evidence

[The first comparison](markup-first-pass.json) recorded a missing transitive selection at startup, then 10,359 matching observations and 1,703 matching exception stacks. The two failures from `mapfoldxml/3` and eight from `tokens/1` also appeared with the original XML images. The [list implementation and its direct tests](../../part-2751/list-traversal/README.md) account for all ten corrections.

[The final comparison](markup-results.json) used the original release on ERTS as its oracle. Each row below ran with explicitly selected Managed C#, with the original XML images on the .NET BEAM engine and with the [stripped Managed build](markup-isolated-assemblies.txt). Counts are per mode. All 105 public functions returned a value in at least one test. Each exception comparison included the class, reason and full stack.

| Profile | Public functions | Exact observations | Exact exception stacks |
| --- | ---: | ---: | ---: |
| Eight new XML modules | 74 | 7,094 / 7,094 | 744 / 744 |
| Character conversion | 31 | 3,275 / 3,275 | 969 / 969 |
| Combined | 105 | 10,369 / 10,369 | 1,713 / 1,713 |

The two data captures were byte identical. The [manifest comparison](markup-previous-114.json) checked all 114 earlier records and generated bodies. The isolated generator used the checked-in generator sources and previously built compiler references. Two output passes agreed. The source tests accepted 22 supported data fixtures and rejected 54 unsupported fixtures. The [compiler regression](markup-compiler-regressions.json) retained all 3,297 observations, 631 exception stacks per mode and 39 rejection tests for the earlier graph and pretty-printing modules.

A [focused runner](markup-host.json) executed the original test sources with PATH removed against the ordinary and stripped libraries. Both runs passed 58 cases, comprising 18 for these XML modules, 12 for character conversion, 12 for compiler modules and 16 for the list dependencies. These runs cover the named test methods. The complete project catalogue is a separate check.

Capture uses the exact release images and checks source paths, exports, imports, local functions and the fourteen function-table entries. The tests derive 1,315 thresholds and neighbouring code points above 256 from the pinned character classifiers. The two public classifier functions receive these values after deduplication with the explicit cases. Inputs also include every ASCII byte in URI path and query positions, malformed addresses, SIP parameters, invalid number tokens and XML records with improper lists. The eight new modules use distinct direct input tuples within each public function. The 3,275 character conversion calls retain the previous profile.

The oracle invokes real callback functions. For 13 transformation calls and 18 content or attribute streams it records descriptors in ordinary tuples. Only `erlang:abs/1`, `erlang:max/2`, `erlang:append_element/2` and `erlang:hd/1` are accepted in their designated public argument slots. Twelve negative controls exercise the descriptor checks. No new ETF decoder permission is needed. The previous eleven named character-conversion functions remain inert identities used for exception comparisons.

## Reproduction

Run from the repository root with an official checkout containing `OTP-29.2.1`, its matching oracle, SDK 10.0.400 and a fresh output directory.

```powershell
$profile = './docs/validation/part-2750/direct-otp'
& "$profile/run.ps1" -OtpCheckout $OtpCheckout -OracleBin $OracleBin -DotNet $DotNet -Output $Output -WithTests -ObserveAtomOrder
& "$profile/Verify-Previous.ps1" -Root . -Output "$Output/previous-114-check.json" -IncludeCompiler -IncludeData
& "$OracleBin/escript" "$profile/report.escript" --data $Output
& "$OracleBin/escript" "$profile/report.escript" --compiler $Output
```

The combined script rebuilds the generator explicitly, checks 147 distinct upstream files and compares the generated output byte for byte. Ordinary runtime builds use the checked-in C# files. The focused evidence above has its own scope and does not certify all applications in OTP.
