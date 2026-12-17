# Part 2560 — Bound recursive type demands and reuse tuple argument registers

Base f12eeb5b1399b402140395fce215e0251c5f77ae. Compiler SHA-256 3130a2fc5cf258dde291ef19ad9a494990091ba8590c42bb71c59900b47a429e. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the checked tuple register at its last projection and the next outgoing register for the earlier field. Rotate three values when the tuple is also passed to the call. Reject aliasing and unproven fields. Apply the OTP argument depth of four before hashing a backward structural demand. At the cutoff, discard exact tuple and nested value proofs. Reused the existing C# projection flow and argument cycle writer after reading Apache-2.0 OTP beam_ssa_pre_codegen:collect_available, beam_ssa_codegen:break_up_cycle, beam_ssa_type:argument_type and beam_types:limit_depth. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 16 | 0 | 0 | 622.066 |
| [Candidate](package-bytes.json) | 0 | 17 | 0 | 0 | 205.071 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 17.745 |

The parent stopped after 14 images. A second process completed the two remaining xref modules. All three parent attempts at zip and the first projection build hit [stack overflow](failures/crashes.log). Repeated [managed frames](failures/overflow-methods-7048.txt) showed nested RequiredTuple hashing during ProvesStructuralValue. The type depth fix precedes memoization. The [original compiler error](failures/inbound/stderr.log) and both reduced runs are preserved. The [parent table](parent/report.json) combines completed rows from [inbound](failures/inbound/report.json.progress.jsonl) and [finish](failures/finish/report.json.progress.jsonl). The seventeenth parent result is a crash. The parent time includes the stalled process until termination. The [zip diagnostic](zip-delta.json) records 53/174 normalized matches separately. The [first diagnosis](failures/package/diagnose.log) failed on the missing image.

The first [archive assertion](zip-execution/original.log) expected bad_eocd for a four-byte input. The reference instead returned an EXIT containing badmatch. The [corrected probe](zip-execution-b/probe.eval) checks a binary roundtrip, the failed binary and the first five stack entries on the installed and compiled images. Both produced the same output.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2559 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 951 to 970 of 2965 functions on the 16 comparable modules, with no lost matches. Nineteen functions gained across ten modules. The fixture still differs at funpair/1 on the closure exchange. No whole file gains or losses in the comparable set. The compiler again produces a different zip image. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. The 17 reference and candidate modules and 16 available parent images ran module identity probes. The fixture checks direct, shifted and retained tuple fields, fallbacks and a recursive descent. Module identity tests do not establish full behavior.

The [parent failure](parent-focused.json) reproduces the extra projection copy before adding the recursive case. [All 464 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
