# Part 2748 — OTP providers, process state and memory

The [Windows follow-up](ci-windows/README.md) and [guest tuple and GC follow-up](tuple-heap/README.md) cover the final PR 175 changes and the subsequent work on top of main. Their catalogs contain 11,135 and 11,141 cases respectively. Use each source verifier only at its corresponding revision.

The [Release catalog](full.json) covers 11,131 cases and the [coverage record](coverage.json) identifies its assemblies. The independent comparisons below include open failures that do not belong to that catalog. Use the [integration instructions](INTEGRATION.md) to reproduce the work.

## C# coverage

The baseline remains Windows x64 OTP 29.2.1, ERTS 17.1.4. We count each public function and arity once across the selected C# providers. The 1,321 installed images export 46,011 signatures, including 2,642 metadata functions. The denominator for direct execution is 43,369.

| Registration or selection | Part 2747 | Part 2748 | Change |
| --- | ---: | ---: | ---: |
| Applications with at least one direct registration | 5 | 25 | +20 |
| Modules with a direct registration | 54 | 190 | +136 |
| Complete nonempty export sets | 51 | 178 | +127 |
| Partial export sets | 3 | 12 | +9 |
| Original image only at the module boundary | 1,267 | 1,131 | −136 |
| Direct functions | 2,053 | 3,120 | +1,067 |
| Functions without direct registration | 41,316 | 40,249 | −1,067 |
| Modules in the successful strict startup request | 48 | 184 | +136 |

The [module list](modules.md) separates the 113 generated C# modules with 447 exports from 77 manual or host providers. Twenty-three of those manual or host providers are new and add 620 exports. The six modules outside the strict request are `io`, `code`, `dets`, `erts_debug`, `application_controller` and `erl_ddll`. The [inventory receipt](inventory.json) tracks the build and dependencies. Of 36 directories, 35 have application descriptors and 34 contain primary images. All 1,321 primary modules have packaged images. Four export metadata only.

The [runtime report](../../remaining-work/OTP_RUNTIME_INVENTORY.md) distinguishes selection, implementation and acceptance. No module or application has standalone certification for its entire OTP contract. Fourteen native entries remain unbound under catalog registration alone. The source scan found zero `NotImplementedException` markers and 13 `NotSupportedException` markers in the documented scopes. An exhaustive count of functional stubs remains unknown. The default compatibility ledger still has 180 verified entries, 24 known differences and 43,165 other unverified exports across the distribution.

## Evidence

* [Process startup and memory](process/README.md) records 110 formerly different rows across 15 signatures. The corrected 323-row output matches OTP at both worker counts on all three routes. The 216 physical samples include binary retention and zero-capacity retirement. Raw callbacks, host dictionary order, literal ownership and long wake cycles have separate controls.
* [Physical owners](runtime/README.md) include binary search scratch space, match arrays and timer schedules. Both ownership profiles match all 48 allocator threshold comparisons. The profile data identifies the specific allocation reductions and timing limits.
* [Files, compression and random state](io/README.md) covers nine linked programs and eight pure replays. These compare actual I/O requests, on-disk effects, error terms, cancellation and ownership. The timed zlib callback stays open.
* [Core Erlang and SOFS](core-utilities/integrated.json) compare 24,176 calls including 10,742 exception stacks per route. The pure build uses the explicit stripped references. The mixed suite executes 192 additional helper calls and test cases. The original [cerl](cerl/README.md), [tree and clause](core-utilities/README.md) and [SOFS](sofs/README.md) records retain the first discrepancies and coverage by export.
* [Generated C#](direct-otp/integrated.json) compares 32,792 calls including 8,441 exception stacks per route with controlled input state. The [generator](direct-otp/README.md) verifies upstream files and bodies. The [ambient graph results](direct-otp/graph-observations.json) preserve 50, 45 and 50 differences on Managed, BEAM on .NET and isolated C# respectively. The original order remains observable.
* [Fold callbacks](map-fold/README.md) retain accumulator ownership, the caller and all 82 exceptional stacks in 108 comparisons. [Trace projection](trace-projection/README.md) admits the pinned debug suite image and tests six decoders. Preparation alone does not run a suite.
* [Pending code selection](pending-nif/README.md) distinguishes staged generations during a failed open. The [fresh comparison](pending-nif/integrated.json) uses an existing regular file as a directory ancestor, precluding native library initialization. It covers commit and discard with one and two OTP schedulers.

The [development record](development.json) preserves the first three catalog failures. The initial 948-row typed debug comparison completed after the harness deadline. Its late receipt and the completed run have the same hash. A stale expectation omitted the second selected kernel export. The compiler comparison also exceeded its original deadline under load. The rebuilt platform group passed all 8,117 tests with unchanged limits. All 1,718 term cases and 1,296 tooling cases use the same Release output.

## Open work

The [signature register](../../remaining-work/divergences.json) retains all 24 inherited entries as open. The corrected startup rows include seven of those signatures. The evidence covers a subset of their acceptance criteria. Ten additional bounded corrections bring the cumulative total to 29. These ten concern eight `proc_lib` startup signatures, `maps:fold/3` and `erlang:trace/3`.

Seven additional signatures remain open on this revision. They are `erlang:hibernate/0,3`, `lists:seq/2`, `erlang:get/0`, `erlang:erase/0` and `erlang:get_keys/0,1`. The four dictionary signatures account for 610 differing calls on the same 1,635-call input. Fourteen additional graph signatures carry order observations pending equivalent atom histories. Separately, [the work queue](../../remaining-work/AUTONOMOUS_PROGRESS.md) tracks module coverage, physical resource lifetime, incomplete upstream suites and platform limitations.
