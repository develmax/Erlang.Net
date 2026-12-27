Two independent branches used Part 2701. The managed OTP record follows. The [parallel main record](main.md) covers the embedding work and its own checks.

# Part 2701 — Managed orddict, base64 and OTP contract replay

Windows x64, OTP 29.2.1, ERTS 17.1.4. Source baseline 6c3c93a67d57d665c2fe204fcf587cb22eaf328f. SDK 10.0.404 from the parent directory because the exact 10.0.400 SDK was unavailable.

## Paired checks

Run [validate-managed-contracts.ps1](../../../tools/validate-managed-contracts.ps1) in PowerShell 7 with -Installation pointing to the official installation. The [manifest](contracts.json) binds the [input and expected outcomes](cases.etf) to the image hashes. The [report](report.json) retains both executions and all 1,646 ledger lookups. See the [module breakdown](coverage.md).

Each route selects one target with explicit dependencies. This checks the target, not a complete independent application boot. The error_logger fixture still supplies ac_tab. The original proplists path needs sets and maps. Without sets the get_keys case raised undef. Across separate ERTS processes the same atom keys appeared in different orders. Only successful get_keys/1 and from_map/1 results allow permutations, preserving exact types, duplicates and both raw values.

- orddict adds 21 exports. 957 probes per backend include numeric equivalence, callbacks, malformed tails, duplicate keys, updates and merges.
- base64 adds 13 exports. 550 probes per backend exercise binary/list inputs, both alphabets, optional padding, MIME noise, whitespace, format_error and invalid inputs.
- All 338 sampled signatures include at least one observation. Some have only an error case, including binary:compile_pattern/1. Passing calls do not establish exhaustive values, stacks, scheduling, side effects, resource limits or portability.
- The default 745-entry registry and the selectable inventory overlap by 700 signatures. No new verified status was assigned.

## Native ordering

Run [validate-ordsets-flatmaps.ps1](../../../tools/validate-ordsets-flatmaps.ps1) with the same -Installation in an x64 MSVC developer shell. It verifies the frozen test archive, rebuilds the native producer, observer and runtime probe, and compares deterministic ETF bytes. [Results](ordsets.json) cover 21 APIs on eight layouts per backend, including all 60 formerly divergent rows. This checks complete outcomes under deterministic encoding, not arbitrary in-memory key iteration order. The shared term ordering changes were already present. Fifteen known discrepancies return to pending verification. All earlier evidence is retained.

## Gate status

[Source bindings](pins.json) were validated separately. Readiness was regenerated against the last passed 10,746-test snapshot from Part 2649, retaining the Part 2636 comparison. That count is historical. The current full test run began before base64 was added. It encountered a Jaro timeout and missing OTP provider metadata in DETS. After supplying the official 29.2.1 metadata, both DETS public-contract groups passed on retry. The Jaro timeout recurred. Full regression and CI remain open.
