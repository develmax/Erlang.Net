# Part 2044 — Give source-pass inlining the full ETS backend

The managed source-pass host selects the existing managed ETS library. The pinned Core inliner uses private ETS tables to manage operand flags, with lookup, insertion and counter updates in the same linked worker. The host now uses the common ETS implementation and its existing startup registration.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected | CompilerError |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Managed source passes | 2 | 1 | 0 | 0 | 0 | 1 |

The explicit candidate run takes 72.115 seconds after setup. The 3,536-byte httpd_esi image remains exact and reproduces six header observations in Windows ERTS. The original beam_utils worker canceled the caller. The isolated error-return instrumentation first identifies missing ets:update_counter/3. With that dependency installed it identifies rand:export_seed/0 in the pinned rec_env pass. The pinned rand source compiles into the expanded C# provider and its clean retake continues separately. [Scope](candidate-modules.txt) · [comparison](candidate.json) · [timings](candidate.json.timings.json) · [native control](httpd-esi-native.terms) · [first worker error](inline-diagnostic.json) · [next dependency error](inline-after-ets.json).

The permanent source-pass fixture now performs the same decrement on a private ETS table. It fails with undef on the parent compiler. All three selected checks pass with the candidate, including the existing layout controls. Post-build layout changes are whitespace. [Parent failure](fixture-parent.log) · [managed cases](focused.json) · [identity](identity.json).

## Frozen Part 2039 repository gate

The initial All run on 29f3af1fdb817fc66ad9a4c5c40e349ef41c9db1 passes 10,716 managed tests. It stops at the catalog driver build because Python resolves to the Windows Store alias. The targeted resume builds the driver with Python 3.12. Its first execution cannot start the pinned driver host and records the pipe cancellation. Setting both process-local DOTNET_ROOT variables to the pinned SDK directory lets the same package prepare all 1,321 catalog images, reproduce all nine native outcomes and complete cleanup. The async comparison and remaining tooling, package, consumer and readiness checks pass. The resume reuses the original managed results. It does not provide whole-project evidence for the later source-pass changes. [Original receipt](repository-gate/receipt.json) · [managed report](repository-gate/tests.json) · [initial catalog error](repository-gate/initial-catalog.json) · [recovered catalog](repository-gate/catalog-recovered.json) · [async report](repository-gate/async-completion.json) · [completed checks](repository-gate/integration-results.json).
