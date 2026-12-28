# Part 2746 collection validation

Run from the repository root in PowerShell 7.4 or newer. Use a Git checkout containing the OTP-29.2.1 tag, the matching installed release and the SDK selected by global.json. Choose a new output directory. The runner leaves the ETF corpora, individual JSON results and build logs there.

```powershell
$proof = 'docs/validation/part-2746/collections'
& "$proof/run.ps1" -OtpCheckout '../otp' -OracleBin "$env:USERPROFILE/otp-review-1221/oracle/bin" -DotNet 'dotnet' -Output 'artifacts/collections-proof' -WithTests
```

The default helper exclusion file is [NoOriginal.targets](../../part-2745/managed/NoOriginal.targets). Pass `-NoOriginalTargets` to use its local copy. Omit `-WithTests` to skip the separate test host. The capture, ownership checks, three replays and suite runs still execute. The interpreter replay creates a process for each row and limits its wait to eight minutes. In particular, the largest linear-hash cases can take several minutes and require several GiB of process memory. Each ordinary array_SUITE case has a fifteen-minute limit. The suite includes two 100,000-element maps and the original 20,000-element import/export case.

## Scope and measurements

[results.json](results.json) records the local Windows x64 proposal run. It includes every non-metadata export observed by OTP, each original BEAM import, input digests, selected assembly identities, process allocation and peak working-set observations, the individual suite calls and focused test names. An integrated build can produce different assembly identities and allocations. The runner checks that each exported MFA appears in the corpus and the selected registration.

| Module | Exports | Imports | Rows per replay | Exceptions per replay | Upstream calls |
| --- | ---: | ---: | ---: | ---: | ---: |
| sets | 23 | 37 | 632 | 60 | 32 |
| dict | 21 | 23 | 656 | 153 | 17 |
| gb_trees | 31 | 13 | 1,413 | 394 | 18 |
| gb_sets | 42 | 17 | 2,472 | 351 | 19 |
| array | 50 | 24 | 1,888 | 254 | 26 |
| Total | 167 | 114 | 7,061 | 1,212 | 112 |

- Each row runs on OTP 29.2.1, ERTS 17.1.4. Erlang.Net replays the same input on original BEAM, explicitly selected Managed C# with the sticky managed-only guard, and a separate managed-only build. The source comparison uses tagged Git blobs, and the original BEAM replay checks the digest of the official image. The Managed runs select only the target module. All three replays matched the recorded terms, observables and exception stacks.
- The isolated build excludes the interpreter, loose BEAM files and pinned helper resources. It clears PATH and Erlang environment settings for replay. The format reader remains present. On Windows the runner checks the native variadic bridge against the repository file before inspecting the remaining CLR resources. The isolated directory lists every shipped DLL.
- Exact output comparisons include linear-hash bucket structure, set versions, exact and numeric equality, representative choice, tree layout after insert/delete, iterator state, array cache leaves, size and offset changes, sparse holes and traversal order. Array cases include two deterministic 90-step mutation histories and indices as large as 2^75. Callback invocations are recorded in order, including effects preceding a failure. Exception checks include class, reason, the selected source frames, error metadata, source lines and the distinction between argument lists and arity. Local function identities in stack arguments and badarity reasons are represented by arity. Harness frames are excluded. The array profile sets the same backtrace depth of 32 for OTP, original BEAM and both Managed replays. The other profiles keep the default eight.
- The mixed suite run uses the unmodified tagged sets_SUITE, sets_test_lib, dict_SUITE, dict_test_lib and array_SUITE sources compiled with export_all. The target stays Managed. Helpers use BEAM, including rand and the dictionary helper's code dependency. The first 86 calls cover selected upstream bodies with bounded deterministic data and iterator sizes 16 down to 1. The remaining 26 cover every ordinary array_SUITE case with its original workload, including legacy upgrades. Common Test orchestration, doctests, property-based runs, full random ranges and unrelated backend combinations are outside this run. No PropEr, QuickCheck or Triq library was present in the oracle installation.
- Seventeen focused test-host checks cover positive selection, original collection values and errors, invalid selections, callbacks, iteration and concurrent actors sharing immutable inputs. The host report is explicitly partial.
- Allocation is the process-wide managed allocation delta over replay. Peak working set is the process high-water mark. These values include the test machinery. They do not establish Erlang process heap limits, collector behavior or performance equivalence.

The original sets image depends on lists, maps and proplists, plus shared erlang and erts_internal primitives. The original dict image uses lists and erlang. The original balanced trees use orddict or ordsets, which also use lists. The original gb_sets image calls the shared math:log/1 primitive. The original array image imports 21 erlang and three lists functions. The C# implementations use in-process collection and runtime operations. The [validation tool](../../../../tools/Validation/Erlang.HashCollectionsCompatibility/README.md) describes the individual captures and runs.

## Findings retained from development

A sets map exception originally named the wrong source closure. Dict collisions exposed missing non-tail continuations. The original dictionary batch of sixteen cases timed out. Isolating each original replay row in a separate process and reporting its index allowed the same cases to complete. Extended malformed-record cases exposed eight mismatches in gb_trees and 62 in gb_sets, including inconsistent size fields, arithmetic errors, branch continuations and delayed callback failures. The final rows include the repaired cases. One initial resource scan tried to load the native bridge as a CLR assembly. The corrected scan checks its digest separately.

Two initial array failures exposed truncation of the oracle stack when the harness callback occupied one of the eight slots. Recording the deeper trace on all three replay paths resolved both while preserving the library frames. The upstream from_orddict_test exceeded the initial three-minute suite timeout. Raising the per-case array timeout allowed the unmodified case to complete.

This evidence covers the listed inputs and does not establish full OTP compatibility or a complete repository test pass.
