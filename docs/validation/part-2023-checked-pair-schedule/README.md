# Part 2023 — Schedule paired fields before individual promotion

The whole-project Part 2018 run exposed a regression in the existing checked-pair layout test. The merged PR 143 compiler passes, and the Part 2022 compiler fails with the same layout error. The new contiguous X-root proof had enabled promotion of one field before the pair scheduler could assign both outgoing fields and reserve the shared heap. The existing pair scheduler now has an opportunity before individual promotion. Its original late position still handles shapes exposed by intervening passes. The existing fixture covers the jointly consumed pair and the case where a field must stay in Y.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Baseline | 24 | 3 | 21 | 0 | 0 |
| Candidate | 24 | 3 | 21 | 0 | 0 |

The union includes the 12 changed Part 2018 images, the eight Part 2022 images and six current frame or near-equality candidates. Two workers recompiled both sides without a compilation-result cache. The two comparisons took 37.350 and 38.159 seconds. Every selected output hash was unchanged, with zero new or lost matches. [Scope](pair-release-modules.txt) · [baseline](pair-baseline.json) · [candidate](pair-candidate.json) · [whole-file hashes](pair-byte-delta.json) · [identity](identity.json).

- The checked-pair regression and the Part 2018 initialized-root regression both pass. The original merged-main comparison and current pre-fix failure are retained. [Merged main](merged-main.log) · [pre-fix failure](preceding-compiler.log) · [focused retake](pair-early-focused.json) · [style](layout.log).
- Fresh synthetic BEAMs from the same Erlang fixture load and execute in pinned ERTS. The eight observations of the two normal and two mismatch paths match, including the reported fields and the failure values. The generated and pinned synthetic file identities are recorded separately. [Source](beam_nested_pair_list_probe.erl) · [probe](pair-synthetic.eval) · [generated observations](pair-synthetic-candidate.terms) · [reference observations](pair-synthetic-reference.terms).

The separate whole-project validator and final uncached release comparison remain open.

The completed Windows project regression on this exact compiler snapshot is recorded separately. [Repository gate](repository-gate/README.md).
