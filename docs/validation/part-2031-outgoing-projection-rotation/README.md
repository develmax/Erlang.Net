# Part 2031 — Rotate checked tuple projections into call registers

After ordinary transient-slot forwarding, revisit the same frame owner for a complete run of ordered tuple projections into outgoing arguments. Keep X0 as the checked tuple until its last field is read. Allocate fields in consecutive X registers and use the existing OTP-order parallel-copy cycle to put them in their call positions. An intervening write to the carrier or a remaining read of the stack home prevents this rewrite.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent selection | 70 | 54 | 16 | 0 | 0 |
| Candidate | 70 | 54 | 16 | 0 | 0 |

The one-worker uncached comparison took 14.221 seconds. The parent row combines the recorded 68-file Part 2030 run with two unchanged historical controls. Only user_sup.beam changes. The frame of init/1 drops from one Y slot to zero, and OTP's three projections and two swaps match. The function still differs in tag-test typing and block placement. The whole file remains different and no whole-file matches were gained or lost. [Inputs](identity.json) · [scope](modules.txt) · [candidate](revised.json) · [timings](revised.json.timings.json) · [raw hashes](changed-hashes.json) · [normalized bodies](normalized.terms) · [reference instructions](init-reference.terms) · [generated instructions](init-revised.terms).

Six selected managed tests pass. The permanent rotation fixture fails with the parent compiler. An initial broader deferral selected the higher stack slot before ordinary forwarding, which changed the existing independent-frame fixture. The final rewrite keeps ordinary forwarding first and applies rotation only to a complete projection group. The existing fixture now explicitly keeps its retained slot live on the failure edge. Pinned ERTS loads the changed user_sup image and agrees on the no-user and controlled callback observations. [Tests](focused.json) · [parent failure](focused-baseline.log) · [initial failure](initial-focused.log) · [native check](user-sup.eval) · [native output](user-sup-candidate.terms).

The archived Part 1990 compiler independently regenerates both historical control files byte for byte. Current opcode ranking isolates handle_headers/4 and new_win/1. The first discrepancy has two extra Y slots across a checked selector and list decision. The second changes trim placement after outgoing X1 setup. The two controls remain Different on the current compiler. [Historical replay](historical-controls/losses-1990-replay.json) · [historical opcode comparison](historical-controls/combined.rank.terms) · [candidate opcode ranking](revised.rank.terms).

Full release acceptance remains open.
