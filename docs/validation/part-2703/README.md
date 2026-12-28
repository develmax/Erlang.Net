# Part 2703 — Annotations and POSIX messages

Windows x64, .NET SDK 10.0.405, OTP 29.2.1. Run [validate-managed-contracts.ps1](../../../tools/validate-managed-contracts.ps1) with -Installation pointing to the pinned distribution. [Manifest](contracts.json), [captured inputs and outcomes](cases.etf), [paired report](report.json), [coverage](coverage.md) and [source binding check](pins.json).

All 35 target modules started on both backends. Each route matches 1,666 exports and executes 2522 probes over 358 signatures. Dependencies can use mixed backends. The test compares values or exception class and reason. The two unordered proplists cases retain exact multiplicities. There is no whole-stack or exhaustive compatibility claim.

- erl_anno adds 19 signatures. Tests cover legacy negative lines, huge integers, column preservation, explicit and inferred end locations, Unicode, default flags, list ordering and malformed entries. The implementation reuses lists key operations.
- erl_posix_msg adds message/1. All 143 named clauses are checked against OTP plus two unknown atoms and two non-atoms. The fallback returns UTF-8 bytes as an Erlang list.

Readiness retains the historical Part 2649 full report with the Part 2636 comparison. A previous run stopped after 671 passes and 15 failures without writing a final report. [Five targeted reruns](../part-2702/README.md) subsequently passed. The remaining failures include allocator admission, port and ETS cases. No full-suite result is claimed for this build.
