# Compiler environments, ASN.1 names and runtime versions

The [compiler group inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/compiler-inputs.json) pin the exact OTP 29.2.1 sources, release images, exports, imports, and callback identities. The three generated C# modules retain the upstream notices and follow the [Erlang/OTP license](../../../../licenses/OTP-LICENSE.txt). Generating the source and checking it against Git require no external Erlang installation. The reference runs use OTP on Windows.

| OTP input | C# provider | Public functions | Private bodies | Reference calls | Values | Thrown exceptions |
|---|---|---:|---:|---:|---:|---:|
| [asn1ct_name.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/asn1/src/asn1ct_name.erl) | [asn1ct_name](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_asn1ct_name.cs) | 7 | 12 | 276 | 270 | 6 |
| [rec_env.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/compiler/src/rec_env.erl) | [rec_env](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_rec_env.cs) | 16 | 18 | 456 | 208 | 248 |
| [versions.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/runtime_tools/src/versions.erl) | [versions](../../../../src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/DirectOtp_versions.cs) | 8 | 14 | 4,326 | 2,753 | 1,573 |
| Total | | 31 | 44 | 5,058 | 3,231 | 1,827 |

The complete compiler group at this checkpoint has ten modules, 224 public functions and 359 private bodies. The full direct plan has 133 modules, 706 public functions and 136 C# outputs including three shared files. The [previous-plan comparison](utility-previous-130.json) checks source records, export lists, call graphs and generated files for each of the previous 130 modules. All match. The shared atom declarations, catalog and explicit registration table changed.

## Differential results

The [report](utility-results.json) covers every public function in the table, excluding module metadata. Counts measure observations and include repeated input values. One OTP capture preserves call order within each module process. Two captures produced the same 572,730 bytes. The [oracle](../../../../tools/Validation/Erlang.DirectOtpCompatibility/utility_capture.hrl) and [replay](../../../../tools/Validation/Erlang.DirectOtpCompatibility/UtilityReplay.cs) compare guest results, exception classes, reasons and complete captured guest stacks. No PID, port, monitor reference or function is serialized into this fixture.

| Execution | Exact results | Exact guest stacks | Rejected incomplete selections |
|---|---:|---:|---:|
| [Managed](utility-final-Managed.json) | 5,058/5,058 | 1,827/1,827 | 10 |
| [BEAM on .NET](utility-final-Beam.json) | 5,058/5,058 | 1,827/1,827 | — |
| [Isolated Managed](utility-final-Isolated.json) | 5,058/5,058 | 1,827/1,827 | 10 |

The BEAM run selected the three original OTP images. All three modes explicitly selected eight Managed helpers including `rand`, `string`, `unicode` and `unicode_util`. Both strict modes also selected each provider independently with its dependencies. The [isolated process](utility-isolated-assemblies.txt) had no original BEAM execution engine, CLR execution engine, compiler, pinned images or loose BEAM files. Its environment omitted `PATH` and every `ERL*` variable.

The [initial Managed run](utility-before-Managed.json) reproduced a missing source frame for `rec_env:size([{map,bad}])`. OTP returns an error with reason `{badmap,bad}`. It retains `erlang:map_size/1` and the calling `rec_env:env_size/1` at line 140. Treating the final BIF like a tail call to another module dropped the second frame. The emitter now retains the caller at this primitive in `rec_env`. The [regression test](../../../../tests/Erlang.Tests/Compiler/Integration/CompilerOtpChecks.Utilities.cs) requires that frame and reason. All three comparisons above include the original failing input.

## Source coverage

- The name server runs as a linked guest process, monitors its parent and receives matching tuples in mailbox order. Queries after casts check state and message order. The replay also requires the worker to terminate when the parent exits. Host checks exercise a stale unrelated reply, an exit on missing previous name, and reinitialization.
- The environment tests exercise layered maps, recursive binding, shadowing, deletion, malformed inputs and seeded generation. Twelve observations reconstruct `fun erlang:min/2`, validate the released closure name, index, fingerprint, arity and capture order, then force a stored thunk and inspect the resulting environment. Six more reconstruct `fun erlang:integer_to_binary/1`. A host case preloads keys 957 and 472 so that two collisions force the enlarged range and produce 3414, as in OTP.
- The version cases replay 195 observed calls from `versions_SUITE:compare/1`, `branch_base/1` and `branch/1`. They also include 2,299 distinct version strings from the pinned OTP table, large integers, Unicode text, malformed byte sequences, improper lists and comparisons. The suite methods run on the OTP reference. The .NET comparison replays their observed public calls. The other two suite entries and the full ASN.1 and compiler suites were outside this check.

The [generator fixtures](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/DirectOtpUtilityFixtures.cs) pair six accepted forms with 17 rejections, including guarded or timed receives, unexpected captures, altered key-range arithmetic and invalid imports. All 175 compiler-profile rejection cases passed. `--check-direct-otp` reproduced the generated files. The [ordinary](utility-host-ordinary.txt) and [isolated](utility-host-isolated.txt) probes each passed 11 new cases and the existing ownership test. The latter checks all ten compiler owners, 50 required dependencies and 359 private bodies. The probes ran before a layout-only formatting pass on the test harness. The full combined test run remains an integration check.

## Reproduction

From the repository root, [run.ps1](run.ps1) stages the source and table with the pinned Git tag, checks the generated sources, captures with `capture.escript --utilities` and replays all three modes with the direct compatibility tool. The focused report accepts an existing run directory via `escript docs/validation/part-2750/direct-otp/report.escript --utilities <run-directory>`. The combined script also checks the previous plan via `Verify-Previous.ps1 -IncludeXmlExport`.
