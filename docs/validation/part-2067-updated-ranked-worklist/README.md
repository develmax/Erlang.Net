# Part 2067 — Reconcile the source witness worklist

The frozen direct comparison has 825 differing paths. The merged worklist has 155 distinct paths with recorded source-built byte matches, up from 148, and 670 historical paths still awaiting a source witness. It reconciles against the complete original difference list. The extra seven verified paths come from the 17 exact outputs observed in the current independent acceptance lanes. No lost equality or new mismatch was observed in this snapshot. [Receipt](worklist/receipt.json) · [Completed witnesses](worklist/observed-gains.txt) · [Witness origins](worklist/witness-origins.json) · [Canonical waiting paths](worklist/needs-source-witness.txt).

| Historical direct diagnostic family | Exact source witnesses | Paths awaiting a source witness | Remaining function keys |
| --- | ---: | ---: | ---: |
| Frame placement | 137 | 654 | 13,853 |
| Excess frame homes | 123 | 636 | 6,932 |
| Argument copies and frame initialization | 102 | 599 | 4,001 |
| Constructor and branch domains | 69 | 496 | 2,029 |
| Lifted and private function keys | 46 | 317 | 3,789 |

The groups overlap and rank historical direct differences. A path awaiting a source witness has no new comparison outcome yet. The existing pinned rank eval consumes the original per-function inventory and the updated observed set. It regenerated the remaining map in 1.831 seconds without recompiling any of the inputs. [Raw family counts](worklist/remaining-summary.terms) · [Ranking eval](../part-2061-source-form-admission-and-residual-map/worklist/update-rank.eval) · [Original per-function inventory](../part-2049-rank-full-direct-residuals/rank-functions.terms).

All 17 persisted generated files were hashed against their pinned release files and successfully prepared by Windows ERTS. Two of the seven new witnesses were loaded for direct calls. diameter_dict_util returned the same parsed dictionary, rejected the same unknown directive and produced the same diagnostic. merl produced the same quoted syntax tree and the same malformed-quote failure. [Actual file hashes](worklist/current-physical.json) · [Native preparation](native/native-prepare.terms) · [Native receipt](native/native-receipt.json) · [Diameter results](native/diameter-candidate.terms) · [Merl results](native/merl-candidate.terms).

The complete uncached four-lane comparison is still running. This checkpoint refreshes the historical worklist and validates a partial current subset.
