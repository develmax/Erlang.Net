# Part 2690 — Original Jaro worker

[Previous Windows shard](https://github.com/develmax/Erlang.Net/actions/runs/51507039752/job/159179154223) reported worker_timeout inside the BEAM observer after the independent host wait was extended. The [observer](../../../tests/Erlang.Tests/Resources/StringBackend/string_port_cases.erl) has its own 10000 ms receive. The [stress fixture](../../../tools/Validation/Erlang.StringCompatibility/string_audit_jaro.erl) uses two 16384-byte binaries.

For that original case only, call erlang:spawn_monitor/3 on the same exported worker/3. Require its exact PID-tagged reply and matching normal DOWN. Wait up to 30 seconds for the result, kill on timeout, keep the 10 second settlement limit and allow five seconds of outer scheduling margin. The host actor is private to this test. Any unexpected message fails the test. No automatic retry or change to expected data.

The local Windows SDK 10.0.404 isolated Debug test build passed with zero warnings and errors. Both cases from [the focused command](../part-2688/README.md) passed in a single process with the default BEAM build. An exploratory optimized interpreter build was not retained. Erlang.Style --check reported zero files requiring formatting on the focused copy. Full CI remains required.
