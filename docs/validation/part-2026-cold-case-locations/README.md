# Part 2026 — Preserve cold case locations through physical label relocation

OTP attaches the case expression's source annotation to a synthetic case-clause exception. The existing compiler tracks that source location by label. The cold Boolean layout pass now composes its physical label permutation with the shared label map. Before final assembly, a uniquely annotated cold select failure can recover its location. The pass respects the current physical line and leaves an unannotated downstream failure alone when its inherited location could change.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 18 | 7 | 11 | 0 | 0 |
| First candidate | 18 | 7 | 11 | 0 | 0 |
| Final candidate | 18 | 8 | 10 | 0 | 0 |

The first candidate restores one of the three omitted locations in dbg_wx_settings. The final candidate restores the other two after composing the label map. Its whole-file comparison takes 4.491 seconds with two workers and no compilation-result cache. The separately captured Windows file matches all 13,088 bytes and SHA-256 278B35EDBDC5F683EAEAB2EB565C9C5EA2FA7BCE2040D038B9772B5E90AF718B. It is the only output hash that changes. There are no lost comparisons. [Scope](modules.txt) · [baseline](baseline.json) · [first candidate](candidate.json) · [final result](relocation.json) · [timings](relocation.json.timings.json) · [byte delta](byte-delta.json) · [capture](settings-hashes.json).

- Line-insensitive instructions match before and after. The restored locations are visible at the case failures on source lines 83, 87 and 98. [Baseline instructions](settings.baseline.terms) · [first candidate instructions](first-settings.terms) · [pinned instructions](settings.otp.terms).
- Pinned ERTS loads the original and generated images and executes the exported settings workflow. Five headless scenarios match with isolated directories and test-only GUI substitutes. They cover an existing directory, creating a child or parent, declining, and reporting an invalid confirmation with its line. The initial driver had an Erlang catch syntax error. The decline retake normalizes the returned Windows path and confirms the working-directory fallback. [Driver](settings-native.eval) · [initial error](settings-reference-existing.stderr.log) · [reference observation](settings-reference.terms) · [generated observations](settings-candidate.terms) · [decline retake](declined-candidate.terms).
- Four focused cases pass. The permanent fixture covers explicit and inherited failure locations, a downstream operation that needs its inherited line, and metadata lookup after a label permutation. The last test build passed before an SDK layout-only edit. [Focused cases](relocation-focused.json) · [final fixture retake](line-relocation-regression.json) · [style](layout-final.log) · [identity](identity.json) · [source bindings](source-refresh.json).

Complete Windows release acceptance and canonical readiness are separate.
