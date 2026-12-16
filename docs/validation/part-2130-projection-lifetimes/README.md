# Part 2130 — Projection lifetimes, monitored loops and map heads

Base b28c3d0f31b3b5c26d5c129612e9b2b226f1a7ec. Pinned Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Local direct C# emitter SHA-256 CC6FC56655BA8784F7C1CF49D38712A0DBBE2B4783CE8412575D7E479D769305. SDK 10.0.400, runtime 10.0.11. Date 2026-12-13.

| Fresh compilation | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [48 previously different paths](bounds/byte-check.json) | 2 | 46 | 0 | 0 | 6.883 |
| [Previous twelve](sample/byte-check.json) | 12 | 0 | 0 | 0 | 3.650 |
| [Other controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 0.942 |

Each directory contains its manifest, BeamCorpus report, receipt and a second complete byte comparison using the physical files. The direct driver used --modules-file and --jobs 1 with isolated generated outputs, pinned headers, generated inputs and no compilation result reuse. One control, prim_eval, has an assembly input as documented by the driver. Gains over [Part 2129](../part-2129-connected-windows-gate/README.md) are tftp_sup and asn1ct_name. No losses. The scout selects 48 small images and does not represent all remaining differences in the 1,366-file release.

## Diagnosis and behavior

[Instruction delta](delta.json) uses the unchanged rank-opcode-differences.eval reader and preserved reference disassemblies. Normalized matches rose from 319 to 336 of 645 functions with 17 gained and zero lost. [Differences](differences.tsv) include missing and extra functions. [Groups](groups.json) classify 321 first differences by likely pass and include the module and function sets. Begin with the 87 frame width or heap pairs in 37 modules and 70 placement differences in 31. Check the failure routes before removing a stack root. The categories indicate symptoms and can include label differences.

[Execution](native/results.json) compared six changed release modules and a separate synthetic fixture in isolated Windows ERTS processes using one scheduler. All seven pairs loaded, passed the assertions in the adjacent eval scripts and produced identical output. Each script receives the physical file as its plain argument. The fixture reference was built with pinned erlc. Coverage includes repeated startup, selectively skipped messages, state changes, relaxed and strict generators, map mismatch and aliasing, a float boundary, exact repeated keys, logging and filter rotation. This covers selected paths only.

## Validation and limits

- Compiler and harness built using dotnet build --no-restore -m:1 with isolated output and unchanged dependency assemblies. [Focused cases](focused.json) passed 298/298. [Parent regression failure](initial/parent-focused.json) and [initial build error](initial/loop-build.log) are preserved. The bounded integer conversion now follows an interval proof.
- Earlier measurements under initial keep the first projection and map trials and the single-file receive iterations. In the exit trial 21/21 normalized functions agreed but the Code operands at offsets 1393 and 1508 lacked the lower bounds represented in Type. Keeping the comparison cut on the greater branch closed the remaining gap. FunT and Attr follow from the generated code.
- Source layout passed on changed C# files. [Focused admission](source-admission.json) and [resource plan](source-resource.json) passed after updating dependency sizes and hashes and the three workflow pins. No workflow behavior changed.
- [Readiness](readiness-result.json) uses the immutable Part 2129 full managed report as the last complete evidence and comparison baseline. No registered module changed. The connected regression was not rerun for this iteration. The next complete package requires its own gate. Full uncached release acceptance remains outstanding.
