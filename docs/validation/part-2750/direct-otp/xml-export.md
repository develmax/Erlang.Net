# Xmerl export and DTD validation

The two generated providers follow [xmerl.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/xmerl/src/xmerl.erl) and [xmerl_validate.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/xmerl/src/xmerl_validate.erl). Both use the original record declarations from `xmerl.hrl` and `xmerl_internal.hrl`. The [generator inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/data-inputs.json) pin their source, headers, image, exports, imports and release callback metadata. The [exporter](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_xmerl.cs) and [validator](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_xmerl_validate.cs) retain the upstream notice and [OTP license](../../../../licenses/OTP-LICENSE.txt). No external XML library participates.

The exporter adds ten public functions and twelve private bodies. The validator adds one public function, 42 private bodies and ten callback sites. The data group now has twelve modules, 118 public functions and 180 private bodies. The whole plan has 130 generated modules and 675 public functions. The [comparison with 128 modules](xml-export-previous-128.json) checks every earlier source record, export set, call graph and generated module body. All 128 match. The catalog, atom declarations and registration table changed.

The generator accepts the computed inheritance target only in `check_inheritance/2`. It checks how argument lists reach `apply_cb/6`, including the one-argument text handler, four-argument element handler and five-argument fallback. The same module, function and count must be tested with `function_exported/3` before applying that function. Calls use the selected runtime registry. Callback names remain dynamic. Three narrowly matched validator workers can catch guest failures. Each protects the source call alone and evaluates the successful branch outside the handler. The [generator fixture](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/DirectOtpXmlFixtures.cs) adds six accepted forms and 34 rejected variants. The focused data checks passed all 97 rejections.

## Observations

The [report](xml-export-results.json) covers 118 distinct public entries in ten real Xmerl modules on OTP 29.2.1 for Windows, ERTS 17.1.4 and SDK 10.0.400. The values column includes errors returned as data. Every thrown exception had its class, reason and guest stack compared.

| Public function | Calls | Values | Thrown exceptions |
|---|---:|---:|---:|
| `xmerl:export/2` | 109 | 70 | 39 |
| `xmerl:export/3` | 166 | 138 | 28 |
| `xmerl:export_content/2` | 64 | 35 | 29 |
| `xmerl:export_element/2` | 175 | 126 | 49 |
| `xmerl:export_element/3` | 325 | 288 | 37 |
| `xmerl:export_simple/2` | 96 | 63 | 33 |
| `xmerl:export_simple/3` | 112 | 48 | 64 |
| `xmerl:export_simple_content/2` | 76 | 49 | 27 |
| `xmerl:export_simple_element/2` | 192 | 155 | 37 |
| `xmerl:callbacks/1` | 13 | 7 | 6 |
| `xmerl_validate:validate/2` | 1,407 | 1,407 | 0 |
| Eight other Xmerl modules | 107 | 107 | 0 |

| Execution | Exact results | Exact guest stacks | Rejected incomplete selections |
|---|---:|---:|---:|
| [Managed](xml-export-final-Managed.json) | 2,842/2,842 | 349/349 | 22 |
| [BEAM on .NET](xml-export-final-Beam.json) | 2,842/2,842 | 349/349 | — |
| [Isolated Managed](xml-export-final-Isolated.json) | 2,842/2,842 | 349/349 | 22 |

The BEAM run selected all ten original Xmerl images. All three runs selected seven Managed dependencies by name. The two strict Managed runs additionally checked independent selection with each module's required dependencies. The [isolated build](xml-export-isolated-assemblies.txt) excluded the BEAM and CLR execution engines, compiler, pinned resources and loose BEAM files. Its process ran with `PATH` and `ERL*` cleared. The [ordinary](xml-export-host-ordinary.txt) and [isolated](xml-export-host-isolated.txt) host probes each ran ten new cases plus the existing owner and dependency checks. These probes covered the changes in isolation. The combined gate belongs to integration.

The [export cases](../../../../tools/Validation/Erlang.DirectOtpCompatibility/xml_export_cases.hrl) preserve nested iolists, callback order, inherited and missing providers, aliases, replacement content, state and malformed terms. The oracle compiles two test-only providers in memory. Both .NET runs with original and generated Xmerl use the same [test callbacks](../../../../tools/Validation/Erlang.DirectOtpCompatibility/XmlExportReplay.cs). They never replace any OTP provider.

The [DTD cases](../../../../tools/Validation/Erlang.DirectOtpCompatibility/xml_validation_cases.hrl) populate a named ETS table owned by the current process. They cover content models, whitespace, standalone declarations, defaults, required and fixed attributes, name tokens, references and missing or malformed rules. Of 1,407 returns, 392 were validated XML elements. Three returned a caught guest stack as data. The oracle trims that stack at the escript caller. Twelve reader cases reconstruct an explicit test function from a descriptor. No live function, PID, port or reference crosses the capture boundary.

## Coverage limits

The [application inventory](xml-application.json) checks the 35 names in `xmerl.app` against the shipped images. It records all 277 public exports excluding `module_info/0,1` and separates local and external imports. At this checkpoint 15 modules with 129 exports have direct generated providers. The remaining 20 modules with 148 exports have no provider in this plan. Presence in the catalog says nothing about untested inputs. The inventory records static imports only. Dynamic callbacks require explicit providers.

The three Yecc parsers depend on `erl_anno`, `erl_scan` and `io_lib`. The encoding-specific SAX parsers depend on `gen_tcp` and formatting support. Scanning, XPath and XSD share a dependency cycle. The isolated runs here cover export and validation with supplied records and rules. They do not exercise a scanner reading an XML file or fetching an external schema.

## Reproduction

Use PowerShell 7.4 or later from the repository root. The common gate regenerates all modules and runs the integrated profiles. To repeat the static application census separately, run the second command.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
& "$OracleBin/escript.exe" ./docs/validation/part-2750/direct-otp/xml_inventory.escript "$run/xml-application.json"
```

For a focused replay, `capture.escript . $run --xml-export` produces `xml-export.etf`. The validation executable takes `--xml-export $run/xml-export.etf` and then `Managed`, `Beam .` or `Isolated`. Use the stripped build for the last mode. Save outputs under `Xml-Export-<mode>.json` in the same directory as `data-rejections.txt`. Then run `report.escript --xml-export $run`. Three independent oracle captures produced identical packets of 1,647,715 bytes.

| Input or output | SHA-256 |
|---|---|
| `xmerl.erl` | `84A47E78165E17D738F9446331FF98BA3670DF685612EC1196042D19BF4C6794` |
| `xmerl_validate.erl` | `ADF16CA552FA443B26C4C57F587BFCB273A1FFFFFA4A4C635FCB5BFEF2601301` |
| `xmerl.beam` | `020E01B72697C31B1A6E7A165CE2781060CC5E701584B8700D8BC828C2F97E8A` |
| `xmerl_validate.beam` | `B97C4DF8525361A6FCCEDCB3267B03C6E8EFD683DF896CB4162E281076040386` |
| `DirectOtp_xmerl.cs` | `E8ED85151282946882992122F63BD9CD35CC7F57CC62522D2BADD60C187DEA8E` |
| `DirectOtp_xmerl_validate.cs` | `12712800B50289E594AD095E0CDA92E9B575BCBF96CFC98646BA537CC92AC715` |
| Manifest | `8FBBF338D906B96B774909A8518386EB90D05D87F405A7DB609BAA68304FCFC3` |
| Fixture | `149CE5DBE6AD365BDCC64662DC8249CE0498227EA8EDEDBD5C2566B8174140A1` |
