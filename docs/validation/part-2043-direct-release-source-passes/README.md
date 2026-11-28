# Part 2043 — Compile profiled Erlang sources through managed OTP passes

The release front end now supplies its abstract forms, include provenance and explicit build options directly to the C# source-pass compiler. The same front end builds metadata for direct emission. A profile can use the source forms for code generation while omitting the abstract debug payload. The managed pass host uses the ordinary .NET runtime, with compiler input bindings isolated from ordinary guest module registration. The shared image writer calculates the final identity from the executable payloads and source-derived metadata.

Erlang.BeamCorpus accepts an explicit managed provider assembly through the pass-provider option. This uses the pass host for Erlang source with an admitted release profile. Existing assembly inputs retain their source assembly path. The validation tool can retain whole generated outputs for native loading when ERLANG_BEAM_CORPUS_SAVE_ALL is set to 1. The comparison operates on complete files after compilation.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct emitter | 78 | 57 | 21 | 0 | 0 |
| Managed source passes | 2 | 2 | 0 | 0 | 0 |

The direct comparison takes 81.360 seconds and preserves every Part 2042 output. The actual source-pass run takes 103.298 seconds after 15.054 seconds for setup with one worker. Its complete xref_scanner and httpd_esi images match the release. Both load in pinned Windows ERTS and match twelve scanner and six HTTP header outcomes. No historical C# BEAM is supplied as a code generation input. [Identity](identity.json) · [provider source manifest](provider-source-manifest.json) · [direct result](direct.json) · [direct delta](direct-delta.json) · [source comparison](source-pass.json) · [timings](source-pass.json.timings.json) · [scanner observations](xref_scanner-native.terms) · [header observations](httpd_esi-native.terms).

The regression fixture checks configured source forms, path options, metadata, disabled debug output and rejection of a mismatched source filename. All four selected managed cases pass. Layout changes following the compiler and corpus build are whitespace. The separate Part 2039 project run completed all 10,716 managed tests and recovered the 1,321-image catalog with 9 native groups. At this checkpoint the remaining package and tooling validation continues on that frozen SHA. The 1,366-file acceptance remains open. [Managed checks](focused.json) · [style](layout-verified.log).

Readiness initially rejected the reviewed CodeGeneration source hash. The change extracts metadata preparation and leaves existing source execution and apply binding logic in place. Four selected apply and binding checks passed, and the pinned original probe reproduced its whole values and stacks. Those observations support the updated source binding without changing any MFA classification. [Initial readiness error](readiness-initial.log) · [managed binding checks](source-rebind-managed.json) · [original completion](source-rebind-original-completion.json).
