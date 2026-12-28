# OTP 29.2.1 in-memory source support and term writing

This increment supplies explicit C# selections for 53 callable entries. The table counts application exports and excludes module_info/0,1. The existing formatted text operations are outside the 22 new writer entries.

| Selection | Exercised entries | OTP module entries | Scope |
| --- | ---: | ---: | --- |
| ManagedErlFeatures | 14 | 15 | feature specs, configuration, error rendering and parse-state callbacks |
| ManagedErlScanMetadata | 11 | 16 | both reserved-word predicates, token fields, continuation_location and format_error |
| ManagedIoLibWriter | 22 | 68 | term, character, string and atom output plus character-list predicates |
| ManagedEppSource | 6 | 24 | binary encoding detection, encoding names and typed record fields |

ManagedErlScanKeywords selects the two word predicates alone. ManagedIoLibWriter and ManagedIoLibFormatWriter form an explicit pair. The latter delegates atom output to the selected writer. This matters when OTP_TEST_FEATURES=true, where the approved keyword unless must be quoted. The prior scan-only and text-only modes retain their own exports. ManagedErlFeaturesWithInspection separately exposes used/1 and requires code and beam_lib. That path has no strict C# proof here. The 14-entry mode requires init:get_arguments/0 and writes its state through persistent_term. The embedded init service supplies the arguments captured by this runtime. Validation covers the release defaults and OTP's alternate test feature table. Additional launch flags, external object-code inspection, and server-driven epp are outside this proof.

## Evidence

The source and image pins, complete release exports, imported MFAs, selected entries and three linked supporting images are in tools/Validation/Erlang.DirectOtpCompatibility/language-inputs.json. The graph of explicitly selected providers is in LanguageSelection.cs. No original source or object code is modified. The scanner's format_error, writer and feature APIs call their selected OTP dependencies. The managed path uses existing runtime term types, callbacks, exception frames and process scheduling. The C# standard library can represent strings and integers but supplies no equivalent Erlang scanner contracts, improper list semantics, callback identities or source-level stack traces. No new external library or package is required.

The port follows the pinned Apache-2.0 sources lib/stdlib/src/erl_features.erl (Ericsson AB 2021–2026), erl_scan.erl, epp.erl, io_lib.erl and io_lib_format.erl (Ericsson AB 1996–2026). The original copyright notices remain with the sources under src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp. See licenses/OTP-LICENSE.txt.

The oracle runs separately as a validation step. Captures have no live processes, references or executable closures. Function-valued results retain their module, name, arity, index, release fingerprint and recursively projected environments. Keyword callbacks also run on eleven input words and non-atom terms. Empty, malformed and improper lists, invalid arguments, scanner continuation shape, feature errors, binary tails, encoding separators, character boundaries and escape sequences are covered. The replay checks the complete guest result or exception class, reason and every guest stack frame. It requires a successful observation of every selected MFA. Startup tests reject missing dependencies and incompatible modes. The vocabulary-only variant receives a separate replay. Four workers repeat one successful call per MFA and read the four persistent feature keys. The allocation and managed heap snapshots are process-wide observations and cannot establish a maximum memory bound.

## Reproduce

Run from the repository root using PowerShell 7.4 or newer, the pinned .NET SDK, a read-only OTP reference checkout, and the matching Windows installation.

```powershell
pwsh -File docs/validation/part-2750/language/run.ps1 -OtpCheckout $OtpCheckout -OracleBin $OracleBin
```

The optional -Ordinary and -Isolated arguments accept paths to fresh Erlang.DirectOtpCompatibility.dll builds from the same tree. The isolated build removes original assets, the BEAM executor and compiler. The script scans its assemblies and resources and clears PATH and ERL variables for this replay. Managed and Isolated require the runtime's strict policy throughout. Beam explicitly selects all seven named original images and records registry imports outside the selected set. Unselected imports may still fail when invoked outside this case set. The exact feature flags, image ownership and observed counts remain separate by mode.

## Focused observations

| OTP feature table | Selected entries | Calls | Exceptions |
| --- | ---: | ---: | ---: |
| Release | 53 | 2,298 | 601 |
| OTP_TEST_FEATURES=true | 53 | 2,450 | 637 |

The per-mode counts are in results.json. Each profile directory contains the capture digest, observations grouped by MFA, ownership receipts and the list of registry imports. The original failures are preserved as compressed JSON under diagnostics with SHA-256 values for both forms in prior.json. In the first release run the managed dispatcher left an extra guest stack frame on all 601 exceptions. The source tail-call boundary removed that frame without altering the expected trace. With the test feature table, the original bounded formatter emitted an unquoted unless in erl_features:long(approved_ftr_2). Selecting the writer in both directions corrects the nested atom output. The same oracle captures are used before and after these changes.
