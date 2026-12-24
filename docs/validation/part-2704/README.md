# Part 2704 — Compiler predicates and lifecycle metadata

Windows x64, OTP 29.2.1, .NET SDK 10.0.405. Run [validate-managed-contracts.ps1](../../../tools/validate-managed-contracts.ps1) with -Installation pointing to an official distribution including BEAM abstract code for erl_internal and otp_internal. That code supplies probe inputs independently of the managed tables. Expected results come from actual ERTS calls. Replaying the saved capture only needs the trusted repository images.

[Module coverage](coverage.md), [paired results](report.json), [capture](cases.etf), [manifest](contracts.json), [source checks](pins.json).

- erl_internal adds 14 exports. The managed implementation classifies guard BIFs, operators and types and constructs module_info and behaviour_info forms. The BEAM target explicitly includes erl_parse and lists. Tests include optional callbacks, missing module attributes, invalid arguments and arities beyond Int32.
- otp_internal adds three exports. Its ordered table follows all 170 non-default clauses in the pinned source. Wildcard arguments also match non-atoms and non-integer arities. Values include exact replacement text and version information.
- The audit executes 3470 probes on each route. It checks values or exception class and reason. Dependencies may use mixed backends. Matching signatures and individual cases do not establish complete stack, resource or semantic equivalence. The historical default registry and classifications are unchanged. Readiness retains the prior passed Part 2649 test snapshot. Full regression remains open.
