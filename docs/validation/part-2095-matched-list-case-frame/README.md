# Part 2095 — Retain matched lists in case continuations

Source parent `5a11c6e9bd9f0ee8d816c8f7d3bbaba4df4724f9`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `4898092BB74D2BC65F746C7B631F426F5336B98E01286A9E0CE10842835118A7`.

The direct emitter identifies eligible reconstructed cons cells inside a matched tuple or list and reuses the matched term. For a tagged tuple with a nested singleton list and an empty fallback, it checks the lists in registers. It omits the unused head read only when that binding is fresh. Success and fallback return their values to the same continuation. This uses the pinned Apache-2.0 OTP `sys_core_alias` constructor identity rule and the existing C# case and operand encoders. No dependency was added.

In `net_adm:host_file/0`, the OTP singleton tests now run in X registers. The frame shrank from three slots to one, and the reconstructed list was eliminated. The result still joins in X0 before being saved and the final return is shared, so the complete body differs. Only net_adm changed by hash. Its Code section shrank from 1,688 to 1,681 bytes against the installed 1,597. The complete file shrank from 9,908 to 9,904 bytes against the installed 9,840. The normalized `log_mf_h:read_index_file/1` body already matched before this package. [Reference](diagnostics/host-file.ref) · [Candidate](diagnostics/host-file.gen) · [Digests](physical-delta.json).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 4.3436779 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.0987931 s |

EUnit remains byte-identical. Zero whole-file matches gained or lost. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Opcode rank](rank.terms) · [All eleven remaining images](remaining.md).

Eleven selected compiler cases passed. The previous compiler reconstructs the list in the permanent regression fixture. The test includes a changed-head control and a malformed singleton. Windows ERTS loaded the changed image in a fresh VM and returned the same host list and missing-file error as the installed image. [Managed](focused.json) · [Parent failure](parent-focused.log) · [Reference behavior](host-reference.log) · [Candidate behavior](host-candidate.log).

The first register-path build failed because an unqualified pattern type resolved to the emitter method in C#. The first OTP host probe supplied one list term where host_file returns a list of consulted terms. The final build, changed-file style, thirteen focused source checks and 5,779 Resource529 source rows passed. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and full 1,366-image acceptance remain open. [Build](build.log) · [Initial build failure](diagnostics/first-register-case-build.log) · [Initial probe failure](diagnostics/host-probe-first.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
