# Part 2561 — Order tuple fields across live arguments and frame allocation

Base 44cb1ac67aa53a48823b3be13d459921e6c0ed3a. Compiler SHA-256 bf76267b35c64a447eec05977420d45301c705419eca4c67bceadc5b568eaea1. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Order adjacent fields by index before allocating their destinations. Allow a live argument between the two field destinations. Carry tuple proofs across an allocation only inside its live prefix and across X to Y stores. Preserve the original order without a dominating shape check. Reused the existing C# projection flow and argument cycle writer after reading Apache-2.0 OTP beam_ssa_opt:ssa_opt_get_tuple_element, beam_ssa_pre_codegen:collect_available and beam_ssa_codegen:break_up_cycle. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 9 | 0 | 0 | 93.784 |
| [Candidate](package-bytes.json) | 0 | 9 | 0 | 0 | 81.193 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.953 |


The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2560 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 469 to 474 of 1359 functions, with no lost matches. Five functions gained in asn1ct_check, auth, dets_v9, supervisor and ttb. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Nine modules ran module identity probes under Windows ERTS on the installed, parent and candidate images. The fixture also checks a live middle argument, saved root, tagged tuple and failed pattern.

The [parent failure](parent-focused.json) reproduces the extra field copy. [All 446 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
