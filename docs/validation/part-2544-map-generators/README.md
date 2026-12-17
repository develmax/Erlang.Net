# Part 2544 — Extract map selections into recursive list helpers

Base 5c4b83b7ae41a21e1ec68ffc5988d8f5e882fefd. Compiler SHA-256 80799ff1025910dc17f6a82fd3fc314fb5ce2020a19a467ec827008e35391891. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Lift map selection into a recursive list helper. Read the selected field in place or retain its map for an alias. Skip non-maps and missing keys for relaxed generators. Keep the rejected row available for badmatch in strict field projection. Support runtime keys and guard captures. Suppress bad_generator only after a dominating successful length check or existing proper list proof. Preserve the captured value in recursive calls. Allocate only for the accepted row. Reused the existing C# list helper builder and map emitter and register moves after reading Apache-2.0 OTP v3_core:lc_tq/5, beam_ssa_codegen and the pinned release list generator instructions. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 41.853 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 41.156 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.937 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The historical Part 2507 helper inventory led to eight modules using map patterns. The dynamic-key fixture covers an isolated mapper. The nested parent in observer_perf_wx still needs helper ordering across closures. The control set preserves the 38 earlier matches and adds orddict, ordsets and proplists. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 389 to 396 of 1019 functions, with no lost matches. Five new helpers and two callers now agree across edlin_expand, inet, msacc and net. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. All 16 functions agree, including strict and dynamic helpers.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS exercised the selection fixture on maps, missing fields, non-map terms, exact integer and floating comparisons, strict mismatch and an improper input tail. Windows ERTS also loaded the eight candidates in three versions and printed matching msacc reports from three synthetic thread measurements.

The [first attempt](first/delta.json) passed the original 339 focused tests but emitted allocate with its operands reversed, losing live X roots. [Frame operands](live-correction.json) show the corrected values. The [strengthened regression](live-failure.json) failed on this intermediate compiler. The second attempt [failed one of 337 tests](second/focused-0.json) because strict generators took a different dispatch path. The common mapper dispatch now saves only one Y slot and preserves the full live prefix across allocation. The final run targets the affected generator, map, alias, capture, recursion and filter cases plus the two whole-module checks.

The initial report export asserted that every changed helper existed in the parent. A quoting error interrupted the first correction. The corrected export records absent helpers in the parent directory and checks the disjoint sets of present and absent functions.

The [parent failure](parent-focused.json) reproduces absent helper functions. [All 118 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
