# Part 2025 — Use owned frame lifetimes before ordinary calls

Reuse the existing call-frame trim plan inside independently allocated, straight-line arms. Frame ownership and the full release interval exclude joins and protected regions. The outgoing call layout also keeps a projected closure and its other argument in X when the frame's saved values are all dead at the call. The combined allocation roots the checked tuple, retains the original closure descriptor and leaves a zero-slot frame for the returning call.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 18 | 6 | 12 | 0 | 0 |
| Candidate | 18 | 7 | 11 | 0 | 0 |

The two baseline batches ran in 4.213 and 2.943 seconds. The single candidate batch took 5.236 seconds. All three used two workers and no compilation-result cache. Two output hashes changed. The Windows dbg_wx_break image becomes exact and no prior scoped match is lost. The independent capture matches all 4,276 bytes and has SHA-256 4A8C1C7168C69F2336E91A41657A1D34F13B5EF6FE7C27BA865DE9C9D63B44E5. The other changed file, snmpa_mib_storage_ets, remains Different. [Scope](combined-modules.txt) · [baseline](baseline.json) · [controls](controls-baseline.json) · [candidate](combined.json) · [timings](combined.json.timings.json) · [hashes](combined-byte-delta.json) · [identities](identity.json).

- Normalized disassembly restores both affected dbg_wx_break functions and changes close/1 in the storage adapter. Pinned ERTS loads the separately captured exact debugger file and matches the reference module identifier and exports. The private GUI branch is exercised by a synthetic closure driver. The generated ETS adapter loads and matches opening, missing reads, writes, reopening and deletion. [Instructions](normalized.terms) · [debugger capture hashes](debugger-hashes.json) · [debugger load](debugger-load-candidate.terms) · [ETS observation](ets-candidate.terms).
- The freshly built synthetic binaries match six native observations, including callback arguments and order, a normal exit, a list type error and retained stack data. Five managed cases pass. The permanent fixtures preserve a later Y read and reject a join. [Synthetic source](beam_independent_call_frame.erl) · [probe](synthetic.eval) · [native observations](synthetic-candidate.terms) · [focused cases](combined-focused.json) · [style](layout-final.log).
- The first exploratory manifest selected a numeric rank column. BeamCorpus rejected those names before compiling. The corrected manifest uses installed relative paths. The final layout correction only changed whitespace after compilation. [Selection error](initial-selection-error.log) · [source bindings](source-refresh.json).

The previously exact dbg_wx_settings image was already Different at baseline and retains the same hash. The fresh comparison isolates three missing case error line instructions for the next package. Complete corpus acceptance remains pending.
