# Part 2581 — Propagate guarded capture types into closure comparisons

Base f0002e272a7365bbff1aed68c1580cb2695b6175. Compiler SHA-256 5ecb28ec4d4eafd7acea31000b1334e4ef5e9cc7271caaef628d51b7eca23f06. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Pass successful atom and integer tests into the matching hidden parameters of lifted functions. Meet evidence from closure constructions and exclude exported entries and direct calls. Stop at label joins and writes to a parameter. Preserve unknown operand types on unguarded paths. Reused the existing C# closure table, callback copy tracer, typed comparison emitter and decoder after reading Apache-2.0 OTP beam_ssa_type:opt_make_fun and update_arg_types plus beam_a:rename_instr. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 196.777 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 143.661 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 18.924 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2580 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 463 to 468 of 1838 functions, with no lost matches. 5 more normalized functions matched across 2 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. All five lifted comparisons match. The enclosing conditional/2 and pred/1 still allocate frames absent from the reference.

[Function identity coverage](function-keys.json) shows 209 missing function keys before and 209 after. Generated-only keys changed from 125 to 125. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture covers exact equality, inequality, an integer limit, unguarded input and a branch with a non-atom fallback.

The [first attempt](failed/focused-0.json) passed 189 of 190 selected tests. The integer capture reached the comparison directly. Tuple patterns introduced a frame between the entry and the atom comparison. The [diagnostic build](failed/trace/build.log) emitted the assembly but failed while resolving the runtime for its dependency manifest. Loading the isolated assembly with the matching runtime produced the [instruction trace](failed/trace/trace.log). A review of the allocation fix caught a fall-through from line metadata to the live-count check. The final scan skips line records and crosses frame allocation only inside its live X prefix. It reuses the unchanged test assembly and the parent images. The [first attempt's seven files](failed/package/report.json) all differed and its 41 controls matched.

The [parent failure](parent-focused.json) reproduces a missing type on a guarded capture. [All 192 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
