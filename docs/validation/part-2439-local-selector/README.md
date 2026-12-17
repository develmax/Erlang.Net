# Part 2439 — Rematerialize invariant parameters after local selector calls

Base 97c96bdfd3449fe746d135553f2a1ba36cf44b14. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f09299c0956e7245b21c5f91e9911530eea739d8e5ccc68d064d07e386f6de9e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 1 | 18.578 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 16.632 |
| [Focused controls](controls/byte-check.json) | 13 | 0 | 0 | 0 | 8.694 |

The baseline includes merl_transform separately rejected before emission. Only the 24 emitted images enter the comparison. 13 of 37 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects up to 45 instructions with a local call, a tagged tuple, an atom move to a higher X register and a framed external tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 379 to 380 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). call/3 now matches in the normalized comparison.

Prove the atom or nil on every local entrance. Include a resolved static local selector in the existing register clobber test, while excluding escaping functions and shadowing scopes. Retain arguments in their original registers for the initial selector.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent saved a constant atom through the selector and allocated two slots instead of one.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Compare a singleton, a failed selector, two possible values, an exported entry and a captured function. Check the public session request against a local process with no network connection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
