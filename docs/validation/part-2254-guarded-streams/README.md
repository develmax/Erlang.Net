# Part 2254 — Guarded scans and callback lifetimes

Base 167697b236a39725479e6124adfbba48b01d0bfb. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 22c014a5cee7b02c0861a8376fb96528e6c07b10059916869b32c71ad2e21b04. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 30 | 18 | 0 | 0 | 26.631 |
| [Candidates](package/byte-check.json) | 30 | 18 | 0 | 0 | 22.332 |
| [Controls](controls/byte-check.json) | 359 | 0 | 0 | 0 | 46.722 |

Direct byte checks confirm 389 of 407 files. No gains or losses. Controls had make_fun3, numeric inequality or update_record in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2253-correlated-dispatch/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1297 to 1304 of 1649. xmerl_eventp gained '-file_sax/4-fun-1-'/2, '-stream_sax/4-fun-1-'/2, '-string_sax/4-fun-1-'/2, acc/3, detect_nul_text/1, file_sax/4, string_sax/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the retained cons and excess callback frame. [Selected tests](combined-tests.json) passed 304/304. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a SAX document with a comment, a missing input, mixed exact and numeric comparisons, an improper tail, malformed callback state and a thrown error. The [initial assembly](initial/trial/xmerl_eventp.gen) had an extra atom annotation on the exhaustive selection. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
