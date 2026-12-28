# Core Erlang abstract syntax checks

These artifacts record one isolated development worktree at revision 231183859 with the managed-only, collection, graph and SOFS proposals applied before the C# `cerl` changes. A subsequent package run can have different assembly identities. See [execution modes](../../../../tools/Validation/Erlang.CerlCompatibility/README.md) for the ownership checks and corpus design.

## Reproduction

Run from the repository root with PowerShell 7.4+, SDK 10.0.400 and matching OTP 29.2.1 binaries. Point `$OracleBin` at the installed `bin` directory.

```powershell
& ./docs/validation/part-2748/cerl/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -WithTests
```

The script reads the exact upstream tag from Git. It verifies the source bytes of `cerl.erl`, `core_parse.hrl` and `io_lib.erl`. It checks all original imports and records the selected modules, counts and SHA-256 digests in [results.json](results.json). The capture digest identifies a specific fixture. Locally generated function identities, build IDs, allocation and working set values can vary across runs.

## Scope and regression

| Stage | Strict Managed | Exception stacks | meta/1 | meta/1 stacks |
| --- | ---: | ---: | ---: | ---: |
| Nested traversal before correction | 12,512 / 12,562 | 6,201 / 6,251 | 573 / 623 | 353 / 403 |
| Same fixture after correction | 12,562 / 12,562 | 6,251 / 6,251 | 623 / 623 | 403 / 403 |
| Final corpus | 12,572 / 12,572 | 6,258 / 6,258 | 628 / 628 | 408 / 408 |

The original 11,039 observations passed before nested malformed inputs exposed a problem. All 50 differences in the extended corpus were missing continuation frames. The caller previously compared only module, function, arity and source line. Several independent inlined traversals report the same `cerl.erl` line 4217. Each traversal now retains its call site and distinguishes the head from the continuation. The caller still coalesces an actual repeated continuation. [The diagnostic snapshots](meta-regression.json) include all 50 affected rows with the original runner's length-limited term displays and the rerun against the same capture. Ten additional checks exercise reused and distinct positions across `meta/1` and `fold_literal/1`. All 335 folding observations include 12 exception stacks.

Each of the 267 non-metadata MFAs has a successful observation. Errors exercise 155 MFAs. The original BEAM and isolated C# replays both use the final corpus. A separate mixed run compares 15 function-body checks using `core_SUITE` and 100 compiler helpers using `compile_SUITE`. The tagged tests are compiled from unchanged source with helper exports enabled. No full compiler or Common Test pass is inferred.

## Source and reuse

The original compiler sources are licensed under Apache-2.0. `cerl.erl` credits Richard Carlsson (1999–2002) and Ericsson AB (2013–2026). `core_parse.hrl` credits Ericsson AB (1999–2026). The internal literal writer follows the Unicode path of `io_lib.erl` by Ericsson AB (1996–2026). The original files and license notices remain intact. The isolated C# path reuses the existing term types, primitive registry, list functions, map updates, physical map traversal and source exception machinery. The existing compiler `Pass_cerl.cs` is a generated pass, outside the selected managed implementation. There are no extra third-party dependencies.

The original image imports 26 erlang functions, two erts_internal functions, three io_lib functions, three lists functions and one maps function. The C# module delegates actual registry calls to explicitly selected erlang and lists. An internal writer handles the three literal formatting contracts. General io_lib availability remains a separate item.
