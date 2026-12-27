# Core Erlang traversal and pattern analysis

The [replay](../../../../tools/Validation/Erlang.CoreUtilitiesCompatibility/README.md) exercises two independent C# modules in the managed OTP assembly. This snapshot used a development worktree based on 231183859 with the managed-only, collection, graph, SOFS and Core Erlang proposals applied. Source and binary inputs use OTP 29.2.1 at 6c3c93a67d57d665c2fe204fcf587cb22eaf328f.

## Reproduce

Run from the repository root with PowerShell 7.4+, SDK 10.0.400 and the matching OTP installation. Set `$OracleBin` to its bin directory.

```powershell
& ./docs/validation/part-2748/core-utilities/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -WithTests
```

The script compares vendored source blobs with the Git tag. It reads the upstream test fixtures through Git and checks their SHA-256 digests. [Results](results.json) include direct imports, API names, per-MFA counts, owner assemblies, helper images and the isolated assembly list. Allocation statistics, assembly identities and timing may vary on another build.

| Module | Public MFAs | Imports | Managed | Original BEAM | Isolated C# | Exception stacks per run | Nonempty callback logs per run |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| cerl_trees | 12 | 125 | 3,817 | 3,817 | 3,817 | 1,866 | 1,620 |
| cerl_clauses | 7 | 21 | 3,402 | 3,402 | 3,402 | 765 | 0 |

Every public non-metadata MFA has both successful and failing observations. All three modes replay the same observations against OTP. They compare returned terms, exception classes, reasons, source frames up to depth 32 and ordered callback effects. The strict modes assert that no BEAM operation occurred. The isolated output excludes the interpreter, BEAM files and pinned images. Its process runs with the Erlang environment and PATH cleared. The focused host run includes 43 cases covering these modules and their predecessors.

## Observed differences

An initial oracle wrapper attributed its own entry to guest errors. Removing the external wrapper from the oracle trace corrected 420 comparisons that also affected the original BEAM lane. The first 1,770 observations then exposed 25 actual Managed stack differences. Values, classes, reasons and callback effects already matched. Nine tail calls retained an extra wrapper after a callback threw. Sixteen failures in the pre-visit callback lost a distinct non-tail `mapfold/4` frame at line 405. The implementation records an empty tail stack when required and distinguishes the two continuation sites. The [before and after reports](tree-regression.json) use the same fixture. Stacks improved from 395 of 420 to 420 of 420. That fixture is an exact prefix of the final capture.

Compiling the full source of `sys_core_fold` with helper exports enabled exposed a separate [BEAM admission failure](frame-regression.json). In `opt_lc_body_1/3` a frame of four slots and a frame of three after `trim` branch to an atom move into X0 followed by the line marker and `call_ext_last erlang:throw/1`. The earlier validator rejected the move. The new rule admits a single atom into X0 before a proven non-returning unary import, with only line annotations intervening. It preserves the separate root checks for each frame size and the prohibition on protected joins. Three positive and fourteen negative instruction variants check the boundary. The earlier diagnostic used source paths in the compiled image. The reproducible helper now uses deterministic filenames. The earlier validator also rejected that image at the same instruction.

## Connected checks

The unchanged `compile_SUITE:undo_var_translation/1` helper produced four matching results using managed tree traversal. Twelve calls into the full `sys_core_fold` fixture exercise clause selection via `will_match/2`, `case_will_var_match/1`, `case_opt_nomatch/3` and `case_opt_lit/2`. The fixture changes the module attribute to avoid replacing the running compiler. The record pattern and tuple input are from unoptimized Core for the original `native_record_SUITE:type_opt_ccc/2`. Two additional calls follow both paths to the shared exception and match `throw:impossible` at line 2265. The script checks the actual disassembly. All 18 helper invocations use BEAM callers. Coverage is limited to these calls and the captured cases.

## Imports and reuse

The original traversal imports 115 cerl, six erlang, three ordsets and one lists functions. Clause analysis imports 16 cerl, four erlang and one lists functions. The managed paths retain explicit owner selection for these dependencies. The runtime supplies shared terms, scheduling, callable functions and exception frames. Existing compiler pass translations remain outside this path.

The original `cerl_trees.erl` and `cerl_clauses.erl` credit Richard Carlsson (1999–2002) and Ericsson AB (2010–2026). The C# translations retain those notices under Apache-2.0. The compiler inputs, headers and test fixtures remain upstream works under Apache-2.0. No new third-party library is required.
