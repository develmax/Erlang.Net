# Part 2216 — Tail copy cycles

Base ec9a6cc719172486e3b1bb72a3b3c51e43037b10. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 7BAE42B6B2CF29CDCC9A01A2F213A7828ED8356DECA4158AB093599938CCC271. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2215 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 20.105 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 23.86 |
| [Fresh controls](controls/byte-check.json) | 104 | 0 | 0 | 0 | 23.293 |
| [Other controls](remaining/byte-check.json) | 698 | 0 | 0 | 0 | 264.978 |

Independent reads checked 850 distinct whole files. 828 match and 22 differ. No whole files gained or lost. The remaining 516 paths are outside this run. Selected controls include 104 modules with swap, node or self in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1208 to 1213 of 1649 reference functions, 0 lost. The gains are ct_gen_conn:start/4, diameter_sync:call/4 and cast/4, and the pair callbacks of diameter_reg:append/1 and diameter_make:flatten/2. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. The probes check diameter_reg:pids/0 grouping, diameter_sync:call/4 and cast/4 timeouts for an absent server, and ct_gen_conn exports. An [isolated dispatch probe](dispatch/probe.eval) exercises both entry branches of start/4 with a local ct_util test double to inspect the arguments before making any connection. The independent program exercises both entry branches of a rotation, tuple unpacking, node and self prefixes and a repeated input. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 398/398. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
