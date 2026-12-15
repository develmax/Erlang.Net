# Part 2337 — Selected closures in a protected region

Base d95ccab10b130630b744d614ed5ad5517be8c8a6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e8c0d0756e3d6bff423323f51a22f87ed0abde006b1657b6ddf7400c0953e7a5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 39 | 9 | 0 | 0 | 25.813 |
| [First attempt](initial/first/package/byte-check.json) | 39 | 9 | 0 | 0 | 21.877 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 21.718 |
| [Controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 9.191 |
| [Additional controls](remaining/byte-check.json) | 782 | 0 | 0 | 0 | 269.439 |

842 of 850 whole files agree. One gain, binary.beam (29832 bytes, SHA-256 e398ee7cfeeffbe73a47af70bfcb7d7be1b221f101f7bc52abf28ee70db19553). No losses. Disjoint lists checked against the original 802 controls. One candidate worker and two control workers. The other 516 release files are outside this measurement.

The first attempt passed 95 tests and matched 20 controls. It matched the 46 normalized functions but generated 29812 bytes. The first difference in Code at offset 2389 was the typed prefix register. The empty writable accumulator starts with unit 256. The type join takes the greatest common divisor with each iteration width. The protected fold preserves byte alignment. Core definition order groups nil and cons ahead of the guarded alternative while the lambda table follows instruction order.

[Normalized functions](delta.json) increased from 1475 to 1476 of 1649. binary moved from 45 to 46 of 46. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) demonstrates the larger frame and indirect closure destinations. The [selected tests](combined-tests.json) passed 72/72, including an exposed parser control. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover three captured environments, user callbacks, invalid arguments, invalid options, binary splits and scope selection. [Extended checks](native/wide/results.json) exercise both hex cases at lengths 0, 1, 7, 8, 9 and 256, every byte, invalid characters, partial bits, bin_to_list, join, insertion positions, replacement callbacks and exception metadata, including a 260-case replace matrix. [Exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
