# Part 2589 — Overlapping diagnostic groups

[Part 2588](../part-2588-projections/triage.md) established the priority on compiler 4e8aaf93e5454242fc3039dd4b5d3580af98d466. The current [compiler and source hashes](inputs.json) use identical [paths](combined.txt) and [OTP hashes](images.json). For each divergent function the [observations](first-events.json) give the first difference in its normalized listing. This includes generated helpers. Differing files can be counted in several groups.

| First symptom | Parent files / functions | Candidate files / functions | Functions leaving / entering group | Files showing only this group | Files blocked solely by this cause |
| --- | ---: | ---: | ---: | ---: | ---: |
| Wider frame at the same allocation opcode | 20 / 216 | 20 / 211 | 5 / 0 | 0 | unknown |
| Equivalent guard inputs, different failure label | 18 / 199 | 18 / 199 | 0 / 0 | 1 | unknown |
| Allocation before a different operation | 17 / 333 | 17 / 333 | 0 / 0 | 0 | unknown |

These are hypotheses about common causes. Earlier changes can expose a later first difference. Only byte equality establishes a gain. No exclusive blocker was proven. The label-only group can include simple renumbering. A single observed group can hide later differences, including a 21-slot allocation in megaco_erl_dist_encoder_mc. The historical population in Part 2507 used different compiler inputs and its counts are kept separate.

## Inspect the destinations

The [failure-edge comparison](edge-prefixes.json) lists module, function, first difference offset, classification and the two instruction counts. We follow the first failure operand to its local label, retain source lines and register operands, and mask nonzero destination numbers. The prefix ends at the next label, control reference or exit. Matching prefixes occur in 130 functions in 15 files. Divergent prefixes occur in 69 functions in 11 files. Unresolved prefixes account for 0 functions in 0 files. These prefixes do not prove whole-block or successor equivalence. For early frames the expected instruction is a test in 177 functions across 16 files.

## Functions newly matching the allocation widths

The arrays give frame sizes in instruction order. These are narrower checks than full instruction lists.

- asn1ct_check check_sequence/3 from [4] to [3]
- erl_lint check_multi_field_init/4 from [3] to [2]
- erl_lint define_function/4 from [6] to [5]
- erl_lint format_fa/1 from [3] to [2]
- erl_lint includes_qlc_hrl/2 from [2] to [1]
- erl_lint keyword_warning/3 from [4] to [3]

## Order of work and implementation boundary

1. **Spills and width.** OTP beam_ssa_pre_codegen find_yregs_is (line 2028) propagates killed definitions. live_intervals, reserve_regs and frame_size assign homes. beam_ssa_codegen prefer_xregs (line 488) reuses available X copies. C# already tracked definitions, join identities, projection claims and call kills. This change removes the reused-slot entry requirement for promotions and the construction-only or projection-only consumer requirement on saved results. The writer can retain a zero-slot continuation. Entry arguments, nonzero result registers, loop-carried values, handlers and trim epochs need further work. The [probe](logical-after.log) still materializes booleans where [OTP](guard_logic.log) branches directly.
2. **Failure continuations.** Core-to-SSA partitioning, beam_ssa_dead, beam_ssa_opt and beam_jump determine the reached tests and shared exits. C# already shares match prefixes and projections. MoveColdExactMatchFailures and boolean rewrites still depend on local layouts. Compare reached blocks, line information and phi inputs before deciding to share them.
3. **Allocation placement.** OTP beam_ssa_pre_codegen place_frames (line 1433) computes dominance and need_frame before assigning spills. C# handles guarded entries, protected regions and disjoint ownership. Tagged choices, list retries and handler entries still have separate restrictions. Earlier allocation can introduce extra spills, so check this first for functions in which opcode order differs.

The isolated merl_transform ERL003 investigation belongs to provider bootstrapping. OTP builds a temporary provider with MERL_NO_TRANSFORM and then compiles the release with that provider visible. This package changes no provider selection, and does not count it as a fix.
