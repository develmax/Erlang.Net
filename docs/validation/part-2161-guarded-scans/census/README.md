# Complete diagnostic coverage using the Part 2159 compiler

Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Source commit b52dd791ebf78e144d80f4f09971665846418722. Compiler SHA-256 7A34ECA85D652844F6FBCE600A01814976B9A57A92E08723240CF3C5C9CAAAE0.

The eight disjoint Erlang.BeamCorpus runs used one worker per run, fresh output paths and explicit module lists. The compiler hashes match in all receipts. Paths are compared after slash and case normalization. The combined elapsed times total 2332.782 seconds. [Per-file results](coverage.json) distinguish 730 Equal, 635 Different, zero Unsupported and one SourceRejected (merl_transform). The latter uses an Erlang parse transform in the installed release. The bootstrap flag alone cannot reproduce this release build.

| Evidence | Paths | Equal | Different | SourceRejected |
| --- | ---: | ---: | ---: | ---: |
| [Part 2159 sample, controls and historical set](../../part-2159-checked-servers/README.md) | 769 | 730 | 39 | 0 |
| [Groups 0 through 3](../../part-2160-projected-lists/census/README.md) | 480 | 0 | 479 | 1 |
| [Group 4](group-4/report.json) | 117 | 0 | 117 | 0 |

The final diagnostic group includes a [per-function worklist](group-4/functions.tsv), [pass candidates](group-4/groups.json) and [instruction distances](group-4/priority.json). The latter are heuristics for prioritization. Execution was not measured for the 597 additional paths. This snapshot precedes Parts 2160 and 2161. Final acceptance requires a new full comparison on the final compiler.
