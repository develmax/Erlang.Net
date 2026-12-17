# Part 2543 — Normalize commutative BIF sources after evaluation

Base 826f35f7103029cad5c78ecd502252aef1e65def. Compiler SHA-256 e25dcd98e726b26b87b7ac78e82b5ec3a3eae5de94b3b5db60a1fec0d40d2a43. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the twelve commutative operators from beam_ssa. Place a register before a literal in BIF and GC BIF instructions after evaluating both operands. Preserve register type information, failure labels, live counts and destinations. Exclude noncommutative operators and pairs of registers. Reused the existing C# compact operand reader and register moves after reading Apache-2.0 OTP beam_ssa:normalize/1 and is_commutative/1. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 25.419 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 24.273 |
| [Controls](controls-bytes.json) | 38 | 0 | 0 | 0 | 16.768 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The [scan](bif.tsv) found 7,755 BIFs with a register and a literal across 1,360 reference files. All put the register first. Ten of the twelve operators occurred in this form. The control set preserves the 26 earlier controls and adds twelve files covering literal BIFs. The parent comparison is the Part 2542 candidate with identical module inputs. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 198 to 199 of 492 functions, with no lost matches. edlin_context:is_binding/1 now agrees. The two-callback fixture still uses an extra result store and lacks a trim. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded all eight modules for the original, parent and candidate. All 18 public calls across dist_util, inet_tcp_dist and edlin_context agreed in all three runs. The fixture checks Unicode matching, addition, subtraction, integer masking, failed conversion, exact equality and left-to-right exception order.

The [parent failure](parent-focused.json) reproduces a literal before a register. [All 413 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
