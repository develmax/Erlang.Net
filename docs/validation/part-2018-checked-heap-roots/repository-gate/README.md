# Part 2018 — Whole-project validation on the frozen tree

The validator ran on executable and source-provenance tree `398c1c0e45e5b931c84cbad4eb4a18d2c6cd336c` derived from merged PR 143. It used SDK 10.0.400, runtime 10.0.11 and the pinned OTP 29.1.1 Windows installation. The initial run completed the build and both initial managed library checks. It stopped after 291 seconds when the working directory lacked the reference admission descriptor.

The retake added the verified admission descriptor and resumed after the three completed operations. The remaining library checks and the repository layout check completed before the full managed harness. The harness ran all 10,716 cases and passed 10,715. Its single failure was the checked-pair layout test. The validator stopped before producing fresh readiness or approving the subsequent integration checks.

[Initial error](initial-failure.log) · [initial receipt](receipt.json) · [resume receipt](resume-receipt.json) · [managed failure](managed-failure.log) · [artifact hashes](archive-identity.json).

Part 2023 restores the same case and retains the initialized-root control. It records its own limited verification and keeps the connected whole-project validation separate. [Corrective package](../../part-2023-checked-pair-schedule/README.md).
