# Part 2213 — Entry closure lifetimes and argument order

Base e94e6091ca59cecb5177455055bf98bcf8c59ef7. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 6517A29A48A7C0D786F89D6F72CE129E316FF889708FC3A3E18159B2FF4AEFF3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2212 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 22.184 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 22.418 |
| [Fresh controls](controls/byte-check.json) | 164 | 0 | 0 | 0 | 37.353 |

Independent reads checked 212 distinct whole files. 190 match and 22 differ. No whole files gained or lost. The remaining 1,154 paths are outside this run. Selected controls include 164 modules with make_fun3 in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1197 to 1199 of 1649 reference functions, 0 lost. The two gains are diameter_reg:append/1 and ttb_et:get_returns/1. diameter_make:imports/1 now differs only in its closure index. Its parent comprehension emits another fun, shifting subsequent indices. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. The probes exercise diameter_reg:pids/0 with a private VM table, ttb_et:handler/4 with an empty collector and diameter_make:module_info/1. [Dictionary flattening](flatten/probe.eval) passed on the reference, parent and generated images. An independent program checks empty and captured environments, including a capture after a previous call. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 466/466. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
