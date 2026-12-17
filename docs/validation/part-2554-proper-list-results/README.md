# Part 2554 — Carry successful list results through head guards

Base f03e08b55708ed5937cfef350db64acbeb25c732. Compiler SHA-256 6dd2a7837fa9418dbbb4b83fef18b798655d62e3734011d8d72aedc5096cbce2. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Carry the list type from a successful list producer through a list split and tuple tests that read only the head. Consult existing private argument and return facts. Require the matching import and arity. Keep the annotation on the tested operand during register reuse. Compare physical registers independently of their type. Do not assume that reverse/2 terminates in nil. Reused the existing C# private entry facts and list result analysis after reading Apache-2.0 OTP beam_call_types:types/3 and beam_ssa_type. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 33.104 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 40.728 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.863 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2553 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 415 to 418 of 1162 functions, with no lost matches. Three functions gained in edoc_layout and reltool_target. No whole file gains or losses. The .NET literal reader rejects the external fun in the original fixture. That separate loading defect remains open. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight modules loaded and returned their identities on three builds under Windows ERTS. The fixture exercises singleton, wrong tag, empty, filtered, improper tail and throwing input on the installed and generated paths.

The [parent failure](repro-focused.json) reproduces missing list annotations with an anonymous predicate. [All 332 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. The [first OTP run](initial-fixture.log) established function_clause on improper input. The managed reader [rejected the external fun](parent-focused.log) before the regression could inspect instructions. The first isolated rebuild lacked the runtime dependency (MSB4018). Supplying the same runtime files restored compilation. The permanent test uses the equivalent anonymous predicate while the original external fun remains in the ERTS comparison.

The [first candidate](first-attempt/focused-0.json) passed 329/330. Typed operands blocked physical tail register reuse in VerifyListSplit. CheckedListTailCallInput now preserves the annotation and keeps all heap and retry checks. The original regression remains unchanged.

The SDK formatter added one blank line before the local test helper after execution. The remaining fixture difference is a shared return in filtered/1. Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
