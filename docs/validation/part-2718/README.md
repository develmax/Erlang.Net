# Part 2718 — Local proc_lib crash report heap ownership

The 28 [Part 2717 cases](../part-2717/README.md) include four normal returns and 24 reports. The 14 direct wake and hibernate reports formerly observed an empty arena. A scoped process frame now retains the exception tuple across asynchronous report construction. The logger receives the original tuple. Returning the heap copy to the filter caused ProcessTermSequence reads to fail after child retirement in an intermediate build.

[Observed fields](fields.json) match the archived OTP 29.2.1 reference for all exits, layouts and heap sizes. Each PID is checked against the corresponding local child. Both stack_size and reductions differ in all 24 reports. ProcessContext.PhysicalMemory counts reserved BEAM words, and the managed paths use CLR calls. Reserving extra words solely to match stack_size would also change heap_size. No counter overrides were added.

## Regression

Follow the [existing replay](../part-2717/replay.py) with the updated Release test output. Then run:

    py -3 docs/validation/part-2718/check.py artifacts/proc-lib-report-replay/fields.json

The check rejects the old output at zero-based case 12. The comparison reads logger events after child exit. The same four exact groups as Part 2717 passed 120 cases each with the updated managed Stdlib DLL (SHA-256 A4D258ADB9F3B4E4B08EABEAF2B285F6DCD0381FAEACB34F2AE72DAD83238766) and Runtime DLL (SHA-256 C7AD0C85183B0D803D557A23FD15BC27D90EBEA65212216DF8A0F943DAD08F5C) in a copy of the previous test output. Windows x64, SDK 10.0.405 invoked from the parent directory, runtime 10.0.11. The bundled proc_lib.erl hash matches Part 2717. A fresh OTP 29.2.1 capture reproduced both archived ETF files byte for byte. The full suite remains pending.

## Heap policy at spawn

ProcessDictionary opens a frame during construction. The context must receive the resolved minimum heap and binary heap sizes before that happens. With a system minimum of 500, OTP rounds to 610 words. Before the constructor fix the first slab still held 233 words. All 24 reports now agree on 610. This probe checks the ordinary heap only.

    py -3 docs/validation/part-2718/minimum.py ESCRIPT RELEASE_DIRECTORY DOTNET

Use the pinned OTP 29.2.1 escript executable. This runs both sides with the same setting in isolated runtimes. The checker validates the complete OTP reference against the default capture with only the expected heap size changed.
