# Part 2039 — Match a checked string-key loop after pair alias reuse

The checked string-key loop now accepts the alias already established when Core-style alias analysis substitutes the checked call result for a reconstructed pair. It verifies that the accumulator prepends that same pair and keeps recovered names distinct from the guarded, captured and token bindings. The existing register-backed selector keeps the pair in X0 until its branch consumes it. The decoding arm alone reads the second field before the next call. The retained-pair arms use the same original value in their list construction.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 78 | 55 | 23 | 0 | 0 |
| Candidate | 78 | 56 | 22 | 0 | 0 |

The two disjoint candidate selections compile without a result cache. The single witness and the remaining 77 files take 5.278 and 87.723 seconds respectively, with one worker each. Only httpd_esi changes bytes. All 3,536 bytes match the pinned image, recovering the previously verified equality. The separate capture produces the same SHA-256. Every existing byte match is preserved. [Identity](identity.json) · [scope](modules.txt) · [parent](parent-scope.json) · [candidate](combined.json) · [delta](delta.json) · [hashes](byte-hashes.txt) · [capture](capture.json).

Four neighboring managed checks pass, and the extended checked-pair fixture passes its targeted retake. The fixture confirms the four-slot allocation, selector lifetime, accepted guard, numeric result, fallback and prior malformed pair behavior. The preceding compiler fails the new layout assertion. The initial build failed because a type name was ambiguous with the emitter method. The first fixture invocations lacked admitted external helpers. The final fixture uses explicit test support bindings. Pinned Windows ERTS loads the actual generated release image and agrees on six header inputs, including both status precedence orders, a fallback and a function-clause error. Layout formatting after the build changes whitespace. [Prior assertion](fixture-parent.log) · [fixture](fixture.json) · [neighbor checks](focused-unlisted-converter.json) · [initial build failure](initial-compiler-build.log) · [first fixture failure](focused-initial.log) · [converter failure](focused-unlisted-converter.log) · [ERTS probe](header-observe.eval) · [candidate behavior](candidate.observations.terms) · [reference behavior](reference.observations.terms).

The canonical readiness baseline remains the completed Part 2023 project regression. The remaining historical whole-file regression is ex_frame_utils. Full release acceptance remains open.
