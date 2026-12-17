# Part 2549 — Schedule closure exchanges across typed and unrestricted returns

Base 89fc06794fbb61286532929cdd9ac4310277502e. Compiler SHA-256 9deec89835d176869d8a0783fff7cf5f693f541963f39a12953812a69b6779d3. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Schedule the old X value before make_fun3 if the returned term is unconstrained by a tuple field projection or catch. A capture reading the overwritten temporary prevents the transformation. Keep the exchange for a tuple constructor with an empty environment when the prior move used the first fresh register above the live prefix. Reused the existing C# closure destination writer and instruction reader after reading Apache-2.0 OTP beam_ssa_type:opt_make_fun/4, beam_ssa_codegen and beam_block:swap_opt_block/2. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 74.641 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 94.756 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 18.081 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2548 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 548 to 554 of 1652 functions, with no lost matches. Six functions gained across six modules. ct_logs:get_format_args/1 still uses a different lambda index. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. The eight modules loaded and returned their own identities in three builds under Windows ERTS. The fixture exercised plain and tagged projection, an invalid tag, normal and thrown callback results, and a known tuple result.

The [parent failure](parent-focused.json) reproduces incorrect placement of a closure around the argument exchange. [All 120 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. The first candidate fixed five functions but failed the known tuple result fixture. See the [first disassembly](first/closure_exchange.gen) and [reference](first/closure_exchange.ref). The revised pass preserves the typed exchange. All ten fixture functions agree after normalizing source paths. The pinned compiler warned about deprecated catch syntax, exercised intentionally.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
