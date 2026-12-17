# Part 2477 — Keep non-allocating BIF products in live registers

Base 443477b15321a7f67ae6bd775ba4a357bbd366be. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 85df39ca1c45a4bf82e64b449b293bb93acc93aa989a4398f30715d5301e49a7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 25.373 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.541 |
| [Focused controls](controls/byte-check.json) | 73 | 0 | 0 | 0 | 136.136 |

77 of 97 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects element with list construction or dictionary lookup with a tagged tuple and a tuple result. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 448 to 450 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). '-handle_call/3-fun-0-'/2 handle_call/3 now match in the normalized comparison.

Extend the existing BIF operand scheduler to a cons with a retained tail and a projected tuple result. Put the heap test after potentially failing operations and before the successful field projection for a total lookup. Respect the live tail when the BIF input is also required by the constructor.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 35/35 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent saved the input on the stack around a non-allocating operation in both the closure and the tagged entry.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct and shared inputs, a lifted closure, improper tails, failing tuple access and the tag fallback. Windows ERTS checks an isolated ETS fold and dictionary lookup including missing values and mismatched tags. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
