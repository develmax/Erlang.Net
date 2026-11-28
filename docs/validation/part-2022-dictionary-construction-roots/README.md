# Part 2022 — Reserve heap before dictionary-backed construction

The pinned OTP code generator treats non-collecting BIFs as neutral when placing heap reservations. An infallible atom-key lookup keeps its result reachable through the process dictionary until it writes X0. The shared pass reserves before the lookup with zero X roots, preserves stack clears before collection and can fuse an adjacent owned frame allocation. Register keys, failure edges, extra roots and intervening lines keep their original scheduling.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 8 | 3 | 5 | 0 | 0 |
| Candidate | 8 | 3 | 5 | 0 | 0 |

The baseline combines seven observations compiled without a result cache in 9.533 seconds of comparison with the earlier exact scanner check. The final candidate compares all eight files in 6.335 seconds with two workers and no compiled-result cache. Five output hashes changed. No whole-file matches were gained or lost. [Scope](final-modules.txt) · [baseline](baseline.json) · [additional baseline](baseline-extra.json) · [result](retake.json) · [timings](retake.json.timings.json) · [image hashes](byte-delta.json) · [identities](identity.json).

- The normalized instructions change in 27 functions across the five differing images. The initial candidate widened the DETS backup frame from four slots to five. The same lifetime proof now enables call-result handoff in an owned combined frame. The final comparison retains the original frame width and swap. No measured frame-width gap widened and no measured function gained or lost normalized equality. [Initial delta](normalized.terms) · [initial DETS instructions](dets-backup.after.terms) · [pinned instructions](dets-backup.ref.terms) · [final delta](normalized-retake-ready.terms).
- Pinned ERTS prepares all five changed files for loading. The actual generated ETS, DETS and Mnesia adapters match the reference on opening storage, missing reads, writes, reads, synchronization, reopening and deletion. [Loader](loader-retake-ready.terms) · [probe](native.eval) · [reference](native-reference.terms) · [generated](native-retake.terms).
- Seven focused managed cases passed, including heap barriers and a live-slot rejection with an owned combined frame. The SDK layout check passed. [Focused cases](retake-focused.json) · [style](layout-retake-complete.log) · [source bindings](source-refresh.json).
- The separate Part 2018 whole-project run exposed a checked-pair regression already present on the Part 2021 base of this package. The test also fails on this candidate and passes on the merged PR 143 compiler. [Failure](checked-pair-regression.log) · [merged baseline](checked-pair-main.log).

This comparison covers eight of the 1,366 installed files. Canonical readiness and complete release acceptance remain open.
