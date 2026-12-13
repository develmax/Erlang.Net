# Part 2137 — Lifted closures and shared callback continuations

Base 416c257545c9d40b4792c13f129044d83c42d1be. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 540E09991978007D8FA289EDF1DDB84A1F3997EF66BF0F14BA617DE12780AD9E. SDK 10.0.400, runtime 10.0.11, local checks on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](captured/byte-check.json) | 7 | 26 | 0 | 0 | 5.902 |
| [Previous matches](controls/byte-check.json) | 30 | 0 | 0 | 0 | 4.297 |

Fresh outputs, no compiler result cache. Each driver status was checked by direct byte comparison. Gains ct_quickcheck_ext, dialyzer_worker, httpd_custom, megaco_flex_scanner_handler, os_mon_sysinfo, raw_file_io_compressed and raw_file_io_list. No losses among 15 previous gains, 12 requested paths and 3 other controls including prim_eval from assembly. 22/48 on the Part 2129 scout.

- [Normalized entries](delta.json) rose from 232 to 283 of 477 in the 33 files, reaching 451/645 on the scout. rank-opcode-differences.eval reused unchanged reference disassemblies. [First differences](differences.tsv) and [groups](groups.json) include missing and extra functions. ct_proper_ext still needs numeric input proofs.
- [Eight ERTS pairs](native/results.json) loaded and passed identical assertions. Tests cover header transformation and recovery, worker activation and rejection, record upgrades and invalid configurations, selective receive with local messages, read-only file access, dead and wrong owners, nested closures and guard failures. No scanner driver or port program was started. The generator test checked missing QuickCheck before loading a local [test double](native/eqc_gen.erl) to drive exported callbacks and recursion. Full QuickCheck remains untested. Pinned erlc compiled [closure_paths](native/closure_paths.erl) independently.
- [Initial evidence](initial/) includes the failing parent test, intermediate comparisons and a C# Pattern qualification error. Matching normalized functions initially hid a missing lower bound in Type for httpd_custom and the order of nested definitions in ct_quickcheck_ext. The negative worker probe produced expected timestamped ERTS error reports. Both originals are retained. The final probe still matches the exact exit reason and first frame, with asynchronous logger output suppressed for that process.
- [Focused selection](selected-tests.txt) passed 964/964. SDK layout, [admission](source-admission.json), [resource plan](source-resource.json) and [raw bindings](mfa.json) passed. The source plans include TupleCallRanges and refreshed hashes. Only pins changed in workflows. [Readiness](readiness-result.json) uses the immutable Part 2129 full report and delta baseline. Complete regression and uncached release acceptance remain open.
