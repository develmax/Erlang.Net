# Part 2494 — Delay checked generator field reads until recursion returns

Base d61248d886aedfae8bf44f1345c53d1614732a1a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8cd08d20e5b77bde83ced2705bfe254959bc10bbe2fb5c1481d1fcb0c40273df. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 19.088 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.44 |
| [Focused controls](controls/byte-check.json) | 109 | 0 | 0 | 0 | 237.985 |

113 of 133 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list extraction, a tagged record check, a recursive call, a field read and a cons. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 470 to 471 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-send_all/3-lc$^0/1-0-'/1 now matches in the normalized comparison.

Lift a standalone projection over its own generator binding. Reuse the checked recursive mapper for both proven lists and unknown tails with the nil and bad-generator exits. Validate the tag before recursion, preserve the source record in one slot and defer only the safe projection.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 80/80 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent extracted the field before the recursive call for a source without a proper-list proof. A standalone expression used a reversed accumulator.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The paired ERTS fixture verifies the first invalid record wins over an invalid tail, an improper tail after valid records still fails and mismatching generator patterns skip rows. The public probes cover code change and invalid init. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
