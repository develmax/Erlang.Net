# Part 2545 — Retain helper identities around independent exception regions

Base a82eef6a849446632a3df3aedb9c140b7414ba40. Compiler SHA-256 0522a317ba51b2edbe10e0d517f344092f502f077088b5539ec775be19cc5332. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Check whether an independent try expression creates any local function identities. Retain the original fallback when a protected region owns a helper or uses after. If one sequence owns every definition, check Core identity and both orderings before lifting generator helpers from a branch. Reused the existing C# local definition ordering and register moves after reading Apache-2.0 OTP v3_core:expr/2, lc_tq/5 and beam_core_to_ssa:try_cg/7. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 30.192 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 32.83 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.928 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The Part 2507 inventory identified missing list helper identities. The candidate set uses exception regions and sibling generators or closures. Reused the 41 control paths from Part 2544. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 217 to 223 of 700 functions, with no lost matches. Six more match including both argparse:parse/3 helpers, the captured map key helper in observer_perf_wx and three functions in observer_app_wx. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. All five list helpers agree. Three functions still differ. The old inlined-0 helper in observer_app_wx became inlined-1 as required by the reference.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS tested a raised exception before a protected region and the same exception caught inside another region. The fixture checks the protected failure path, captured keys, sibling closure ordering and a case fallback. All eight modules loaded on three builds. [Flag and input checks](positive/results.json) and [invalid options](probe/results.json) compared ten calls of argparse:parse/3 on the original, parent and candidate. Compared results include parsed values and commands or the error path, argument and value. The checks omit command metadata and formatted diagnostics.

The [first attempt](first/delta.json) passed the original 339 focused tests but emitted allocate with its operands reversed, losing live X roots. [Frame operands](live-correction.json) show the corrected values. The [strengthened regression](live-failure.json) failed on this intermediate compiler. The second attempt [failed one of 337 tests](second/focused-0.json) because strict generators took a different dispatch path. The common mapper dispatch now saves only one Y slot and preserves the full live prefix across allocation. The final run targets the affected generator, map, alias, capture, recursion and filter cases plus the two whole-module checks.

The [parent failure](parent-focused.json) reproduces absent helper functions. [All 410 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran together. The original report audit flagged a duplicate. The focused filter also selected protected-try-module-matches-otp. Both executions passed. The combined report counts the 410 distinct tests once and retains both raw reports and the original 411-entry manifest.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
