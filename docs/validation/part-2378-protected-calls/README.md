# Part 2378 — Preserve exception-only inputs across protected calls

Base bba97e1eaab910881715c8a935a53c885c107b7d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 04a698c26b108405f0dc6364eb40af9544935375aa3c855b03a5663101e395aa. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 25.508 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 22.378 |
| [Focused controls](controls/byte-check.json) | 5 | 0 | 0 | 0 | 7.187 |

46 of 53 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try_case, equality and swap with a stack trace or list split. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1544 to 1546 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). diameter_capx:try_it/1 and diameter_make:make/4 now agree.

ClosedTryTupleDispatch preserves only the parameter used in the handler alongside the try tag. The exception reason reuses the tag after try_case. A proven list head and tail can feed apply in X registers. Rejected exception patterns retain the original reason and trace.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 64/64 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled arguments that did not survive the call. The original public probe using a dictionary with only a textual name succeeded in OTP. A non-textual module name exercised the failing branch instead.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers success, an unexpected class, a mismatched reason, a stack-bearing error and an exported entry without a list proof. The public checks exercise make_caps/2 and codec/2 in return mode. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
