# Part 2062 — Verify frame-placement witnesses across 24 applications

The scope takes one previously unmeasured source per application from the 791-image direct frame-placement family. The selection uses small pinned inputs and records the exact affected function count for each selected module. It excludes all earlier archived matches and the independent in-flight selection. The 104-definition source provider ran with two workers. It took 11.904 seconds of setup and 3,224.190 seconds of uncached comparison.

| Equal | Different | Unsupported | SourceRejected | CompilerError |
| ---: | ---: | ---: | ---: | ---: |
| 24 | 0 | 0 | 0 | 0 |

Every image is a new whole-file match relative to the frozen direct baseline and the prior source witnesses. The scoped archive now contains 140 distinct formerly differing images with source-pass matches. The complete Code sections agree for these 24 files. The known full-run denominator and the active full acceptance remain separate. [Manifest](modules.txt) · [selection data](selection.json) · [raw comparison](candidate.json) · [timing](candidate.json.timings.json) · [run identity](start.json).

Windows ERTS prepares and loads all 24 candidate images and confirms their exports. It also reproduces the pinned beam_clean exclusion of the dead function while retaining the called helper. Both XPath token sequences and the unterminated-literal error agree. [Admission and hashes](native-results.jsonl) · [beam_clean output](beam_clean-candidate.terms) · [XPath output](xmerl_xpath_scan-candidate.terms).

The earlier direct isolation and function map remain diagnostic evidence for frame placement, stack homes and initialization. This part changes no compiler or runtime API and adds no dependency. The full project regression continues separately from the 1,366-image uncached comparison. [Scoped delta](identity.json) · [remaining worklist](../part-2061-source-form-admission-and-residual-map/README.md).
