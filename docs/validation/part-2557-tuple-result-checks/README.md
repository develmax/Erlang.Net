# Part 2557 — Prove tuple widths and keep frame compaction monotonic

Base a3f9b2a12b53c99526ba9bcd885696f04dfc38b2. Compiler SHA-256 da1261a2f8e631b4de548587bf6d926d86b9f5a951aca6c32e42e7e8e940d9ca. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the existing local fixed tuple proof for arbitrary tested widths. Index results by the current emitted entry and width. Follow the successful X0 result through a direct copy or stack initialization. Stop at joins and unknown producers. Apply the structural input proof to direct entries of private functions with no escaping references. Do not enlarge an allocation based on stale operands outside an ownership-compacted frame. Eliminate only the tuple and exact arity tests with a common failure and preserve tag, field and list tests. Reused the existing C# fixed tuple result analysis and physical entry map after reading Apache-2.0 OTP beam_ssa_type and beam_call_types. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 31.646 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 31.057 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.775 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2556 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 193 to 195 of 564 functions, with no lost matches. Two functions gained in observer_lib, progress_dialog_destroy/1 and progress_dialog_pulse/1. The four local tuple shape checks in demo init/1 are gone. Field order, live ranges, slot assignment and nested dispatch still differ. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight modules returned their identities on the installed, parent and candidate builds under Windows ERTS. The fixture covers direct and relayed products, a mixed atom and tuple producer, a wrong tag, and an empty list in a product. It checks exact badmatch values.

The [initial run](initial/package/report.json.progress.jsonl) stopped after three files. During compilation of io_lib_pretty a [diagnostic build](cycle/package/stderr.json) detected a repeated instruction hash. In the [pass list](cycle/stages.txt) frame compaction at 74 reduced the frame from 16 to 15. The linear trailing-slot pass at 44 grew it back after seeing an operand in a dead failure block. The original process was stopped after the repeat was confirmed. The automatic diagnostic on the incomplete output [failed](initial/package/diagnose.log). The complete rerun compiled io_lib_pretty in 8.09 seconds. Seven [print/1 results](positive/results.json) agreed byte for byte with OTP and the parent, including nested and improper terms.

The synthetic frame check initially [duplicated the end instruction](frame-test/parent.log). The corrected test [fails on the looping build](frame-retry/parent.json) and [passes after the fix](frame-retry/final.json). This single extra execution of the aggregate test includes the final frame fixture. It adds no new test name to the selection.

The [parent failure](parent-focused.json) reproduces a redundant shape test on a fixed-width product. [All 286 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [22 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
