# Part 2020 — Reuse source projection frames for exhaustive terminal cases

The source compiler now lowers a two-way terminal case on an incoming variable through the existing projected entry frame planner when the first arm is an unguarded tuple or cons pattern and the second is an unguarded wildcard. The synthetic alias preserves the original selector for the successful body. The existing planner proves distinct bindings, ordered pattern rejection, frame ownership and cross-call liveness. Repeated bound fields or unsupported arms continue through the generic case emitter. This follows the pinned OTP beam_core_to_ssa constructor dispatch and beam_ssa_pre_codegen frame placement rules.

The complete disassembled choose/2 function now matches the pinned compiler, including source lines, labels, frame saves and checked tuple field read. The earlier C# version reads the field back from Y. This is a function diagnostic. The entire synthetic module differs. The five matching native observations include the selected arm, a wrong tag, a wrong arity, and both outcomes of the repeated-variable match control. [Original instructions](reference.terms) · [prior instructions](main.terms) · [projected instructions](prototype.terms) · [native observations](native-prototype.terms).

| Whole-file comparison | Selected images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Part 2019 baseline | 55 | 17 | 38 | 0 | 0 |
| Part 2020 candidate | 55 | 17 | 38 | 0 | 0 |

The baseline reuses three eligible files from the measured Part 2019 scope and compiles the other 52 without a compile cache in 252.528 seconds. The candidate compiles all 55 without a compile cache in 256.843 seconds. All output SHA-256 values are stable. There are no new or lost byte matches. The selection uses explicit source candidates and exact controls. [Scope](modules.txt) · [baseline additions](baseline-missing.json) · [candidate](final.json) · [per-file delta](byte-delta.json).

Six selected managed cases passed, including the new physical projection regression in the existing terminal-case fixture. The first prototype build exposed the Pattern type and emitter method name collision. Qualifying the new references with the existing Erlang pattern type fixed the build. The SDK style check and source-binding refresh passed. [Initial build error](prototype-build.log) · [build](final-build.log) · [selected tests](focused.json) · [source bindings](source-refresh.json) · [identity](identity.json).

The whole-project validator and the uncached acceptance across all 1,366 installed BEAM files are separate gates.
