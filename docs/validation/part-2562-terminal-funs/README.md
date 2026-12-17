# Part 2562 — Elide stack frames for terminal closure arguments

Base fcbf7a729cc53bcbae9c2fe7999f70bc701c14df. Compiler SHA-256 1c013b8e32a946294412398affb5ad8e8241bbc500b82c039d755d84f2ad32ee. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Examine a straight-line block from allocation to the matching tail release after a guard or at a branch target. Preserve the heap request and live prefix, eliminate redundant saves and rebuild the capture vector from X inputs. Reuse a last-use capture for a two-argument exchange. Keep trap calls framed. Treat unmodeled list calls and the successful exit of an opaque call inside try as unrestricted results. Reused the existing C# terminal closure frame pass and argument cycle writer after reading Apache-2.0 OTP beam_ssa_pre_codegen:need_frame_1 and collect_available, beam_call_types:types/3, beam_block:swap_opt_block. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 10 | 0 | 0 | 75.777 |
| [Candidate](package-bytes.json) | 0 | 10 | 0 | 0 | 89.144 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 18.632 |


The [first focused run](first/focused-0.json) passed 349 of 350. The selected/2 fixture still carried a frame for a saved argument whose register becomes available at the last capture. Applying the pass to the emitted instruction stream removed five bytes. The [first delta](first/delta.json) also showed no progress in erl_types. A narrowly scoped second check after frame compaction now covers exchanges with a consumed capture. The next run reused the test binary with the same test sources and selected argument, capture, exchange, callback and whole-module dependencies. The [first fixture](first/check-selection/terminal_fun.gen) and earlier failures remain available.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2561 ran on the identical list before the first change. Its images and receipts were kept unchanged for the dependent retry. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 717 to 746 of 1932 functions, with no lost matches. 29 functions gained across nine modules. The fixture still emits call_fun in use/1 where OTP has a known target. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Ten modules ran module identity probes on installed, parent and candidate images. The fixture exercises a failed guard, local and external calls, returned closures, captured values, opaque results and an exchange for a known typed result.

The [parent failure](parent-focused.json) reproduces the redundant allocation before make_fun3. [All 137 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [22 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
