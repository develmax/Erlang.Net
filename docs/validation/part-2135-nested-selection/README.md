# Part 2135 — Nested tuple choices and prefix retries

Base b50697307a9425f2ad34a73a0b676eedeaacaa20. Pinned Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 C170221553CCD34C05FE0CAFE60996626866E9E2981CDC1710207865E2F53E56, SDK 10.0.400, runtime 10.0.11. Local checks on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](nested/byte-check.json) | 2 | 37 | 0 | 0 | 6.276 |
| [Previous matches](controls/byte-check.json) | 24 | 0 | 0 | 0 | 3.956 |

Fresh generated directories, no compilation cache. Manifests, receipts, direct driver reports and independent byte comparisons are included. Gains rb_format_supp and xmerl_otpsgml. No losses in the nine prior gains, twelve requested files or three separate controls including prim_eval from assembly. Total 11/48 on the Part 2129 scout.

- [Normalized entries](delta.json) rose from 264 to 275 of 535 in the 39 open files, reaching 385 of 645 in all 48. The rank-opcode-differences.eval reader reused unchanged reference disassemblies. [First differences](differences.tsv) and [groups](groups.json) include missing and extra functions. ftp_response still differs in parse_lines/3.
- [Native behavior](native/results.json) paired generated and original images on Windows ERTS using one scheduler per process. All four pairs loaded and their output hashes agree. The reporting probe also compared the physical output files. Tests cover nested actions and both fallbacks, malformed input, atom and numeric prefix dispatch, improper tails, markup modes, shared prefix failure and FTP partial reads. Pinned erlc compiled [grouped_data](native/grouped_data.erl).
- The initial [build](initial/selection-build.log) required qualified pattern syntax. The [new test](initial/parent-focused.json) failed on the parent. The first [FTP probe](initial/baseline-ftp_response-original.log) assumed an unsupported status was accepted. The oracle raises function_clause. The [split probe](initial/splits-ftp_response-original.log) incorrectly equated all split reads to a single read. Its generated invocation also targeted a nonexistent output folder. The corrected probe compares both implementations at each identical boundary including retained bytes, accumulator, state and resumed value.
- Local [selection](selected-tests.txt) passed 920/920 in six batches. Layout, [admission](source-admission.json), [resource plan](source-resource.json) and [raw bindings](mfa.json) passed. Only hashes changed in the workflows. [Readiness](readiness-result.json) uses the immutable Part 2129 snapshot for historical full evidence and delta baseline. No full project gate or complete Windows release comparison in this iteration.
