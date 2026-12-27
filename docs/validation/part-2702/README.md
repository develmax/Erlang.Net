Two independent branches used Part 2702. The managed OTP record follows. The [parallel main record](main.md) covers the embedding work and its own checks.

# Part 2702 — Harness deadline and negative controls

Windows x64 with OTP 29.2.1. [The initial retry](initial-retry.json) preserves the partial report with the machine-specific exception stack removed. All four public and upstream DETS groups passed after the official provider metadata was supplied. The BEAM Jaro case hit the outer harness timeout at 15,489 ms. The previous 15 s default was shorter than the worker's 30 s result deadline. The harness now uses the actor budget plus the existing setup and cleanup allowance. Worker reply, monitor and actor deadlines are unchanged.

The Release test project rebuilt without warnings or errors. [Both Jaro checks](jaro.json) passed under the updated harness. The BEAM observation of 9,038 ms also fits the old outer budget. This run confirms correctness on these samples, not stress reliability. Use --case with both exact test names in the JSON to repeat. The broader run began on the previous build and is not acceptance evidence for this change.

[Negative control](control.escript) takes the Part 2701 snapshot directory and an empty output directory. It replaces a float key with an integer and duplicates one pair, then recomputes the capture hash. Replay the resulting directory with --contracts. [Mismatch extract](negative.json) contains the expected two failing backend groups, four differing results and no other failures. Original reference inputs are unchanged.
