# Part 2136 — Byte alternatives, guarded arithmetic and callback dispatch

Base 3a128351f872fce23b36b0e34f21631f96d06cf0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 C3EB9853E59E63708D209BC0F9500C8B65F7CB8ABAD7B08BDE60CF071D4C46AC. SDK 10.0.400 and runtime 10.0.11 on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](aligned/byte-check.json) | 4 | 33 | 0 | 0 | 6.105 |
| [Previous matches](preserved/byte-check.json) | 26 | 0 | 0 | 0 | 4.204 |

Independent full byte comparisons verified the fresh reports. No compiler result cache. Gains ftp_response, megaco_timer, erl_distribution and mnesia_late_loader. No losses among eleven earlier gains, twelve requested paths and three controls including prim_eval from assembly. 15/48 on the Part 2129 scout.

- [Normalized entries](delta.json) rose from 251 to 266 of 511 on the 37 paths and reached 400/645 on the scout. rank-opcode-differences.eval used unchanged reference disassemblies. [Groups](groups.json) and [first differences](differences.tsv) include missing and extra entries.
- [Five Windows ERTS pairs](native/results.json) loaded and agreed. The FTP probe covers intermediate and resumed state across all splits. Timer tests cover records, retries, errors and next steps. Distribution used init, invalid maps and ignored startup in isolation. No node was started. Loader tests used local self delivery and code_change. The [fixture](native/arithmetic_test.erl) covers cursor retries, invalid state, bit tails, guard failures and nonboolean results.
- [Initial evidence](initial/) includes the parent test failure, cursor and callback iterations, early tooling results and the failing unit regression. After instruction equality a [single different byte](initial/unit-difference.json) remained at offset 7188 in Type. is_binary proves byte alignment. The archive collector initially lacked its initial directory. Creating it allowed evidence collection to resume from the same checks.
- [Focused cases](selected-tests.txt) passed 935/935 before the type fix and [affected checks](recheck.json) passed 102/102 after it. Layout, [admission](source-admission.json), [resource plan](source-resource.json) and [raw bindings](mfa.json) passed. Only pins changed in workflows. [Readiness](readiness-result.json) uses the immutable Part 2129 full report and delta baseline. No new full gate or complete release comparison.
