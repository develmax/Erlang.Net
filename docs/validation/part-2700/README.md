Two independent branches used Part 2700. The managed OTP record follows. The [parallel main record](main.md) covers the embedding work and its own checks.

# Part 2700 — Managed and BEAM contracts

Windows x64, OTP 29.2.1, ERTS 17.1.4. Local base 89eb71df9. Compared the runtime and audit sources with main 7b5ecd59b. SDK 10.0.404 was invoked outside the checkout because the exact 10.0.400 SDK was unavailable.

Run [validate-managed-contracts.ps1](../../../tools/validate-managed-contracts.ps1) with the official installation. The [manifest](contracts.json) binds the [cases](cases.etf) to one capture. The [report](report.json) includes independent results, runtime identities, fixture flags and an inventory. Metadata exports are excluded. Historical status is informational. No semantic status was promoted.

| Check | Local outcome |
| --- | --- |
| Release build of Erlang.OtpUpdateAudit | Zero warnings and errors on the clean output build |
| 31 modules selected individually on each backend | 62 starts, 1,612 matching exports on each route |
| 79 cases over 65 distinct MFAs | 158 matching values or exception class/reason pairs. Replay passed |
| erlang | Both routes match 268 ERTS builtin signatures. Changed source filename in the image refused at min/2 |
| records | All eight exports and two invalid inputs checked |
| persistent_term | Seven exports and eleven sequential operations including put_new, conflict and deletion |
| ordsets | All 21 functions sampled, including external callbacks. Physical map order remains open |
| Standard audit and verify.escript | [14 samples and 31 export sets](exports.json) passed. Removing lists:sort/1 gave [exit 1](missing-export.json) |
| --check-startup with the comparison-cases.escript fixtures | Incomplete init and missing dependency controls passed |
| [Raw bindings](pins.json) | 2,281 MFA source guards and 295 native bindings passed using the worktree plus Git blobs for sparse paths |

[Original startup errors](initial-failures.json) show min/2 and then apply/3 after an experimental min/max-only correction. The first callback capture rejected external funs under the plain ETF decoder. Each runtime now imports its own capture. The standard cmp_term/4 matrix still compares exact values separately. The new deterministic map probe uses full ordering. The known EqOnly sign variation is unresolved.

The report covers the target module with selected mixed dependencies. It does not establish an independent full OTP boot. error_logger uses a temporary named table in each runtime. No exhaustive comparison of stacks, effects, scheduler behavior or supported platforms was performed. Full solution regression, readiness CLI regeneration and CI remain pending.
