# Part 2035 — Preserve live list-construction roots and canonical tail restores

The shared owned-frame planner can remove a stack slot whose saved value only supplies the head of a list after an immediate heap check. The preceding register read proves that the root is initialized. The check may extend its contiguous live prefix by one. The frame owner is remapped together with all releases, including a sibling arm with a timeout. The planner rejects a slot still read on that sibling and rejects a gap in the X prefix. Independent Y-to-X restores after a tuple construction follow the descending destination order of OTP argument setup.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 70 | 54 | 16 | 0 | 0 |
| Candidate | 70 | 54 | 16 | 0 | 0 |

The explicit uncached sample takes 20.994 seconds with one worker. Two output hashes change, user_sup and snmpa_trap. The normalized start_relay/1 body now matches OTP and its allocation loses the extra slot. No whole-file match is gained or lost. [Identity](identity.json) · [scope](modules.txt) · [parent](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [hashes](delta.json) · [normalized comparison](normalized.terms).

Seven selected managed cases pass. The preceding compiler fails both new layout assertions. Pinned ERTS loads the two changed release modules. The user supervisor spawns its relay and forwards a message to an isolated receiver. A temporary RPC substitute supplies the receiver in both native runs. The SNMP module returns the expected result for an empty varbind list. Three synthetic observations agree on grouped cons branches and independent tail restores. [Focused checks](focused.json) · [prior failures](focused-baseline.log) · [relay probe](relay.eval) · [RPC substitute](rpc.erl) · [relay output](relay-candidate.terms) · [SNMP output](trap-candidate.terms) · [synthetic output](private-candidate.observations.terms).

Two known user supervisor bodies still differ in the placement and reuse of Y slots. The full release gate remains open.
