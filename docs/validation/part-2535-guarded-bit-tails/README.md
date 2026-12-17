# Part 2535 — Keep measured bytes live through guarded bit construction

Base bc51499adab5baeb5fb1283960b3924ff0d1bfd5. Compiler SHA-256 a32e9ea9e805e1058da323677fecc5bc18ec6756f6fe37a8dfce43115583db7d. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

After checking the converted byte length, preserve the binary in X0 when no further call precedes construction. Evaluate the shift in the guard with a failure label. Prove the shifted value and source are integers on the successful edge. Reserve heap space for the outer list in the binary constructor. Reuse the tagged exit path for failed guards, retaining the original operand. Fall back when the field width and guard disagree. Reused the existing C# tuple field planner, segment encoder and tagged exit emitter after reading Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 3 | 0 | 0 | 178.049 |
| [Candidate](package-bytes.json) | 0 | 3 | 0 | 0 | 173.426 |
| [Controls](controls-bytes.json) | 48 | 0 | 0 | 0 | 203.121 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The control filter required is_eq_exact and put_list with either element/2 or byte_size/1 in the same function. The parent images are the previous candidate outputs from Part 2533, checked again against the installed images. The worker counts were one and two. Timings overlap. Independent comparisons read all emitted files and installed originals. No cached compilation results. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 988 to 997 of 1656 functions, with no lost matches. 9 additional encoding helpers agree across the three PER versions. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [series](series.json) verifies parent and candidate image hashes across Parts 2533–2535 and checks the 36 distinct gained bodies against this final disassembly. The [fixture delta](fixture-delta.json) normalizes the source path. The guarded field and both module_info functions agree. The mismatched-width refusal case retains its original value behavior and still differs by instructions.

[Native results](native/results.json) and [additional probes](native-audit/results.json) record exit codes, hashes and durations. Windows ERTS exercised enc_IP4Address and enc_IP6Address with absent fields and boundary values, invalid conversion and length, and exit terms for negative, oversized and noninteger operands. Extra Windows ERTS probes exercise the changed audited descriptors in versions 2 and 3. The fixture checks a non-octet width and a deliberately mismatched width. All 17 ERTS runs exited normally, with identical output for each set of probes.

The [parent failure](parent-focused.json) reproduces excess frame slots and repeated projections. [All 103 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
