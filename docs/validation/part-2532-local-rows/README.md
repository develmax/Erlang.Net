# Part 2532 — Prove tuple shapes across local producer results

Base efec2b0cd4052b92584670a35c240957133fc129. Compiler SHA-256 3a32eeafa6a70c4efafaf0f44e530a35276b2b7449c8d5d9c9dc2a35614de7eb. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the shared iterative producer analysis for direct calls. Visit each local function once, prove proper tails and match element arity and tag on all returning paths. Follow unary sort and reverse. Join both operands of append, including the possibly improper right side. Retain every call and preserve exception order. Reused the existing C# generator, binding resolver and projection emitter after reading Apache-2.0 OTP beam_call_types, beam_ssa_type and beam_ssa_pre_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 102.461 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 121.565 |
| [Controls](controls-bytes.json) | 203 | 0 | 0 | 0 | 277.011 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The control filter required get_tuple_element, get_list, put_list and call within a function. The worker counts were one and two. Timings overlap. Independent comparisons read all emitted files and installed originals. The parent comparison was reused from Part 2531 with the same binary and inputs. The candidate and controls were recompiled into separate directories.

[Normalized instructions](delta.json) improved from 361 to 363 of 1,193 functions, with no lost matches. 2 more release functions matched. No complete BEAM files gained or lost. The [first differences](differences.tsv) and [ranking](groups.json) include four additional generated-only keys. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes only the source path. Two filter helpers, table/0 and rows/1 still differ in the fixture. The gains were the generated helpers under edoc_tags:tag_names/0 and dialyzer_cl:unknown_warnings/1.

[Native results](native/results.json) record exit codes, hashes and durations. All seven module pairs loaded and ran module_info in Windows ERTS. Public checks exercised edoc_tags:tag_names/0 and two ASN.1 diagnostic formatters. The isolated fixture also checked sorted and reversed rows, mixed tuples, tag filtering, improper lists and empty results. TLS sessions were not exercised.

The [initial harness failure](initial-reader/parent-focused.json) came from the code reader without an external function factory. The unchanged external fun fixture ran under native OTP and was checked with the [artifact inspector](inspector.json). The permanent managed test uses a local function to inspect instructions. The preview style check reported a pattern indentation change even after loading the editor configuration. The SDK formatter corrected whitespace and the focused check passed. The [parent failure](parent-focused.json) reproduces the extra tuple tests. [All 63 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style on the three changed files, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
