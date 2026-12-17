# Part 2207 — Private entry ranges and temporary lifetimes

Base 8cc0f5d5912f1012b1773c326ad1aa1c7a37ed98. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. [Compiler and source hashes](build.json). Compiler SHA-256 0324F6198A8F96FAB1511A27D8AFC196BDE6738F352BEFE8D8577F16584D9129.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent candidates](initial/baseline/report.json) | 25 | 23 | 0 | 0 | 23.007 |
| [Parent extra modules](initial/prior/report.json) | 0 | 6 | 0 | 0 | 60.601 |
| [Fresh candidates](package/byte-check.json) | 25 | 23 | 0 | 0 | 25.689 |
| [Fresh controls](controls/byte-check.json) | 802 | 0 | 0 | 0 | 309.884 |
| [Additional tuple consumers](additional/byte-check.json) | 0 | 6 | 0 | 0 | 73.202 |

Independent reads cover 856 distinct paths. 827 equal, 29 different, no added or lost whole files. 510 paths outside this run. Separate output roots, one candidate and one additional worker with up to two control workers. Reference decoding was reused without caching generated images.

[Normalized instructions](delta.json) rose from 1163 to 1174 of 1649 reference functions. The [six extra modules](additional/delta.json) rose from 439 to 453 of 1094. No previous normalized matches were lost. The [remaining differences](differences.tsv) include an improved input annotation on xmerl_uri with different control flow. [Groups](groups.json) retain the work list.

[Windows ERTS](native/results.json) exercised seven release pairs and a synthetic module. [URI parsing](native/uri-native.json) and [five further pairs](native/additional-native.json) bring the total to thirteen release pairs and one fixture. Coverage includes local message shapes, masked identifiers and FTP URI parsing. The file, TLS, logger and test controller probes exercise rejected arguments. Application master uses an isolated responder. These checks establish only the observed behavior. [Fixture](native/entry_probe.erl) covers negative operands, mixed and public entry arguments, crossed and shared values, proper lists, and open element construction.

The [first harness run](initial/focused-0.log) rejected an ETF external function in the fixture. Enabling export references in its reader reproduced the [actual missing proof on the parent](read-export/parent.json). [The affected case](read-export/updated.json) passed in isolation, superseding only its failed first result. [Selected tests](selected-tests.txt) passed 664/664. Source admission, pinned manifests, layout and [readiness](readiness-result.json) passed. The full project regression remains at Part 2129. The final connected gate and full comparison remain pending.
