# Part 2546 — Place mapped heads in outgoing argument registers

Base 604e995893aae378bd3482d838d7e78df36f3bad. Compiler SHA-256 2dfdd822cc846d13cec6cf27d0497b2f4db6ed2f3cbe6ed52403dfa65413f3c7. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

For an ordinary mapped call with multiple captures, check that the arguments are a permutation of the element and the captured values. Save captures in reverse register order. Extract the head into its outgoing register. Schedule moves and swaps, reloading the displaced capture from its stack slot. Reuse the recursive call and trim sequence. Keep repeated operands on the existing path. Reused the existing C# ordered register moves and register moves after reading Apache-2.0 OTP beam_ssa_pre_codegen and beam_ssa_codegen:order_moves/1 and collect_chain/3. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 34.344 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 31.829 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.741 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The selection uses direct calls with captured arguments and neighboring helpers in the Part 2507 inventory. All Part 2545 control paths were retained. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 268 to 273 of 848 functions, with no lost matches. Five helpers in edlin_type_suggestion now agree. Two observer_perf_wx helpers still differ in capture ordering. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. Both permutation helpers agree. The repeated argument control retains its earlier schedule.

[Native results](native/results.json) record exit codes, hashes and durations. All eight modules loaded and returned their identities on the original, parent and candidate builds. Windows ERTS checked empty and improper lists, a middle and a final element argument, reordered captures and a repeated operand.

**Correction to Part 2545, 2026-12-17.** The paragraph beginning “The first attempt” in the previous report was carried over from [Part 2544](../part-2544-map-generators/README.md). Its frame and strict generator failures apply only to Part 2544. The original data are [initial delta](../part-2544-map-generators/first/delta.json), [live counts](../part-2544-map-generators/live-correction.json), [reproduction](../part-2544-map-generators/live-failure.json) and [strict failure](../part-2544-map-generators/second/focused-0.json). Part 2545 recorded 410 distinct passing tests, six function gains and zero whole file gains.

The [parent failure](parent-focused.json) reproduces unnecessary swaps after extraction into X0. [All 353 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests were run as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
