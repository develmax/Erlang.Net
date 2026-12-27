# SOFS differential validation

Run from the repository root in PowerShell 7.4 or newer with the pinned .NET SDK and an OTP 29.2.1 checkout and installation. Choose a fresh output directory.

```powershell
$proof = 'docs/validation/part-2748/sofs'
& "$proof/run.ps1" -OtpCheckout '../otp' -OracleBin "$env:USERPROFILE/otp-review-1221/oracle/bin" -DotNet 'dotnet' -Output 'artifacts/sofs-proof' -WithTests
```

The helper exclusion file defaults to [NoOriginal.targets](../../part-2745/managed/NoOriginal.targets). The optional `-NoOriginalTargets` argument accepts another local copy. Omit `-WithTests` to skip only the focused test host. Generated ETF fixtures, build logs and detailed per-run JSON stay in the output directory.

## Scope

The [validator](../../../../tools/Validation/Erlang.SofsCompatibility/README.md) uses the installed OTP 29.2.1, ERTS 17.1.4, as the reference. Source provenance is tied to the tagged Git blobs at commit `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. [results.json](results.json) records source, suite and image digests. The `corpusByMfa` entries separate ordinary values, exceptions and callback-bearing rows for each exported function and arity. This local Windows x64 proposal run uses SDK 10.0.400. Integrated assembly identities and process measurements may differ.

- The original backend runs the unchanged BEAM images for sofs, digraph, lists and queue over the shared erlang and ETS runtime. The SOFS image imports 44 MFAs from three modules, with seven digraph, 21 erlang and 16 lists imports.
- The explicit Managed selection requires digraph, which requires selections for erlang, ets, lists and queue. The C# port uses the runtime term comparator, Erlang terms and explicit sorted merges. It retains the winning integer or floating representative for equal numeric keys. Common .NET set operations alone would not reproduce the nested type rules, OTP record layout, callback probes or precise exception continuations. No new package or external implementation was introduced.
- The strict startup option is active before initialization. The validator checks the registered owner for all 83 non-metadata exports and calls the sticky guard after replay. The independent isolated build excludes the BEAM interpreter, pinned helper resources and loose images, clears PATH and Erlang environment settings and retains the metadata reader. The runner checks the Windows variadic bridge against the repository digest.
- Each replay uses the same 4,385 oracle observations, including 1,853 exception stacks and 429 cases with a non-empty callback log. All 83 MFAs have ordinary returns. The 79 MFAs with exceptions exclude empty_set/0, from_external/2, is_sofs_set/1 and is_type/1, whose source clauses accept every input of the specified arity. The corpus checks exact records and type inference, nested lists and tuples, malformed payloads, numeric equality, multiway relative products, joining, restrictions, partitions, family transformations and 24 reproducible sets of operations over mixed integer and float keys. Callback checks cover type and numbered-field probes, argument order, delayed errors, wrong arities and invalid results.
- Stack records include the class and reason, names, arity or arguments, metadata and locations. All runtimes use backtrace depth 32. Local functions in exception terms are represented by their arity. The test harness frames are outside the comparison.
- The 54 graph calls compare graph contents, edge identifiers and labels, sorted neighbour lists and graph properties except memory. In each runtime the creating actor deletes graphs and checks the ETS table list before and after each operation, including a rejected cycle.
- A separate mixed test loads only the unmodified tagged sofs_SUITE helper as BEAM on Erlang.Net. It executes all 59 ordinary cases in the two groups against the Managed module and compares their results with OTP. Common Test hooks and the separate doctest are outside this check.
- The focused host includes five new checks for ownership, types and representations, callback behavior, graph rollback and concurrent use of immutable inputs, plus 17 existing collection checks. This is a partial test-host run. Process-wide allocation deltas and peak working sets include the test machinery. They do not measure the live guest heap.

## Development findings

The first 3,116-row run matched values and effects but missed 156 stack traces. The fixes preserve OTP's inlined alias and family helper names, the source line of inlined subst/3 and both the failure site and continuation for invalid non-tail callback calls. A later expansion over malformed records exposed 15 further mismatches. Ordered tuple conversion now preserves partially converted arguments, and failures in length/1, tuple_size/1 and tuple_to_list/1 retain the original BIF frame and metadata. The final corpus includes all of those cases.

These comparisons establish the listed bounded behaviors. They do not establish full compatibility for every malformed record, callback identity, allocation pattern, scheduler interleaving or resource limit.
