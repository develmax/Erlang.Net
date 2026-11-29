# Part 2033 Windows project regression

The frozen Part 2033 source at 1b7e0def067722a7a43d4fb982981a91e62a6ecf ran the repository validation with pinned .NET 10.0.11. Its managed phase passed 10,714 of 10,716 tests and stopped the gate. The original receipt records exit 1 after 4,482.973 seconds. Later project stages remain unverified on that head. [Start](start.json) · [receipt](receipt.json) · [original failures](original-failures.log).

The isolated Kernel startup case passes without changes on the same frozen compiler. The compiler case reproduces the reflection failure because the test calls a private helper with its old signature. The repair points the raw-byte test at the current production pass entry and retains its existing exact positive, alternate-entry, live-carrier and idempotence assertions. [Kernel retake](targeted-kernel.log) · [compiler retake](targeted-compiler.log) · [repair validation](../../part-2038-builtin-comparison-types/README.md).

Canonical readiness still uses the previously completed Part 2023 repository gate. Corpus parity is independently tracked.
