# Part 2580 — Normalize relational BIFs after evaluation using integer type evidence

Base e4793dfe36d984d9fc02777a23433fb13bf6af4f. Compiler SHA-256 9b373318e597d9c1eb40ea0514970b937640d01e5b39527763b0b30cc4d7db0f. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Normalize the already evaluated operands of relational BIFs. Reverse greater-than into less-than, and less-or-equal into greater-or-equal. A strict comparison of a literal integer and a proven integer register becomes an inclusive comparison at the adjacent integer. Retain the original failure label, destination and side effect order. Rebuild import, atom and type indices from the normalized instructions. Reused the existing C# late instruction decoder, type table, compact writer and import registry after reading Apache-2.0 OTP compile:asm_passes and beam_a:rename_instr. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 76.552 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 107.954 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 20.934 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2579 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 481 to 483 of 1544 functions, with no lost matches. 2 more normalized functions matched across 2 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 122 missing function keys before and 122 after. Generated-only keys changed from 32 to 32. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks ordered comparison on integers, floats and atoms, large bounds and side effects. A second probe writes the same process dictionary key twice and checks both the comparison and final value.

The [parent failure](parent-focused.json) reproduces noncanonical comparison operands. [All 252 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
