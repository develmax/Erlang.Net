# Part 2046 — Verify six source-pass release controls

The C# host and pinned 98-module provider compile six profiled Erlang sources with one worker and no compilation result cache. Setup takes 15.008 seconds and comparison takes 248.766 seconds.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected | CompilerError |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Part 2041 direct emitter | 6 | 5 | 1 | 0 | 0 | 0 |
| Part 2044 host with pinned rand provider | 6 | 6 | 0 | 0 | 0 | 0 |

The 18,656-byte ssh_fsm_userauth_client image gains whole-file equality. The five other files retain it. All six prepare and load in Windows ERTS and their executed module_info/1 exports agree. The ex_frame_utils event reproduces 42 calls to seven wx support functions. Equality covers the whole Code chunk. There was no separate opcode ranking or broader runtime suite in this scope. [Scope](modules.txt) · [comparison](source-controls.json) · [timings](source-controls.json.timings.json) · [image hashes](identity.json) · [native loads](native-load.terms) · [wx event](ex-frame-native.terms).

The independent beam_utils retake with the clean provider was stopped after 627.788 seconds with 9,273,253,888 private bytes and no image. A separate instrumented attempt returned OperationCanceledException. The prior missing ETS and rand calls remain recorded in Part 2044. The host binary is unchanged in this documentation checkpoint. [Stopped run](inline-rand-stopped.json) · [isolated error](inline-bounded-error.json) · [earlier errors](../part-2044-inline-ets-provider/README.md).
