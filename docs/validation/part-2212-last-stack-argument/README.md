# Part 2212 — Final stack arguments before tail calls

Base 5dcf566bf1ec031c89c1e3b48d074153eb1a0f61. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 DF70868F8A20008BBFCF9E898128C9289D220332379B956D6840588D69B81396. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2211 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 25.969 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 22.184 |
| [Fresh controls](controls/byte-check.json) | 202 | 0 | 0 | 0 | 59.69 |

Independent reads checked 250 distinct whole files. 228 match and 22 differ. No whole files gained or lost. The remaining 1,116 paths are outside this run. Selected controls include 202 modules with one-slot loads before calls or sends and a tail continuation, identified from the cached Part 2211 control disassembly. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1194 to 1197 of 1649 reference functions, 0 lost. The three gains are logger_simple_h:init/1, megaco_binary_term_id_gen:encode_ids2/2 and pubkey_os_cacerts:load_win32/0. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. The probes start and stop a simple log handler, encode termination IDs with wildcard padding and clear a VM-local CA cache. They do not exercise the OS certificate store. An independent fixture checks a send, a closure call, append, and a still-live value after a call. Synthetic file bytes are outside the release comparison.

The [initial compiler build](initial/build/package-build.log) failed after an edit introduced an escaped newline into the guard. The corrected compiler was rebuilt and the source bindings rechecked. The [first run](initial/before-send/selected-tests.txt) passed 673/674. The new test caught a missing trim before send after frame compaction. The [first comparison](initial/before-send/package/report.json) had the same whole-file totals and two function gains. Rechecking one-slot entry frames after send lowering recovered the third. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused rechecks](selected-tests.txt) passed 61/61. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
