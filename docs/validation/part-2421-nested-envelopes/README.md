# Part 2421 — Share nested event tests before allocating effect frames

Base 455f918d6a81dc813efa3aea4277306320e445b4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 dbacd195fe0049c6b0a477842ca359a5b3b75fdb3ec013b4e1b913fcc81a1933. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 16.884 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.663 |
| [Focused controls](controls/byte-check.json) | 14 | 0 | 0 | 0 | 6.55 |

59 of 62 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects send, tuple projection, trim and a local call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1615 to 1616 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). All 36 functions of ct_conn_log_h agree after normalization. The two nested generators precede their owning closure instead of following it. This changes AtU8, Code, FunT, LocT, Attr and Line.

Test common tuple columns and node guards before allocating. Keep guard failure distinct from remote delivery. Group tagged tuples by arity, use separate frames on the selected continuations and preserve the source order of effects and sends.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 35/35 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated nine slots before inspecting the first tuple and repeated tests on retries. The first preview used an existing nested type name, fixed by renaming its plan. A subsequent preview needed qualified pattern types and explicit nullability. Initial admission used the previous source path in the local pin helper and rejected EventRows. Regenerating only dependent hashes and lengths for the edited file fixed the mismatch. The admission tool required a fresh output path after the failure.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. An independent module checks generation of all effect paths, local delivery, invalid node operands, unknown payloads and exact message order. The release probe covers updates, errors, state returns and formatted IO. Remote delivery across nodes was not exercised. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
