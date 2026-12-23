# Part 2675 local checks

Windows x64 with .NET 10.0.400 and the pinned OTP 29.2.1 installation.

* Ran the passive Python checks extracted from validate.yml. Initially 10 of the 13 plans failed. After refreshing the nested inputs [all 13 passed](plans.json). The [Resource529 check](resource529.json) verified 4,914 dependencies.
* Verified [5,423 raw binding rows](bindings.json) and regenerated readiness. The [process monitor snapshot](monitor-current-source.json) retains its predecessor and follows the four files moved into Runtime.Beam.
* Built the Release SDK and Visual Studio 2026 extension. Repacked the SDK, build tasks, analyzer and runtime core into a private local feed. Ran [ten analyzer checks](analysis.txt) including OTP Dialyzer confirmation, cache invalidation and publish isolation.
* The native GC manifest includes both updated register test sources. Its pinned original manifest and 28 modes are unchanged.

These checks do not claim a full remote run or native execution.

## Windows checkout regression

The Windows runner rejected the new process monitor snapshot even though local source checks passed. A checkout with core.autocrlf=true reproduced a different snapshot hash. Added a file-specific -text attribute and exported the Git index separately with core.autocrlf=true and false. In both exports all 489 digests matched (the snapshot and 488 source files).
