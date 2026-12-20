# Contributing to Erlang.Net

A useful first contribution is a small Erlang module that behaves differently on Erlang.Net and the [pinned Erlang/OTP release](reference-baseline.json). A reproducible report helps even if you have no fix yet. Documentation corrections and smaller examples are welcome too.

## Report a problem

Search [existing issues](https://github.com/develmax/Erlang.Net/issues) and [known differences](docs/semantic-differences.md) first. For a new report, include the following.

- Give the Git commit, OS, architecture, .NET SDK and OTP version.
- Include the smallest source and exact commands that reproduce the behavior. Remove credentials, private paths and unrelated logs.
- Identify the failing step. Did compilation fail, did the loader refuse the module, or did a call return the wrong term?
- Give expected and actual results, including the exception class and reason when relevant. Say whether you observed the reference result yourself.

For example, the [quick start](README.md#quick-start) calls `answer:value/0` through two paths. If only one fails, mention which one and whether each output file was created. A byte comparison answers a different question from a function call.

## Prepare a patch

Start a branch from an up-to-date `main` in your fork or checkout. Read [AGENTS.md](AGENTS.md) for repository rules and the [project layout](docs/project-layout.md) for source locations. Keep unrelated formatting, generated build outputs and local SDK overrides out of the patch.

| Change | Evidence to include |
| --- | --- |
| Documentation | Check relative links and run any changed example from its stated working directory. |
| Compiler | Add a small fixture and check the affected output. For rejected inputs, record the diagnostic and whether a file was written. |
| Runtime or OTP library | Add a permanent regression case in the [test harness](docs/TEST_LAYOUT.md). Identify the module, function, arity and selected backend. Compare against the pinned OTP release when available. |

For a library with both original BEAM and managed C# implementations, exercise both where applicable. Record any untested path. See [runtime selection](docs/RUNTIME_LIBRARY_SELECTION.md) and [compatibility](docs/COMPATIBILITY.md).

## Build and validate

Use the exact SDK in [global.json](global.json) and run these commands from the checkout root in PowerShell.

```powershell
dotnet --version
dotnet build Erlang.Net.slnx -m:1
dotnet run --project tests/Erlang.Tests --no-build -- artifacts/tests.json
```

The tests run as an executable. Check the exit code and the JSON report. A successful `dotnet test` alone does not establish that these assertions ran.

During development, run the relevant checks from the [validation policy](docs/engineering/BATCHED_VALIDATION_POLICY.md). The broader project validation entry point is `pwsh -File tools/validate.ps1`. For cross-runtime comparisons follow the [differential runner setup](tools/Validation/differential/README.md). Record missing prerequisites and skipped checks explicitly.

## Reuse code responsibly

Original Erlang.Net code is licensed under the [Apache License 2.0](LICENSE). Unless explicitly stated otherwise, contributions intentionally submitted for inclusion are covered by section 5 of that license. Only submit material you have the right to contribute. The [third-party notices](licenses/README.md) apply to their respective components. See the [license audit](docs/license-audit.md) before importing source or proposing a dependency.

- Use the tag and commit in the reference baseline. Keep the reference checkout unchanged.
- For OTP adaptations, preserve copyright and license notices, identify modifications and record the upstream file, revision, routines and limitations in the [port register](docs/OTP-PORTS.md).
- Document new dependencies, alternatives considered and license evidence in [dependency decisions](docs/dependency-decisions.md). Flag unclear provenance before including code.

## Open a pull request

Target `main`. Explain the previous behavior, the change and its limits. Link the issue if one exists. List commands, results, environment and remaining gaps. Separate local results from hosted CI and historical reports.

Follow the [changelog index](CHANGELOG.md) and [entry template](docs/changelog-entry-template.md). Add the next dated part to the active volume, starting a new volume if the entry would exceed the size or line limit. Update the affected status pages. For changes to exported functions, follow the readiness instructions in AGENTS.md and distinguish registration from tested behavior.

After pushing fixes, check the latest commit's CI and review comments. Explain how each finding was addressed or why it does not apply.
