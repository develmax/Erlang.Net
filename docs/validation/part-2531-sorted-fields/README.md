# Part 2531 — Preserve tuple elements through list permutations

Base 8ab847f74e8981ed6780ca4e23ede412620367b9. Compiler SHA-256 41affa0392c1b59a57b6485fdcbe4025b7eb7e595da9cd74f63d4f77d0646923. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Follow dominating list bindings and preserve tuple shape through unary sort and reverse. A successful map enumeration yields pairs. Check exact arity and any required tag before dropping generator tests. Keep mixed rows, unknown elements and producer failures observable. Reused the existing C# generator, binding resolver and projection emitter after reading Apache-2.0 OTP beam_call_types, beam_ssa_type and beam_ssa_pre_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 119.634 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 102.461 |
| [Controls](controls-bytes.json) | 203 | 0 | 0 | 0 | 259.162 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The control filter required get_tuple_element, get_list, put_list and call within a function. The worker counts were one and two. Timings overlap. Independent comparisons read all emitted files and installed originals. No cached compilation results. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 356 to 361 of 1,193 functions, with no lost matches. Five generated list helpers now agree in ASN.1 and TLS. Both mixed-row helpers in the fixture still differ. No complete BEAM files gained or lost. The [first differences](differences.tsv) and [ranking](groups.json) include four additional generated-only keys. Candidate passes are diagnostic leads. The extra changed diagnostic for create_change_cipher_spec/1 includes different literal map display order. The fixture matched [16 of 18 functions](fixture-delta.json) after normalizing the source path.

[Native results](native/results.json) record exit codes, hashes and durations. All seven module pairs loaded and ran module_info in Windows ERTS. Public checks exercised edoc_tags:tag_names/0 and two ASN.1 diagnostic formatters. The isolated fixture also checked badmap, bad_generator, skipped rows, duplicate use and empty lists. TLS sessions were not exercised.

The first compilation session was interrupted by a broken pipe before either build or corpus report completed. A PowerShell quoting error in the control wrapper also prevented that wrapper from starting. Fresh build logs and isolated parent and candidate receipts cover the recovery. The [parent failure](parent-focused.json) reproduces the extra tuple tests. [All 63 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Git initially flagged CRLF line endings in generated readiness output. Normalizing the text snapshots to LF preserved their content. Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
