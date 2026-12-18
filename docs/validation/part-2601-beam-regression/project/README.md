# Part 2601 validation record

Local Windows project validation started on b5e3c47ac7f7a86c26f651952f93a6232698384a using SDK 10.0.400 and runtime 10.0.11. The staged CI and mailbox harness changes were made after the affected local tests. See [focused reruns and uncached release comparison](../README.md). The compiler source stayed unchanged. The [hosted project checks](https://github.com/develmax/Erlang.Net/actions/runs/50217554467) and [four separate release jobs](https://github.com/develmax/Erlang.Net/actions/runs/50217554582) passed on b14b01523311c57cb003c85be3197675ea455c39. Partition counts were 340, 341, 343 and 342. No missing paths or mismatched files.

- [Initial run](initial.json) of pwsh -File tools/validate.ps1 -TestRuntimeVersion 10.0.11 passed [10,734 tests](full-managed.json) before the [Python launcher failure](python-failure.txt).
- With Python 3.12 first in the process path, [catalog continuation](catalog.json) passed 1,321/1,321 and encountered [two workers instead of one](worker-failure.txt). The local ERL_FLAGS override conflicted with the fixture's +A 1.
- [Resumed](resumed.json) with ERL_FLAGS unset and the same package manifest. The strict async comparison and physical negative fences passed. Readiness, tooling, incremental build, disabled preprocessing, clean build and packages through Transport ran before [disk exhaustion](space.txt) at Network.
- [Remaining package checks](packages.json) resumed at Network using the same validation script bodies with scratch paths, copied feed and consumer directories on D. [Integration results](integration-results.json) include the consumer and installed CLI. This is a connected run with targeted recoveries. The successful final process exit alone covers only that continuation.

Readiness compares against Part 2595. No registered MFA changes. The BEAM gate compares full files and hashes. No additional module behavior tests are inferred from the hashes.
