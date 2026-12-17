# Compiler triage at Part 2588

The fixed local cohort contains 65 releases. It deliberately includes 41 known equal controls and 24 different images. No full run has been made on this compiler. Counts below are overlapping sets of files, assigned by the first normalized difference **per function**, including generated helpers. The [observations](first-events.json) contain module, function, zero-based listing offset, bucket, expected and generated opcode, and allocation sizes where present. A file may contribute many functions. The diagnostic buckets are symptoms, not causal proofs.

| First divergence | Fresh files / functions | Only observed bucket | Confirmed sole blocker | Historical files / functions |
| --- | ---: | ---: | ---: | ---: |
| Larger frame at the same allocation opcode | 20 / 216 | 0 | 0 proven | 499 / 6545 |
| Same predicate and inputs, different normalized failure target | 18 / 199 | 1 | 0 proven | 482 / 3798 indicative |
| Generated allocation before a different operation | 17 / 333 | 0 | 0 proven | 495 / 8441 |

The last column rescans [Part 2507 first differences](../part-2509-guard-chains/census/differences.tsv), compiler input ee3576549418ed4b8878b6d000e0036611b486c0, excluding snmpa_conf which matched later. It covers 509 older differing files. Historical target comparisons use truncated display terms, unlike the current complete normalized listings, so that row is indicative only. The old crash in json and the rejection of merl_transform are outside this ranking. The 509 and 24 samples overlap and must never be added. The current rank uses only the 24. Unclassified first differences cover 21 files without identifying a single shared cause. Comparing only the earliest divergence cannot establish how many files a fix will close. Both functions in megaco_erl_dist_encoder_mc start with a different predicate target, yet their generated code also reserves a 21-slot frame before extracting tuple tags. No single-cause whole-file forecast follows.

## Source and dependency order

1. **Spill decisions and frame width.** OTP beam_ssa_pre_codegen find_yregs, live_intervals, reserve_regs, linear_scan and frame_size use definition identity, call clobbers and live ranges. The direct C# compiler now has interval allocation, branch flow, result promotion, call kills and projection claims. The late allocator still needs an existing single frame and reused slot, with separate handling for handlers, receives, trim epochs and loops. Terminal projection and some copied result choices still depend on provisional registers. First check saved arguments that never cross a clobber.
2. **Failure continuations.** Pattern partitioning starts in the Core to SSA path, followed by beam_ssa_dead, beam_ssa_opt and beam_jump share/move. The C# matrix and shared match prefixes already reuse tests and projections. MoveColdExactMatchFailures and the boolean failure path still match restricted layouts. Label numbers also move when earlier blocks are inserted. Inspect the reached blocks and line metadata before deduplicating.
3. **Frame position.** OTP beam_ssa_pre_codegen place_frames/need_frame uses dominators, tail contexts and failure paths before allocating Y registers. C# has guarded entries, protected regions and disjoint-frame ownership. Tagged choices, list retries and handler entries retain separate eligibility checks. A premature allocation can make a guard input look like a spill. Establish reachability and preservation on both exits before releasing a home.

All source references are to OTP-29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. No release data is a production code input.
