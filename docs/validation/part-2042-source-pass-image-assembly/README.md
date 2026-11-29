# Part 2042 — Share BEAM image assembly between compiler paths

The direct emitter now passes its significant chunks and release metadata to the common container writer. The writer calculates default version identity from those chunks, resets and assigns the old closure identity, and writes the existing chunk order. It preserves an explicit version attribute. Both the direct emitter and the source-pass experiment call this production writer.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct emitter on Part 2041 | 78 | 57 | 21 | 0 | 0 |
| Direct emitter with shared writer | 78 | 57 | 21 | 0 | 0 |
| Source-pass experiment | 2 | 2 | 0 | 0 | 0 |

The direct emitter preserves every complete output in the uncached sample. The run takes 71.063 seconds with one worker. Six selected compiler cases pass, including closure capture, order, identity and the preceding frame controls. The first selection attempt used an invalid test name. [Scope](direct-modules.txt) · [direct comparison](direct.json) · [identity comparison](direct-delta.json) · [managed checks](focused.json) · [initial selection error](focused-selection-initial.log).

The experiment registers C# module definitions generated from the pinned OTP compiler and support sources, then executes those definitions in an isolated ordinary .NET runtime. It takes abstract forms and configured metadata from the earlier independent C# compilation of the release inputs. The shared writer combines source-derived metadata with the generated executable sections and recomputes the version identity. The reference files enter only the comparison. The complete 6,324-byte xref_scanner and 3,536-byte httpd_esi images match. Windows ERTS loads both generated images and reproduces twelve scanner results and six header results. This is an experimental source-pass scope. The direct corpus count remains 57 Equal on its 78 inputs. [Identities](identity.json) · [xref_scanner chunks](xref_scanner-opaque.tsv) · [httpd_esi chunks](httpd_esi-opaque.tsv) · [scanner observations](xref_scanner-opaque-native.terms) · [header observations](httpd_esi-opaque-native.terms) · [host](opaque-host.cs.txt) · [composition probe](compose.cs.txt).

The first compiler-host experiments reached the assembler after a 12-minute timeout in the ordinary source execution path. An isolated diagnostic runtime then exposed a missing file:get_cwd/0 service. The actual witness outputs use the normal runtime and explicit build-time source bindings. The first broader run exposed a missing erl_eval:partial_eval/1 dependency on beam_utils; its retake is separate from the two completed images. [Pass trace](opaque-source-stages.log) · [initial file service error](initial-file-bridge-error.log) · [beam_utils error](beam-utils-initial-error.log).

The next integration step feeds preprocessed forms and configured metadata directly to the pass host. Canonical readiness uses the completed Part 2023 regression. Full release acceptance remains open.
