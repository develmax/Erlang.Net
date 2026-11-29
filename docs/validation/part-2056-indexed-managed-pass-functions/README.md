# Part 2056 — Measure private managed pass function indexing

The experimental compiler host freezes a name-and-arity index when it binds each provider definition. Local frame entry, unqualified call selection and guard auto-import checks use that index. Ordinary module definitions keep their previous lookup, and qualified call resolution still takes precedence. The index keeps the first definition for a signature, matching the previous scan. .NET 10 FrozenDictionary reuses the framework dependency. No Erlang exports or bytecode algorithms change.

The experimental source-pass fixture exercises local calls to two arities with the same name, both tail and non-tail invocation, the qualified lists call, the linked ETS worker and a linked early failure. All three specified managed tests pass. The full project regression was not repeated during this iteration. [Focused report](focused.json) · [build](build.log) · [SDK layout check](layout-check.log).

| Uncached source comparison | Equal | Different | Unsupported | SourceRejected | CompilerError | Comparison time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Parent, first pair | 2 | 0 | 0 | 0 | 0 | 27.433 s |
| Candidate, first pair | 2 | 0 | 0 | 0 | 0 | 25.927 s |
| Candidate, reversed pair | 2 | 0 | 0 | 0 | 0 | 19.263 s |
| Parent, reversed pair | 2 | 0 | 0 | 0 | 0 | 19.398 s |

Both comparisons run the same two inputs on one Release worker with the same pinned provider. The two candidate comparison times are 5.5% and 0.7% lower in this run. Other active corpus processes changed between samples, so the results do not establish a corpus-wide throughput change. The exact file hashes and Code chunks agree in every run, with zero gained and zero lost matches in the two-file scope. Windows ERTS prepares and loads both candidate images and confirms their exports. [Commands and identities](identity.json) · [process receipts](comparison-receipts.jsonl) · [all image digests](image-digests.json) · [native load](native-load.terms).

The previous scheduler produced one additional exact control from the generated beam_opcodes.erl input in the separate four-file generator scope. The observed row was saved after 205.789 seconds. Windows ERTS prepares and loads this image and agrees on the format number, the move opcode and inverse and the invalid opcode error. This image was already Equal in the frozen direct run. The other three generator rows are outside this checkpoint. [Live observation](beam-opcodes-progress.jsonl) · [probe](beam-opcodes.eval) · [result](beam-opcodes-candidate.terms).

The native infrastructure readiness check rejects the modified source binding for nif.map-mutation-iteration. The observed speed differences did not justify revalidating that native contract in this part. The experimental code and source-plan edits were removed before the checkpoint. Project readiness uses the existing full Part 2039 snapshot. [Original rejection](readiness-initial.log) · [inventory binding](native-inventory-binding.json).
