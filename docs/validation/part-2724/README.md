# Part 2724 - Local sends from managed proc_lib callbacks

Run the stress and comparison probes from the repository root on Windows.

    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The active managed logger filter now sends each report to a live actor. The observer receives both reports in order. Passive capture remains separate. The canonical send/2 and ! bindings account for one dispatch from a managed frame and the [OTP 29.2.1 local message copy cost](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_message.c). A flat message larger than 64 words incurs one additional reduction per full 64 words, capped at a scheduler context. The size estimate samples liveness before delivery. A concurrent exit can race this check. This probe covers direct local PIDs and leaves aliases, registered names and remote recipients outside its scope.

The [send probe](../part-2722/send.escript) subtracts an empty measurement interval. All 26 comparisons passed, including lists of 32 and 33 elements. The managed callback measures after both report snapshots. The [matrix](matrix.txt) matches both heaps and inner reductions throughout. Both filters match outer reductions at minima 610 and 987.

For these growing heaps only, the comparison stops at the first collection reaching the outer size class and subtracts the 987-word control interval. This excludes later collections and cancels the cold entry cost. The 233-word passive path retains 117 then 46 words, the active path 117 then 52. At 376 the paths retain 196 and 199 words. The OTP live-word charges sum to 15, 16 and 19 respectively. The managed nonmoving sweep adds 10 in each case. Matching the timing and live roots of those collections remains open. Tracing process_info calls directly perturbs allocation and changes the 233-word result, so the comparison uses GC events alone for this calculation.

The 256-exit stress test and all 677 [focused cases](../part-2723/cases.txt) passed. Full-suite validation remains pending.
