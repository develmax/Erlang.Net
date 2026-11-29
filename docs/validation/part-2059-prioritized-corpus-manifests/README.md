# Part 2059 — Prioritize explicit corpus comparisons

Erlang.BeamCorpus uses the order in a supplied module file to enqueue comparisons. The result and timing arrays preserve their existing ordinal path order. The direct scheduler and the independent managed source workers share the same position mapping. Duplicate paths after separator normalization and unknown paths are rejected before writing candidate output. The existing compiler, runtime, serialization and terms binaries are reused with exact SHA checks. No public compiler/runtime API, release profile or OTP dependency changes. [Identity](identity.json) · [build](scheduler/build.log) · [layout check](scheduler/layout-check.log).

| Uncached scope | Equal | Different | Unsupported | SourceRejected | CompilerError |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct mixed assembly and Erlang source | 2 | 0 | 0 | 0 | 0 |
| Managed source and release assembly | 2 | 0 | 0 | 0 | 0 |
| Independent assembly control on Part 2057 | 1 | 0 | 0 | 0 | 0 |

The two one-worker runs both take http_uri before prim_eval, then write the final report in reverse path order. Both images retain the reference whole-file digest. The duplicate and unknown selections return exit 2 with no generated output. Windows ERTS loads http_uri with matching exports and prepares prim_eval. The latter uses the preloaded reference module for the separate export observation. Its .S and abstract companion .erl are included by source identity. [Receipts](scheduler/checks.json) · [direct completion order](scheduler/direct.json.progress.jsonl) · [source completion order](scheduler/source.json.progress.jsonl) · [digests](scheduler/image-digests.json) · [assembly provenance](assembly-control/candidate.json).

The final run's proposed manifest contains exactly 1,366 unique installed paths. The planner prioritizes eight files that took at least eight minutes in source probes, using the lowest observed duration for multiply sampled files. Remaining files run in descending source-file size. Reported timings inform scheduling. No earlier compiled output becomes a final candidate input. The final comparison has not started. Full repository validation proceeds on the separate frozen Part 2057 source. [Manifest](planned-full-modules.txt) · [summary](planned-full-receipt.json).
