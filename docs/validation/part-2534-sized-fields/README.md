# Part 2534 — Keep measured bytes across calls and trim expired tuple slots

Base 5958d283bd13ae1e9c88858b29c644ff1e8895b4. Compiler SHA-256 7fa0dab5ef8e014b89806537fa37643f93deb17b70be50505e4d647c1d9501d0. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Keep converted bytes in X0 through byte_size/1 and save them before the exact length test. A failed test raises if_clause at the original line. Only the success edge can project another field or call the tail producer. Delay literal list heads until construction. When the tail call is the only remaining call, reuse the expired tuple slot and trim one slot on that edge. Reused the existing C# tuple field planner and projection emitter after reading Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 3 | 0 | 0 | 172.304 |
| [Candidate](package-bytes.json) | 0 | 3 | 0 | 0 | 178.049 |
| [Controls](controls-bytes.json) | 48 | 0 | 0 | 0 | 227.512 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The control filter required is_eq_exact and put_list with either element/2 or byte_size/1 in the same function. The parent images are the previous candidate outputs from Part 2533, checked again against the installed images. The worker counts were one and two. Timings overlap. Independent comparisons read all emitted files and installed originals. No cached compilation results. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 976 to 988 of 1656 functions, with no lost matches. 12 additional encoding helpers agree across the three PER versions. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. Both optimized bodies agree. The refusal case still differs in instructions and passes the value checks.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS checked the three versions of enc_StatisticsParameter for absent and present values, enc_PropertyParm, enc_EventParameter and enc_SigParameter for absent values, and error order for invalid input and length. The independent fixture also checks a branch that returns the original value instead of the converted bytes.

The [parent failure](parent-focused.json) reproduces the missing tail trim and additional frame slots. The [intermediate test failure](initial/focused-0.json) reported an invalid opcode or operand boundary. When there was no intervening producer, the converted bytes displaced the flag before the tuple died. The [disassembly](initial/check-selection/checked_octets.gen) shows an invalid Y operand after trim. All four candidate images [failed to load](initial/native/results.json) with badfile. The corrected frame holds the three simultaneously live values until the suffix is read. Only the present edge moves the binary and trims the frame. Crash dumps remain outside Git. [All 103 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
