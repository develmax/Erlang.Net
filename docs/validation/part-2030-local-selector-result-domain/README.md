# Part 2030 — Prove the atom arm of a closed local selector result

The mixed constructor dispatcher follows local tail delegation to identify a closed result domain consisting of tuples and the selected atom. It abstracts values at call sites, visits each distinct argument context at most once, and falls back to the original compare if the proof encounters an unknown result. Tuple arity and tag failures retain their original targets.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 68 | 54 | 14 | 0 | 0 |
| Candidate | 68 | 54 | 14 | 0 | 0 |

The uncached run took 11.920 seconds with one worker. Only user_sup.beam changed, in init/1. Its Code payload moves from 928 to 926 bytes versus 905 in the release. Its Type payload moves from 14 to 16 bytes versus 18. Both whole files and both normalized instruction bodies remain different. No matches were gained or lost. [Inputs](identity.json) · [scope](modules.txt) · [baseline](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [raw hashes](changed-hashes.json) · [instructions](normalized.terms).

Five selected tests pass. The permanent regression covers recursive delegation, both constructors and an unexpected atom whose original rejection path must remain. The same assertion fails with the parent compiler. Pinned ERTS loads the changed release module and agrees on the no-user and controlled callback cases. Pinned ERTS also agrees on five separate synthetic observations, including an unexpected atom and the subsequent valid atom. [Managed checks](focused.json) · [prior failure](focused-baseline.log) · [release probe](user-sup.eval) · [release result](user-sup-candidate.terms) · [synthetic probe](native.eval) · [synthetic result](native-retry.terms).

An initial probe called the C# source generator instead of the BEAM generator and the loader rejected the resulting text as a corrupt file header. Repeating the probe with compile-beam produced the matching native results. The first normalized diagnostics attempt also failed because the generated cache directory was missing. Creating the directory restored the comparison. [Loader error](native-loader-detail.log) · [normalization error](normalized-initial.stderr.log).

An independent uncached measurement on the parent reconstructed 537 of the 539 historical matches. Both remaining files, httpd_esi and ex_frame_utils, already differ on the original Part 2017 compiler. [Historical scope](historical-controls/modules.txt) · [parent comparison](historical-controls/current.json) · [Part 2017 retake](historical-controls/losses-2017.json). The 539 paths come from the [Part 1990 ledger](../part-1990-local-parity/observed-status.json). The full Windows corpus gate remains open.
