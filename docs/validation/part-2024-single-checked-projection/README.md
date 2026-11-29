# Part 2024 — Delay one checked field when the tuple already needs a frame home

The pinned beam_ssa_opt sink pass admits one field when the tuple still needs a stack home after the destination block, or when the intervening calls meet its erlang-module recursion heuristic. The shared linear terminal planner now applies these conditions to one checked field with all uses in one call region. It retains the previous multi-field plan, dominance of the original tuple check and the original call order. The permanent fixture checks the retained carrier, the erlang-only path and an independently needed field spanning multiple calls.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 40 | 3 | 37 | 0 | 0 |
| Candidate | 40 | 3 | 37 | 0 | 0 |

The sample covers the 37-file archived projection cohort and three exact controls. Both sides compile without cached compilation results using two workers. Comparison times are 132.691 and 163.474 seconds. Every selected output hash is unchanged, with zero new and lost whole-file matches. [Scope](modules.txt) · [baseline](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [image hashes](byte-delta.json) · [identities](identity.json).

- In the independent synthetic module, retained/1 uses one Y slot instead of two and extracts the field after the first call, as in OTP. The erlang-only path also matches the pinned instruction layout after line normalization. The conservative local-call example has an existing difference from OTP and is unchanged by this source planner. [Fixture](beam_single_deferred_field.erl) · [prior instructions](synthetic-baseline.terms) · [pinned instructions](synthetic-reference.terms) · [generated instructions](synthetic-candidate.terms).
- Pinned ERTS loads the freshly built synthetic BEAMs and matches 12 return values and process-dictionary observations, including pattern rejection on both atom and tuple inputs. [Probe](native.eval) · [reference](native-reference.terms) · [generated](native-candidate.terms).
- Five focused managed cases and the SDK layout check pass. The previous compiler fails the new permanent instruction assertion. [Prior failure](focused-baseline.log) · [focused cases](focused.json) · [style](layout.log) · [source bindings](source-refresh.json).

The connected whole-project run covers Part 2023. The complete release comparison remains open.
