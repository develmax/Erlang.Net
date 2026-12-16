# Part 2138 — Release inlining, tuple decisions and propagated return types

Base 46db85393a059b7db6d5795d963d1a6b4f24c356. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 68E79D8CBE414B35935CF9764CCA3B150D748C9733ED823AE6C03EBC2323C8D8. SDK 10.0.400, runtime 10.0.11, local checks on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](matrix/byte-check.json) | 10 | 16 | 0 | 0 | 5.221 |
| [Previous matches](controls/byte-check.json) | 37 | 0 | 0 | 0 | 4.609 |

Fresh compilation and independent physical byte comparisons. Gains beam_flatten, sys_core_bsm, kernel_refc, eunit_tests, eunit_serial, inet_hosts, xmerl_simple, mod_get, edoc_run and edoc_cli. No losses among 22 earlier gains, 12 requested paths and three other controls including prim_eval from assembly. 32/48 on the Part 2129 scout.

- [Normalized entries](delta.json) rose from 154 to 224 of 348 in 26 files, reaching 521/645 in the scout. rank-opcode-differences.eval reused unchanged reference disassemblies. An intermediate disassembly printed equivalent map literals in a different key order in edoc_cli. Full bytes already agreed there. [First differences](differences.tsv) and [groups](groups.json) retain missing and extra functions.
- [Eleven ERTS pairs](native/results.json) loaded and passed with matching output hashes. Tests cover flattened instruction blocks, Core column reordering, map counters, EUnit assertions and message order, local host lookup, XML success and exception values, HTTP callback guards, argument parsing and propagation of exceptions. Pinned erlc compiled [tuple_cases](native/tuple_cases.erl) and a local [EDoc test double](native/edoc.erl) for deterministic, side-effect-free terminal calls. No documentation site or network service was created.
- [Initial evidence](initial/) preserves three C# qualification errors, the negative parent test, comparisons and probe failures. The VM had no localhost entry for this lookup. The corrected probe installs a transient name inside the isolated VM. The pinned XML implementation itself encounters badmatch on some nested and empty elements. The paired check records these exact failures and a successful leaf. A command construction error skipped the first invocation of the pin step. It ran separately and verified the same source tree.
- [Focused selection](selected-tests.txt) passed 1092/1092 including a recorded inline profile, shared and exported controls, changed raise class and rethrow. SDK layout, [admission](source-admission.json), [resource plan](source-resource.json) and [raw bindings](mfa.json) passed. Only hashes changed in workflows. [Readiness](readiness-result.json) uses Part 2129 for historical full evidence and the delta baseline. Full regression and the complete release comparison are pending.
