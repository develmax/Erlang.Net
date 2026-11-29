# Part 2033 — Share tagged cons heads and discard unused receive literals

The checked cons decision admits a literal test on another argument when all head tags are distinct. A fallback with no use of the original head allows the last checked field to replace its carrier. The nested list can reuse that register only while its original value has no alias. The receive emitter omits unused branch literals while preserving the scan, timeout, mailbox order and branches that return their values.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 231 | 60 | 171 | 0 | 0 |
| Candidate | 231 | 60 | 171 | 0 | 0 |

The explicit release scope combines the previous 70 paths with 161 extra paths selected from the pinned source. The full candidate sample compiled without a result cache in 669.870 seconds with two workers. The supplemental frozen-parent run covered 162 rows, including one overlapping path, in 820.070 seconds with one worker. Changes affect 32 output hashes. No whole-file match is gained or lost. Three functions gain normalized instruction equality and none lose it. [Identity](identity.json) · [scope](modules.txt) · [parent](parent-scope.json) · [candidate](revised.json) · [timings](revised.json.timings.json) · [hashes](delta.json) · [instructions](normalized.terms).

The first selection used both slash spellings for one path and was rejected by BeamCorpus. The superseded candidate run was stopped after discovering an aliased payload that returned an empty list instead of its original list. The revised regression covers that alias. [Selection error](initial-selection-error.log) · [superseded worker](initial-candidate-superseded.json) · [initial alias outcome](initial-alias.terms) · [focused cases](focused.json) · [preceding compiler failures](focused-baseline.log).

Eight focused tests pass. Pinned ERTS prepares all 32 changed release images. The 29 ordinary modules load in fresh nodes and execute their metadata exports with the same export sets. The three preloaded modules are checked through preparation. Three meaningful observations agree on the loaded user_sup image and six observations agree on synthetic modules, including the preserved alias, a false guard and mailbox retention after a nonzero timeout. [Release loader](release-load.json) · [user supervisor](user-sup-candidate.terms) · [synthetic outcomes](native-candidate.terms).

The compiler still differs from the full Windows release corpus. The latest complete project regression corresponds to the separately archived Part 2023 source.
