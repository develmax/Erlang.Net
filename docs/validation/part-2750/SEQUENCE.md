# Sequence, integer and BEAM observations

The integration run uses the Release gate libraries and OTP 29.2.1,
release tag commit 6c3c93a67d57d665c2fe204fcf587cb22eaf328f.
The exact Core, Beam and Stdlib digests and all 14 profile results are
recorded in sequence.json. The one- and two-scheduler native captures
were executed again. The earlier and current native case digests agree in
all 20 comparisons in seq1-baseline.json. Those comparisons distinguish the
different intermediate library combinations. Each earlier count comes
from its own retained capture.

## Scope of the register

The lists:seq/2 observation recorded in Part 2748 is resolved for the
original caller. At 1,024 elements the `data` and `both` cases have 1,598
young words and 4,184 total words in the ordinary waiting peer. They used
to have 2,586 for both fields. With `data`, the sleeping peer has 2,060
words and a stack of five. With `both`, it has 2,572 words and a stack
of 517. All ten original erlang:hibernate/0 observations matched the
complete native ETF, including queued and reload cases. This addresses
the two waiting-peer discrepancies in that entry. Resource pressure and
unannotated frame cases need independent testing. The two peers provide
no evidence to close erlang:hibernate/3, proc_lib:hibernate/3,
proc_lib:wake_up/3 or arbitrary process_info/2 resources.

The following rows record additional differences outside the one open
lists signature in the register. Counts refer to complete rows unless
marked as values or deltas. Rows from independent probes are not added
to a unique signature count.

| Route | Earlier evidence | Final Release run |
|---|---|---|
| Managed lists:seq/2 and seq/3, live workers | Both initial runs had 105 correct endpoints but only 33 equal heap histories. A 65,536-element call completed before cancellation. | 105/105, the native killed result, 21 boundary terms, invalid input and low-heap controls. All seven ETF cases match. |
| Direct and dynamic list calls | Public error locations were missing. The prior managed provider charged one reduction per sampled call. | 14/14 pairs of exception frames and 39/39 reserved call deltas per provider. |
| Equal-start MFA actors | The initial state matters, as shown by the separate loading controls. | 117/117 reduction deltas and all six start/finish snapshots per provider at 233, 610 and 17,731 words. |
| Admission of valid OTP list callers | The original seq_2 entry was rejected for both providers before execution. | The six original seq_loop, seq_2, seq_2_e, seq_3, seq_3_e and otp_7230 cases pass on both providers. otp_7230 exercises 9,261 triples and 441 pairs. |
| List-call return proof | Failure-only calls incorrectly contributed a normal edge in validation. | All 8,670 projected type decisions agree on 30 signatures, including 6,083 impossible normal returns. |
| Boxed integer identity | 25/40 complete rows despite 40/40 correct values. | 40/40 for literal, negative, private and dynamic operands. |
| Individual integer operators | Addition, subtraction and multiplication had 21/96 complete rows. With only the guest dispatch correction these grew to 33/96. The five adjacent operators then had 73/156. Values already matched. | 96/96 for +, - and *, 60/60 for div and rem, 96/96 for band, bor and bxor. All initial, live, collected and answer fields agree. |
| Aligned integer ranges | 55/192 on each list provider. All endpoints already agreed. | 192/192 per provider, including signed and immediate transitions. |
| Uneven steps and controls | After the first guest dispatch correction the managed provider had 0/168, then 79/168 after fragment handling. After division handling both providers had 165/168. | 168/168 per provider. The last three singleton differences were already present in the input producer before the range call. |
| Adjacent multiply and add | 76/128 for each of the two input origins. | 128/128 for each origin. Both operand orders and independent repeated-use and call controls agree. |
| Paired quotient and remainder | 162/210 with correct numeric answers. The four affected adjacent forms had 18/30 each. | 210/210, including both orders, line markers, use of the first result as an operand, and a separate call. |
| BEAM fconv | The earlier scheduler example produced 1.0000000000000002 for an expected 1.0. The correction predates the current series. | A regression control passed 565/565 with 32 expected errors at each worker setting. |

## Causes and evidence boundaries

The managed sequence loop previously created a complete portable list
and transferred it as a single unit. It now keeps actual operands,
the rooted accumulator and the next integer alive through the collecting
instructions. Allocation and helper checkpoints follow
[lists.erl](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/lists.erl#L478-L554).
This preserves the measured group boundaries and creates opportunities
for interruption. Direct portable host calls retain their existing
construction contract.

The guest arithmetic path had detached neutral boxed results at a public
registry boundary. Existing owned inputs now remain valid until publication.
Fresh boxed results and division padding occupy real arithmetic fragments
with live roots. The combined operations follow
[the native selection rules](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/jit/x86/ops.tab#L1146-L1212)
and [integer division layout](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_arith.c#L1141-L1248).
Register overlap, failure targets and binding identity constrain pairing.
Opaque overrides, actual instruction checkpoints and signed floating zero
have independent controls. Only a demonstrated lack of a normal return
removes a normal successor in list-call validation. Handler, frame and
register checks remain necessary.

These differential workers execute BEAM callers on .NET. Managed and
original list providers are distinct selections. Strict managed-only tests
are separate. The full OTP lists_SUITE and all process-loading histories
are outside the six direct suite entries. The existing maximum list length,
boxed-digit limits, raw allocator over-reservation, temporary CLR allocations,
general CPU architecture parity and all scheduler interleavings remain
outside the verified scope.

A native final-addition overflow can produce context-dependent top-frame
arguments in the combined multiply/add path. Numeric overflow behavior
was checked. Matching those context-dependent arguments remains open.
The earlier signed boundary, negative-zero, trace, saved-call, override and
forced-GC checks belong to the permanent test set, outside the 14 external
profiles. Changes in elapsed time alone were not used as a semantic result.
