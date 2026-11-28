# Part 2029 — Remove a fully transient outgoing slot from its frame owner

The existing outgoing-slot planner now checks each independent frame owner and can remove an interior slot. A value forwarded into X must survive every intervening projection, reload and register clear. The existing control-flow liveness proof can discard a dead save when the entire Y slot disappears. Frame width, initialization and all owned release instructions are remapped together. A read on a failure edge still retains its slot.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 68 | 54 | 14 | 0 | 0 |
| Candidate | 68 | 54 | 14 | 0 | 0 |

The explicit 68-file comparison takes 15.389 seconds with one worker and no compilation-result cache. Two output hashes change. The frame gap narrows by one slot in user_sup:init/1, snmpa_trap:check_all_varbinds/3 and snmpa_trap:send_trap_pdus/10. Neither file is whole-file equal yet. No comparisons are gained or lost. [Scope](modules.txt) · [baseline](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [hashes](byte-delta.json) · [normalized instructions](normalized.terms).

- Pinned ERTS loads the two generated files and matches their selected observations. The user supervisor exercises the no-user branch and an isolated callback. The trap module initializes an empty varbind list and reports its exports. [User probe](user-sup.eval) · [generated user results](user-sup-candidate.terms) · [trap probe](trap.eval) · [generated trap results](trap-candidate.terms).
- Six scoped tests pass. The added fixture covers independent owners, an interior transient Y slot, a dead initial save, and a failure-edge read that must keep its slot. The preceding compiler fails the new case. [Focused cases](focused.json) · [prior failure](focused-baseline.log) · [style](layout-final.log) · [identity](identity.json) · [source bindings](source-refresh.json).

The full Windows corpus gate remains open.
