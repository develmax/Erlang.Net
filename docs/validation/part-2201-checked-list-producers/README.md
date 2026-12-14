# Part 2201 — Checked list producers and deferred record arguments

Base 40cc5e1db38a3473e04ab5bb19b8b3e7fb2f345a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 68A0EBFD661E3DE76C214A617118CB0AC78B8CCD1EF1FEBC1321358EF152CDB0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2200 parent](initial/baseline/report.json) | 22 | 26 | 0 | 0 | 22.787 |
| [Before failure ordering](initial/package/report.json) | 22 | 26 | 0 | 0 | 23.938 |
| [Fresh candidates](package/byte-check.json) | 23 | 25 | 0 | 0 | 22.846 |
| [Fresh controls](controls/byte-check.json) | 286 | 0 | 0 | 0 | 43.476 |

Independent whole-file reads confirm 309 equal and 25 different across 334 distinct paths on one compiler. edoc_doclet joins the previous matches. No losses in this scope. The other 1,032 paths, including 516 controls from Part 2200, were outside this run. The candidate lane and two control workers used separate outputs, explicit lists and no compilation cache.

The [normalized instructions](delta.json) rose from 1101 to 1120 of 1649 reference functions, 0 lost. [First differences](differences.tsv) and [ranked causes](groups.json) retain prior diagnostic categories. Reference disassembly was reused. [Older priority data](census-priority.json) describes 515 additional different paths in the Part 2159 census, excluding the current 48 and earlier 802 controls. The [grouping](historical-groups.json) preserves the historical first differences by module and function. merl_transform was separately rejected.

The [first attempt](a-functions.json) matched 35 of 36 functions. The OTP dcg, da, dblk and dprecg listings show the intervening copy before beam_block sorts stack loads. Scheduling that copy first restored [36 of 36](before-stubs-functions.json) but left an AtU8 difference at offset 1085 of the file. Sorting implicit and lifted failure stubs together fixed AtU8, Code, LocT, FunT and Attr. [Final instruction proof](final-functions.json).

[Windows ERTS](native/results.json) loaded and exercised six pairs in isolated VMs. The release probe checks rejection of an invalid doclet command. Independent modules exercise two-sided failure ordering, invalid records, improper lists, checked alternatives, closures, effect order, thrown values and wrong predicates. Matching probes do not establish complete library behavior. Normalized instructions of synthetic modules still differ, including their source paths.

The [first parent](initial/parent-focused.json) and [stub parent](stub-parent/parent-focused.json) fail their new tests. The [initial checks](initial/selected-tests.txt) passed 819/819. After changing only failure ordering, [focused checks](selected-tests.txt) passed 46/46. Preserved CS0136 and the initial source-plan insertion error. The fixture diagnostic initially searched for application.ref among independent fixtures. Restricting that reader to paired fixture files fixed the lookup. Source admission, layout and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. Fresh final acceptance is pending.
