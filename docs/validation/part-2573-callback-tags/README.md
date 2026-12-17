# Part 2573 — Use the function guard on a successful call path

Base cbe512cd667df07fa23284e6d8a2defd38726210. Compiler SHA-256 a55433728723668f86014a11a0c1cb5c88d67b8b539b0f5cbeb6bc4f1d2234bb. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Trace the callee register through copies and permutations to a successful function guard. Emit a safe typed call only with exact arity evidence. A function without a matching arity still needs the runtime arity check. Stop at labels, overwritten inputs and unsupported operations. Reused the existing C# typed operand table, decoder and callback writer after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call and beam_ssa_codegen:fun_call_tag. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 112.113 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 105.05 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 13.037 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2572 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 601 to 602 of 1924 functions, with no lost matches. 1 additional normalized function matched across 1 module. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 139 missing function keys before and 139 after. Generated-only keys changed from 10 to 10. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks zero and one argument calls, safe and unsafe guards, independent values, a wrong arity, a bad function value and mapped calls.

The [original loader failure](loader-failure/parent-focused.log) occurred before the guarded call assertion. The default .NET BeamModule.Prepare path lacks the external function factory for ETF export literals. The Windows ERTS fixture retains both external funs. The permanent instruction check calls equivalent local wrappers so the loader reaches the safe, unsafe and unrelated-register assertions. The .NET loader limitation remains open.

The [first candidate run](focused-0.log) passed 250 of 251 checks. The test subtracted one from a decoded atom index even though the host atom table includes the reserved slot. After correcting the lookup, reran the parent case and [only the affected case](focused-retry.log) on the candidate, keeping the successful cases from the first run.

The [parent failure](parent-focused.json) reproduces an untyped call after a successful function guard. [All 253 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

The initial style check required a blank line before a local function in the test. Applied that whitespace change after the tests. Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
