# Part 2032 — Type tuple tags by arity and retain owned identity returns

The existing local return proof now distinguishes tuples of the selected arity with known atom tags. It passes the proven type to each shared tuple-dispatch emitter and retains an untyped compare when a selected tuple can have a non-atom tag. The late label planner places a uniquely reached identity return with its inner tuple arm. The short case exit keeps its source position and stays at the end. A shared return label is rejected by the relocation proof.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 70 | 54 | 16 | 0 | 0 |
| Candidate | 70 | 54 | 16 | 0 | 0 |

The uncached one-worker run takes 11.598 seconds. Only user_sup.beam changes. Its Type payload is now byte-identical. The complete init/1 disassembly matches, including physical labels and source locations. The image remains Different with no new or lost whole-file match. The residual instruction differences include check_flags/3, start_relay/1 and wait_for_user_p/1. [Identity](identity.json) · [scope](modules.txt) · [parent](baseline.json) · [candidate](revised.json) · [timing](revised.json.timings.json) · [raw hashes](changed-hashes.json) · [shared init disassembly](common-init.terms).

Six focused tests pass. The first new tag assertion revealed that the simple register tuple-arm emitter had not received the proven type. The rerun covers that emitter, a tuple with a non-atom first field and an identity label reached from two edges. The immediately preceding compiler still fails the new tag assertion. Pinned ERTS loads the generated user_sup image and agrees on two release observations. An independent synthetic probe also matches five observations, including both rejection values. [Initial failure](initial-focused.log) · [parent failure](focused-baseline.log) · [focused checks](focused.json) · [release probe](user-sup.eval) · [release output](user-sup-candidate.terms) · [synthetic output](native-revised.terms).

The Windows project regression and the complete Windows release comparison have separate scopes. The latter remains open.
