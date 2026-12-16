# Part 2140 — All 48 selected Windows paths match

Base 48854debdeccf3cd919a9f8f3eb34836e32a9ed4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct compiler SHA-256 59373AC7E688596A03554DA1E4944584683654853EA02BC77FDF384F4C533086. SDK 10.0.400, runtime 10.0.11 on 2026-12-13.

| Fresh BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Last five of the scout](cursorsfinal/byte-check.json) | 5 | 0 | 0 | 0 | 3.872 |
| [Previous matches](controls/byte-check.json) | 58 | 0 | 0 | 0 | 9.949 |
| [Next diagnostic sample](scout/byte-check.json) | 0 | 72 | 0 | 0 | 19.244 |

The two acceptance lists are disjoint. Each image was emitted again and compared by reading both complete files. New matches are ct_proper_ext, dbg_wx_winman, erts_literal_area_collector, snmp_shadow_table and xref_scanner. No losses among the previous 43 matches, the original twelve or the three other controls including prim_eval from assembly. The Part 2129 scout is complete at 48/48. These results cover 135 distinct paths on this build. The complete release has 1,366 paths.

[Normalized functions](delta.json) rose from 44 to 82 of 82 on the five files. The scout therefore accounts for all 645 reference functions. Diagnostic ranking reuses unchanged references. [The next sample](scout/frontier.txt) selects the smallest 72 remaining Part 2077 witnesses in size and path order. It has 650 matching function bodies of 1,470. [Function differences](scout/differences.tsv) include missing and extra helpers. [Groups](scout/groups.json) track the first differing operations by function and module. Prioritize common guard and frame decisions and shared generator extraction before local move scheduling.

[Six ERTS pairs](native/results.json) passed with equal output. Checks exercise token prefixes, malformed syntax, window state and notifications, invalid SNMP call shapes and nested generator values. A [PropEr test double](native/proper_types.erl) exposes delayed generator choices under a fixed seed. The system collector probe is limited to loading and module_info. It does not start a replacement collector. The [independent fixture](native/cursor_cases.erl) covers valid and improper generators, mixed element shapes, arithmetic and conversion failures. These bounded checks do not certify entire libraries.

[Initial errors](initial/) include the two failing previous-compiler tests, C# name resolution and a temporary tracing build error. [Move tracing](initial/walk/stderr.log) located the post-construction order change. The trace was removed before final validation. The [pinned assembly listing](initial/otp-asm.log) shows two line 79 locations. Only the external call carries exception scope metadata. The direct emitter compares scope before line-table encoding.

[Focused checks](selected-tests.txt) passed 1102/1102. SDK layout, [admission](source-admission.json), [resource plan](source-resource.json), [source binding](mfa.json) and [readiness](readiness-result.json) verified. Only hash pins changed in workflows. Full regression evidence and delta baseline remain historical Part 2129. A final connected regression and uncached release comparison remain open.
