# Part 2244 — Private bindings in immediate effect closures

Base b7bbb1d7f568442dcb1fa9e92657659307f936d6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7bb2dae62a77eea99786eb49fdc07fb8ef1ec2d567fb041a298d463e2dee29e4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 23.422 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 32.631 |
| [Controls](controls/byte-check.json) | 311 | 0 | 0 | 0 | 53.083 |

Direct byte checks confirm 339 of 359 files. No gains or losses. Controls had call_fun with arity zero or make_fun3 in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) were 1264/1649 before and 1264/1649 after. The two extraneous functions enclosing the immediate effects in tls_record_1_3 disappeared. All 21 reference functions are present. The body of decipher_aead/4 still differs. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on retained sibling closures. A [source edit error](initial/trial-build.log) duplicated part of the isolation helper. The [corrected build](initial/fixed-build.log) succeeded. [Selected tests](combined-tests.json) passed 83/83. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise public plaintext records, a short suffix error and the caught error path with logging suppressed. A standalone fixture checks sibling effect results and captured variable matches. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
