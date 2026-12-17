# Part 2571 — Join local producer returns for list comprehensions

Base 6325ab01acc2714465258915e39145584850da77. Compiler SHA-256 b4062b52232c6d251b3cdc80621345e35baf6f683a0d6587c8cbbb193fa25a59. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Join normal exits of all clauses of a statically resolved local producer. Follow final expressions in sequences and case branches. Omit the generator failure branch only for a proven nil-terminated spine and keep producer evaluation, exceptions and side effects. Reused the existing C# proper-list predicates and recursive mapper builder after reading Apache-2.0 OTP beam_ssa_type:infer_type for is_nonempty_list and beam_ssa_type:simplify. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 83.03 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 79.251 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.266 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2570 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 578 to 587 of 1552 functions, with no lost matches. 9 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 142 missing function keys before and 142 after. Generated-only keys changed from 26 to 26. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks results and process dictionary effects, multiple clauses, malformed generator inputs and a producer with an improper tail.

The [parent failure](parent-focused.json) reproduces an unnecessary nil test for two local producers. [All 418 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
