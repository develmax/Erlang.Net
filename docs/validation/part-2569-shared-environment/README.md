# Part 2569 — Pass captured inputs to repeated local calls

Base c241194eea0b9264cf2b398961463824496a2eee. Compiler SHA-256 6c70a30bf414a5f67181ef484c6c62ec9c56100d081a802567be08118f1527f1. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Pass free variables in the capture collector order after explicit arguments when all uses are exact repeated calls. Reject partial match exits, escaping values, shadowing, conflicting arities and uses in a nested scope. Retain siblings in the original clause order. Reused the existing C# binding collector, closure capture analysis and expression rewriter after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call, v3_core:safe_list and beam_ssa_pre_codegen:reserve_yregs. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 107.574 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 107.169 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.643 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2568 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 441 to 446 of 1334 functions, with no lost matches. 5 more normalized functions matched across 2 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 112 missing function keys before and 112 after. Generated-only keys changed from 11 to 11. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks a shared input, a value computed before construction, a captured callback, escape, badarity and two saves across a non-tail call.

The [first attempt](initial/delta.json) lost the previously matching generated helper for add_break/3. The emitter treated capture parameters as ordinary source parameters and reversed the two Y saves. The [second attempt](retry/focused-0.log) kept the metadata in the emitter but still failed the new regression (223/224). SharedReturns builds a separate entry map for PlanSavedEntrySlotOrder. Preserve the formal arity there across label changes. The final pass used the same test binary with the corrected compiler. The fixture now checks both saves in a two-argument callback carrying a third input.

The [parent failure](parent-focused.json) reproduces unnecessary indirect calls. [All 226 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
