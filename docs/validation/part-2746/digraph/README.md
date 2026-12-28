# Managed digraph, digraph_utils and ETS traversal order

The isolated changes target OTP 29.2.1 at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. The Release test binary was built with SDK 10.0.400 on Windows. The proposal used base `23118385`, the managed-only startup guard and the selectable `sets` proposal. Assembly hashes describe this build only. The production and integration builds can have different hashes.

## Contracts

The graph exports are explicitly selectable. A managed `digraph` requires `erlang`, `ets`, `lists` and `queue`. A managed `digraph_utils` requires `digraph`, `erlang`, `ets`, `lists` and `sets`. These dependencies must be declared and selected. Startup rejects omissions. The default registry does not acquire either graph library. The original images are retained. A caller can choose each backend independently. All four graph selections reported the expected export sets, backend, identity and absence of registry imports.

The graph uses three real ETS tables with the caller as owner. Paths and cycles, edge identifiers, destructive deletion, strongly connected components, traversals, trees and condensation follow the two retained stdlib sources. The checked-in `capture.escript` regenerates 15 scenarios covering all 34 + 18 public signatures. Each route returned the same 80,587-byte ETF as the fresh OTP run. This includes 850 successful operations and 104 exception triples with the original direct-call stack. A monitored process invokes a failing MFA directly so the reference has no test runner frames.

- 821 successes compare the raw result. All traversal witnesses in these cases keep their original order.
- 19 returned graph handles check three distinct references, table ownership, names, types, protections, sizes and cyclicity. Reference identities remain VM-local.
- Six `info/1` observations check a positive memory value equal to the three independently queried ETS memory totals. Absolute memory footprints differ between implementations.
- Four lists with unspecified ordering use sorted comparison, preserving duplicates. These comprise two condensation vertex lists and two generated edge name lists. The original BEAM on this runtime also gave a different order for these compound keys. No claim is made about arbitrary hash enumeration outside the tested cases.

## ETS regression

Before the changes, the retained graph BEAM on .NET passed 20 of 21 suite calls. `digraph_utils_SUITE:traversals/1` at line 272 returned `[a,b,c,d,e,1,2,0]` where OTP expected `[a,b,c,d,e,0,1,2]`. Aligning the matching direction exposed another mismatch at line 275 involving the order of colliding keys `x` and `y`.

The hash table now appends new colliding key groups, preserves the position of set rows replaced in a batch and uses the existing cursor scan for unchunked selection. OTP's `erts/emulator/beam/erl_db_hash.c` provides the reference for insertion and prepending matching rows. The ordered-set path retains its ascending and descending result directions. Additional paired cases cover batch replacement and a multi-clause bound-key scan. The generated `ets_traversal_order.etf` has 328 raw observations on 24 tables spanning set, bag, duplicate_bag and ordered_set. It compares individual and batch insertion, lookup, first/next, match, match_object, select and select_reverse, including chunked and unchunked forms.

## Results

- `paired.json` records the original source and BEAM checks, linked Release input hashes and four route results. `ManagedGraph` uses managed digraph and original digraph_utils. `ManagedUtils` is the converse.
- `suite.etf` is the fresh OTP result of executing 21 official test calls. The pinned `all/0` and group order include 12 calls in digraph_SUITE and nine in digraph_utils_SUITE. The first suite repeats `vertex_names/1`. OTP and all four linked routes returned 21 successes with the same 406 bytes. These are direct test function calls with suite/group setup and cleanup. They do not exercise the Common Test controller. The suites themselves are original BEAM. Only their diagnostic `io` image allows explicit registry imports.
- `managed.json` records a separate six-project production build with original OTP source directories, BEAM images and the BEAM engine project absent. It runs the graph and ETS cases with an empty executable search path and no ERL settings. The executable checks the engine, original images and pinned OTP resources are absent. The managed runtime guard checks startup and completed execution. `Erlang.Beam.Format` remains the term and file format dependency.
- `results.json` lists all 131 matching catalog cases from this isolated build. All passed. The first run lacked `artifacts/library376-official-compiler/official-admission.json` for `runtime/typed-store600/regex-ets-source-header-drop` at `tests/Erlang.Tests/Runtime/Native/Regex/RegexNativeAccess.cs:12`. The final build passed 130 cases first. The last case passed separately with a byte-identical official admission and its original verified execution manifest. Neither receipt was edited.

These results are scoped to the selected contracts and suites. They leave the existing broad compatibility and admission labels unchanged.

## Replay

Run from the repository root. Supply a fresh Release output directory, an SDK 10.0.400 dotnet executable, an installed OTP 29.2.1 tree and a Git repository containing the matching source tag. The commands use Windows `erlc.exe` and `escript.exe`. The scripts create fresh artifact directories and preserve the current Release output.

```powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
$evidence = '<directory containing this README>'
& $sdk build tests/Erlang.Tests/Erlang.Tests.csproj -m:1 -c Release -p:UseSharedCompilation=false -p:NuGetAudit=false -o $release
python "$evidence/run.py" $release $sdk $otp $otpGit
python "$evidence/strip.py" artifacts/graph-source-only
python "$evidence/managed.py" $sdk "$otp/bin/escript.exe" $noOriginalTargets artifacts/graph-source-only
```

The guard targets file is the managed-only `NoOriginal.targets` with its hash in `managed.json`. The two fixture generators are in `tools/Validation/Erlang.DigraphCompatibility`. Both scripts verify the fresh OTP observations against the embedded test data. To replay the catalog groups use the names in `results.json` with one `--case` argument per name. The separate regex case requires the existing official release admission.
