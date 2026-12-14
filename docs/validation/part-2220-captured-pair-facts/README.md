# Part 2220 — Captured pairs and projected arguments

Base e29e8d062eb04db9e00ba0db48be6f0edffb2639. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-15. Compiler SHA-256 3753D2D03A817CD021BF424F156F373E93282B29A9F2F7B6D26B329D944DBD0B. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2219 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 22.424 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 25.613 |
| [Fresh controls](controls/byte-check.json) | 123 | 0 | 0 | 0 | 90.554 |

Independent reads checked 171 distinct whole files. 149 match and 22 differ. No whole files gained or lost. The remaining 1,195 paths are outside this run. Selected controls include 123 modules under 120000 disassembly bytes with closure captures, stack relocations or saved projections in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1221 to 1222 of 1649 reference functions, 0 lost. Changed modules include diameter_reg, diameter_sync. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) and the [sync check](native/sync-native.json) loaded three pairs in isolated VMs. The release check initializes a registry, subscribes a process, adds a key, receives the notification runs the upgrade and fallback branches and reports a process exit. The sync check covers timeouts, without claiming the internal storage path. The independent program exercises projected and captured pairs, tagged fallback, an open entry, shadowing and a second caller with unrestricted input. The Erlang compiler reports the intentional unused and shadowed variable in the negative case. Synthetic file bytes are outside the release comparison.

The [initial build](initial/package-build.log) reported CS0136 on a local name. Renaming the surviving slot count fixed the collision. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 407/407. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
