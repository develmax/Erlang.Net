# Exception tuple in debug information

## Source and admission

OTP 29.2.1 commit `6c3c93a67d57d665c2fe204fcf587cb22eaf328f` builds `lib/compiler/test/beam_debug_info_SUITE.erl` with `beam_debug_info`. The catch clauses at lines 203–210 select a handled throw or render the class, reason and stack. OTP's `lib/compiler/src/beam_validator.erl` describes tuple construction at lines 640–650, `try_case` at 843–856 and `build_stacktrace` at 860–868.

The [previous refusal](before.json) and the [new preparation](after.json) use the same SHA-256 `3E0A14B0D964B8DD1A62A08E16304206551A31B4C0EBF43BE5BCE08447D467AE`. In the linked stream, instruction 316 of the image belongs to `do_smoke/4`. It sees ordinary terms in X0 and X1 and a saved trace in X2. The previous implementation refused the ordinary tuple read at this point.

The matching release sequence is shown below. The assembler offsets are relative to the disassembled function, before removing debug markers.

```
220 try_case Y9
221 test_heap 4,3
222 put_tuple2 X0, [X0, X1, X2]
223 is_tuple X0, fail 43
224 test_arity X0, 3, fail 43
225 get_tuple_element X0, 0, Y9
226 get_tuple_element X0, 1, Y7
227 get_tuple_element X0, 2, X0
```

The proof requires every instruction in this sequence, a common label for both tests, and two distinct destination slots in the current Y frame. An interior label or an additional operation breaks the match. The frame validator calls the normal slot writer for each projected value, including its checks against active handler slots. X0 receives the saved trace kind. A subsequent `build_stacktrace` can turn it into a guest list. Ordinary tuple construction continues to reject raw traces.

The execution engine preserves the six instruction checkpoints from construction through extraction. The two tests are true by construction and registers are copied in extraction order. No raw trace is put into a guest tuple. The exception handler also clears any pending projection when unwinding.

## Execution and negative controls

The [small fixture](../../../../tests/Erlang.Tests/Resources/Beam/trace_projection.erl) reproduces the same sequence with Y2 and Y0. ERTS 17.1.4 supplied 16 reference results for ordinary return, matched and unmatched throws, exit and error, each with a small or larger payload. Ten results carry both guest frames, including file and line. [Capture](capture.escript) trims only the caller outside the guest module. The .NET replay compares each complete result. All 16 agreed.

[Eight checks](focused.txt) passed in a focused runner compiled against the changed runtime. Four cover the projection and four exercise the existing trimmed-frame exception rules. The projection checks include 12 negative mutations across the heap bound, tuple source and destination, tests, element order, slot aliasing, out-of-frame writes and a raw-trace destination. The mutated streams must fail frame validation. The fixtures are linked instructions derived from the release image. The host test also prepares, publishes and executes the unmodified minimal BEAM image.

## Reproduction

Run the [direct OTP procedure](../direct-otp/README.md) with `-WithTests` on the checkout containing this change. From the repository root, pass its output directory to the following command.

```powershell
./docs/validation/part-2750/trace-projection/run.ps1 -DirectRun $Output -OracleBin $OracleBin -DotNet $DotNet
```

The script uses a fresh directory, rebuilds the fixture with `erlc +beam_debug_info +deterministic`, compares the fixture and ETF digests, checks admission of the complete suite and selects the eight cases from the normal test host. It also repeats the connected consumer checks with the complete suite image in place of the earlier focused decoder. That comparison exercises six decoder calls. It does not exercise the distributed smoke test or claim a successful Common Test run.

The [complete-image replay](whole.json) prepared and published the original `export_all` image identified above. All six calls to `decode_entry/3` and `decode_entries/3` matched the release. The companion images `beam_call_types` and `beam_ssa` each passed six calls. Together these reuse the existing 18 expected compiler calls. The connected set still matched 73 of 73 results and all 30 exception stacks. These repeated cases do not increase unique coverage counts.
