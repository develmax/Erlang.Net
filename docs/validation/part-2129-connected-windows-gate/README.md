# Part 2129 — Verify the twelve images on Windows and run the connected project checks

The frozen production revision is 01905db4409a49a4d1aebdccb5625a5fdee9a21c on codex/otp29-parity-linked-local. The reference is Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. The comparison used SDK 10.0.400, runtime 10.0.11 and direct C# compiler SHA-256 DF6770356E3DB9FE793ACB3282876CD44D56581856F91DE5160062E6A4611FD7. This part adds evidence and documentation only.

## Release comparison and execution

| Fresh direct compilation on 13 December 2026 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Twelve requested files](../part-2128-source-range-folds/sample/byte-check.json) | 12 | 0 | 0 | 0 | 3.896 |
| [Separate controls](../part-2128-source-range-folds/controls/byte-check.json) | 3 | 0 | 0 | 0 | 0.920 |
| [Additional diagnostic selection](diagnosis/report.json) | 0 | 48 | 0 | 0 | 10.323 |

The first two rows use the Part 2128 uncached outputs. A second independent read checked the sizes, digests and complete physical files again without rebuilding. No matches gained or lost on recheck. Relative to Part 2109 there are eleven gains and zero losses. All 113,304 bytes across the twelve files and all [266 normalized function entries](../part-2128-source-range-folds/instructions/entry-delta.json) agree. This is a bounded result. The 1,366-path release acceptance remains open.

The [native comparison](native/results.json) ran each original and generated module in a fresh Windows ERTS process using one scheduler, with identical output and zero exit status on all twelve pairs in 6.147 seconds. The scripts in native take the image path as a plain argument. The ASN.1 probe takes an additional output file and the log probe a new directory. The diagnostic formatting probe reads input.erl from its working directory. The ASN.1 output files were compared byte for byte. Checks include active profiling counters, supervisor failures, process handshakes, XML, HTTP, file handling and positive and negative EUnit tests. Only the exercised behavior is covered.

## Project validation

- Run pwsh -NoProfile -File tools/validate.ps1 -Part All -TestRuntimeVersion 10.0.11 with redirected input. [Initial run](regression/receipt.json) took 2,739.090 seconds. The full managed harness passed [10,718 unique tests](regression/full-managed.json) with no retakes. The first process then stopped during native catalog preparation when the Python launcher resolved to the Windows Store alias. [Original error](regression/stderr.log) and [full output](regression/stdout.log.gz).
- The [continuation](regression/catalog-continuation/run.ps1) checks the same HEAD, passing report hash and precise failure boundary. The child environment selects Python 3.12.3 and the pinned SDK. No permanent PATH changes. The remaining validate.ps1 steps from Catalog onward passed in [540.961 seconds](regression/catalog-continuation/receipt.json). The CLI, packages and hybrid checks ran locally. No package was published. [Catalog comparison](regression/catalog-continuation/catalog-comparison.json) covered 1,321 of 1,321 cases and 9 of 9 native outcomes. [Async validation](regression/catalog-continuation/async-completion.json), [integration results](regression/integration-results.json) and [continuation output](regression/catalog-continuation/stdout.log.gz).
- [Report digests](regression/digests.json) preserve both stdout streams and identical readiness output from the built and installed CLIs. After the gate the [updated readiness](readiness-result.json) uses the current managed results and the immutable Part 2071 comparison. [All 21 registered modules](registry.json) have zero registration delta. 733 registered MFAs include 180 verified, 514 needing verification and 39 known differences.

## Next release paths

The scout took the 48 smallest remaining paths by installed size and path from the union of the Part 2077 historical witness lists after excluding the twelve. [Manifest](diagnosis/frontier.txt), [timing](diagnosis/receipt.json), [whole-file digests](diagnosis/byte-check.json) and [opcode ranking](diagnosis/rank.terms). All previously different paths in this selection still differ. No new matches or losses. The reference disassembly cache is keyed by file bytes, VM, disassembler and evaluator. No compilation result cache was used.

The [first-difference list](diagnosis/differences.tsv) and [groups](diagnosis/groups.json) cover 338 differing, missing or extra entries against 645 reference functions. These are symptoms. Start with frame placement and liveness before renumbering slots. 81 first differences show excess slots in 37 modules and 71 involve allocation position in 31. Thirteen more require map checks before allocation in seven modules. Compare guard failure paths and map extraction order before applying beam_trim.

Two isolated experiments outside the frozen compiler used the [six paths](diagnosis/probe/affected.txt). The first build redirected project references as well as the compiler output and [failed](diagnosis/probe/isolated-build.log). Restoring the unchanged dependency reference assemblies to the isolated output fixed the build. [Last use](diagnosis/probe/promote/receipt.json) in 5.268 seconds and [nested projection](diagnosis/probe/nested/receipt.json) in 4.798 seconds both measured 0 Equal, 6 Different, 0 Unsupported, 0 SourceRejected and no gains or losses. Only tftp_sup changed. The latter matched the normalized unique_name/1 body, leaving five differing functions. The two candidate diffs are diagnostic only, with no native execution or production adoption. Include failure-edge regression cases before integration.
