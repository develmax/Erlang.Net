# Part 2132 — Record transitions and map joins

Base 1f9516df3d9ae659767ca89d060a858f53377bfe. Pinned Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 9BFD766B4EE9A4754176B64B43CD093AD057E1E574B5C2E3AA637C21783CA601, SDK 10.0.400, runtime 10.0.11. Local checks on 2026-12-13.

| Fresh compilation | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Remaining paths](recordframe/byte-check.json) | 2 | 42 | 0 | 0 | 6.278 |
| [Retained paths](controls/byte-check.json) | 19 | 0 | 0 | 0 | 3.871 |

BeamCorpus used --jobs 1, --modules-file, fresh isolated generated outputs, pinned headers and generator inputs and no compilation cache. Each directory contains the manifest, driver report, receipt and independent physical file checks. Gain ct_hooks_lock and httpd_logger. Zero losses. Combined total 6/48 on the Part 2129 scout. The controls include four prior gains, the original twelve and three independent images including prim_eval from assembly. The remaining release paths require separate acceptance.

## Diagnostics and checks

- [Normalization](delta.json) with the rank-opcode-differences.eval reader and reused reference disassemblies found 296 of 585 reference functions equal, up from 291. The two new files account for all five gains. This brings the 48-file count to 356/645. [First differences](differences.tsv) and [grouping](groups.json) include missing and extra entries.
- [Execution](native/results.json) ran three separate Windows ERTS pairs using one scheduler. Both changed release images and the record_flow fixture loaded and passed with identical output. Plain arguments supply the image paths. The original fixture used pinned erlc. Tests cover queue advancement, ignored releases, malformed identities, protocol fallback, tuple mismatch, exact map errors, optional keys, callback identity, evaluation order and the badmap source line.
- Initial failure evidence includes [the C# name collision](initial/records-build.log), [the first two images](initial/report.json), the [external literal reader exception](initial/parent-focused.json) and the [parent layout failure](initial/literal-parent-focused.json). The fixture reader uses the external function factory when decoding EXPORT_EXT. The runtime default reader remains unchanged. The initial map join succeeded. The final two queue arms needed term equality on message tags and retention of a live projection through guards.
- Local harness with [explicit tests](selected-tests.txt) passed 773/773 across [155](focused-0.json), [155](focused-155.json), [155](focused-310.json), [155](focused-465.json) and [153](focused-620.json). SDK layout passed. Initial readiness failed with ERL999 because the parser and map AST source hashes changed. After reviewing the location-only changes, the two raw ledger bindings were refreshed and verified without changing any classification or evidence. [Source admission](source-admission.json) and [resource plan](source-resource.json) passed. Only hashes changed in workflow files. [Readiness](readiness-result.json) retains the Part 2129 immutable full managed snapshot as current full evidence and comparison baseline. This iteration did not run another full regression or the 1,366-file acceptance.
