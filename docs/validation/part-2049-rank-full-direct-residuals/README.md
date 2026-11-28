# Part 2049 — Rank the current Windows OTP 29.1.1 residuals

The [full uncached direct run](../part-2047-full-direct-windows-diagnostic/README.md) has 541 Equal and 825 Different, with zero Unsupported, SourceRejected and other statuses. On the saved differing files, every disassembly is readable and each file has at least one opcode sequence difference. Ranking takes 511.668 seconds. It reuses content-addressed reference disassembly where available. [Exact function inventory](rank-functions.terms) · [individual diagnostic groups](rank.log) · [run identity](rank-receipt.json) · [grouped counts](group-rank.terms) · [group selection](group-rank.eval).

| Priority | Diagnostic family | Affected images | Function keys | First OTP passes to inspect |
| ---: | --- | ---: | ---: | --- |
| 1 | Early or late placement of ordinary and heap frames | 791 | 14,837 | beam_ssa_pre_codegen place_frames, followed by beam_ssa_codegen |
| 2 | Excess Y homes where values die or lifetimes are disjoint | 759 | 7,461 | beam_ssa_pre_codegen find_yregs, reserve_regs and linear_scan, then beam_trim |
| 3 | Argument copies, swaps and Y initialization | 701 | 4,326 | The frame placement and liveness facts above, then beam_ssa_codegen and beam_trim |
| 4 | Constructor dispatch and branch domains | 565 | 2,205 | beam_core_to_ssa pattern buckets and beam_ssa_type |
| 5 | Lifted functions and private function keys | 363 | 4,124 | v3_core, then lexical traversal in beam_core_to_ssa |

Group membership is deduplicated within a family. Families overlap. Counts rank diagnostic shapes, and each proposed shared cause still requires a source and SSA witness. The pinned pre-codegen runs place_frames before find_yregs and allocation. Start with tuple and list checks that the direct emitter schedules after allocation. Compare inet_res and tls_gen_connection with the gen_tcp_socket and socket controls, using the normalized function names in the inventory. One earlier placement correction can remove secondary excess homes and Y initialization differences. Separately, confirm the 743-image, 6,518-function excess ordinary frame group where live X already matches.

All 825 files also differ in raw Code. The 25 StrT and one Dbgi differences have distinct source and container investigations. The full direct diagnostics provide preparation evidence for all differing files. This ranking reused the same outputs and did not run additional application behavior or managed tests. [Section inventory](../part-2047-full-direct-windows-diagnostic/raw-chunks.json) · [Windows preparation](../part-2047-full-direct-windows-diagnostic/prepare.terms) · [previous worklist](../part-2018-checked-heap-roots/residual-worklist.md).
