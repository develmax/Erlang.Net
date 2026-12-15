# Part 2385 — Keep live results across fallback calls and defer projections to their uses

Base 54daf5fa385599d0dfcc3ad7cacc25ccee36f5d2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ee0c84584b76201711af1b0cb884f5d049dd99eade3655f8d81fcc4763a357d2. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 25.874 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 18.384 |
| [Focused controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 16.354 |

69 of 75 whole files agree. The new whole-file match is pubkey_os_cacerts. No losses. The [control filter](controls.eval.txt) selects tagged tuple projections with external calls and map construction, binary creation or trimmed list retries. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1560 to 1563 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). All 29 normalized functions of pubkey_os_cacerts now agree.

Reuse slots after cons construction, sink projections past independent calls, keep the original error until conversion and choose the tail trim only after the retry is known. Trace normal tuple returns through recursive local calls, receive clauses, identity try arms and catch bodies before typing binary operands.

[Original failure](initial/initial-package/parent-focused.json) and [unit regression](initial/parent-focused.json) cover both steps. [Selected tests](combined-tests.json) include the final type assertion. 50/50 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The initial standalone probe had a shell quoting error. The corrected oracle run exposed a stack arity of zero where the probe expected an empty argument list. The paired assertion requires zero and the original source line. [First candidate](initial/initial-package/report.json) and [type differences](initial/type-delta.log) preserve the failure. The parent fixture exposed extra slots and premature extraction. The first pass matched all normalized functions but left one extra bitstring type, shifting two indices. Verify byte alignment on all normal results, retain the binary unit and regression-test both append operands.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks cached and missing values, setup effects, success, wrong cases, conversion failure, two retry choices, preserved errors, both conditional logging outcomes and a binary append. Public calls check the cached value, invalid paths and a failed lookup including cause and stack line. The Windows VM does not execute the macOS branch. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
