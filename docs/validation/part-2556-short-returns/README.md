# Part 2556 — Unshare short returns on value-producing edges

Base 7479bb87f526e5d2040104a942fde9304fefe48c. Compiler SHA-256 120461174ad3c7cf92b31790f4a97c06b0b22a1af365206841ba87965ffd157c. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Treat a value-producing fallthrough to a short return label as the implicit jump inserted by OTP before sharing. Copy just the return, with its deallocation when present. Keep the original label for all other predecessors and never bypass a continuation or a handler. Reused the existing C# instruction decoder and short return logic after reading Apache-2.0 OTP beam_jump:eliminate_fallthroughs/2 and unshare/1. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 29 | 0 | 0 | 274.56 |
| [Candidate](package-bytes.json) | 0 | 29 | 0 | 0 | 270.023 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 20.193 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2555 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 1889 to 1924 of 4918 functions, with no lost matches. 35 functions gained across all 29 modules. The earlier experiment also matched ssl connection_information/2 but regressed the permanent frame test. Final placement preserves the frame test and leaves a trim difference in that function. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. The 29 modules returned their identities on the installed, parent and candidate images under Windows ERTS. The fixture compares a tagged result, a fallback value, a filtered list, a shared comparison and a catch on value and exception paths.

An earlier placement before frame scheduling [failed VerifyProductFrames](initial/focused-0.json) with 206 of 207 tests passing. Comparing [before](initial/product-b/product_probe.ref) and [after](initial/product-b/product_probe.gen) showed a four-slot frame in trimmed/1 instead of one. The final pass operates after scheduling and before table ordering. The regression remains unchanged. The [diagnostic scan](returns.tsv) records 1592 labels with a previous test referencing a short deallocate and return in the sampled OTP files. It does not count mismatches.

The [parent failure](parent-focused.json) reproduces an unexpected fallthrough into the alternative return block. [All 209 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
