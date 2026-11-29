# Part 2028 — Partition terminal local-call results by constructor type

OTP groups disjoint tuple and atom constructors before dispatch. The existing source planner now applies the same rule to ordinary local selector calls. A terminal case at the source clause boundary supplies the terminal context when the surrounding emitter returns the result. Arity groups retain source precedence within each group. An unknown atom and a tuple of unhandled arity still reach the original failure.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 68 | 54 | 14 | 0 | 0 |
| Candidate | 68 | 54 | 14 | 0 | 0 |

The candidate comparison recompiles the explicit 68-file scope in 27.130 seconds with one worker and no compilation-result cache. Only user_sup.beam changes and it remains Different. The initial one-file pilot was unchanged. The final source-boundary condition emits the arity partition in init/1. It retains the existing frame-width gap and the remaining literal-result and projection differences. No equality is gained or lost. [Scope](final-modules.txt) · [baseline](baseline.json) · [initial pilot](pilot.json) · [candidate](final.json) · [hashes](byte-delta.json) · [instructions](user_sup.init.terms).

- Pinned ERTS loads the generated user_sup image and agrees on the no-user path and a controlled callback using the process already registered as user inside the isolated node. A separate source fixture matches eight native observations across both tuple arities, the atom arm, a first function clause, and both rejection cases with source lines. [User probe](user-sup.eval) · [generated observation](user-sup-candidate.terms) · [fixture](beam_mixed_constructor_case.erl) · [synthetic observation](native-candidate.terms).
- The earlier test helper searched for an external call in the new local-call fixture. It now asserts the exact local opcode and the same failure targets. The final fixture passes on the candidate and fails on the previous compiler. Four related checks passed in the same production build. [Initial fixture error](focused.log) · [unfixed compiler](base-regression.log) · [final fixture](final-focus.json) · [related results](terminal-focused.json) · [layout](layout-final.log) · [source binding](source-refresh.json).

The complete uncached Windows corpus acceptance remains open.
