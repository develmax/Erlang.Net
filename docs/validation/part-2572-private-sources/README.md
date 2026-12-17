# Part 2572 — Pass proper list facts through aliases and private calls

Base e63fd418facdb23d5fbf29bfe01c79b3d0e45fdd. Compiler SHA-256 76d8418b549aa30d6e8283fbdbb9f173fcf8e544624b12873a5a1709d30323fb. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Run the existing argument and result analysis over the original definitions before lifting. Require proof on all incoming calls of an unexported parameter or a successful binding of the entire list. Keep exported inputs, escaped targets and mixed return paths conservative. Reused the existing C# entry fact fixed point, dominance walk and mapper builder after reading Apache-2.0 OTP beam_ssa_type:infer_type for is_nonempty_list and beam_ssa_type:simplify. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 44.549 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 56.735 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.175 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2571 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 252 to 255 of 961 functions, with no lost matches. 3 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 123 missing function keys before and 123 after. Generated-only keys changed from 90 to 90. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks private and public list consumers, a direct alias, a chained pattern and an improper tail.

The [first attempt](initial/focused-0.log) passed 415/416 cases. A dedicated tag projection bypassed the general comprehension plan. The [first retry](retry/focused-0.json) still missed the proof after lifting. Compute it over the original definitions before the caller is rewritten and apply it at the associated projection entry. The [projection retry](projection/focused-0.log) reached the older mapped product check. A one-arm identity exit had displaced the product planner. Accept that exit independently of the tuple element proof. The corrected [output](mapped-b/package/mapped_probe.gen) matches the labels/1 mapper after path normalization. The open unchecked/1 mapper retains its tuple check but still has other differences. The comparison probe first tried to load native Zlib and Windows variadic DLLs as managed assemblies, then used isolated compiler loads. A diagnostic poll launched before the compiler log existed was repeated after the file appeared.

The [parent failure](parent-focused.json) reproduces unnecessary generator checks after binding and forwarding. [All 418 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [26 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
