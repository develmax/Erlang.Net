# Part 2484 — Sink pair allocation across recursive generator calls

Base 149b6618636f997c791c5e99c2dba297987cd3df. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c676ae899fcbc721be2772780a483f90dbd2b53b89dc0bd88f943c81eb660675. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.692 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 18.785 |
| [Focused controls](controls/byte-check.json) | 51 | 0 | 0 | 0 | 251.212 |

55 of 75 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list extraction, a tuple constructor, a local call and a BIF. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 457 to 458 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-create_menu_item/5-lc$^0/1-0-'/1 now matches in the normalized comparison.

Require one ordinary tuple generator with independent bindings. Read the projected key directly into the frame and evaluate the resolved get/1 before recursion. Allocate the pair and cons together on return. Respect the source order of both fields and keep the unfiltered retry and bad generator exits.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 73/73 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent constructed the pair before recursion, saving the tail instead of the read result. An earlier preflight hit the separate product-frame regression from the rejected Part 2483 preview. The final parent reproduced this fixture against the repaired pass.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises both field orders, repeated keys, skipped rows, improper input and an effectful erase/1 counterexample. Windows ERTS checks conversion and invalid input without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
