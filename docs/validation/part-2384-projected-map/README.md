# Part 2384 — Schedule guarded tuple projections and merge computed map values

Base 73a3dd093eda1a9f95504351d8f8777f477bd3dc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2cdf2c69419c2eb7280d4e68e86c23ee4a0e79d6e6efed3281efb9f50527b865. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 25.258 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 25.874 |
| [Focused controls](controls/byte-check.json) | 22 | 0 | 0 | 0 | 15.724 |

63 of 70 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects map reads and construction separated by external calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1559 to 1560 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). pubkey_os_cacerts:format_error/2 now agrees.

Complete tuple and list tests before allocating a single slot. Select closed atom alternatives and tuple arities with a common case failure. Read a shared field once per group and construct map values in evaluation order, reusing the argument slot only after its last use.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 52/52 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The initial runner had an unescaped Erlang atom and stopped before execution. Corrected the quoting. The parent allocated before guarding the head and spilled an extra slot. The isolated compiler and fixture match the committed source by SHA-256.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Fixture checks both literal cases, all tagged arities, badmap, missing and unexpected keys and malformed input. Public calls exercise both constants, all tagged descriptions, missing cause and empty stack. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
