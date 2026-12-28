# Managed proc_lib startup calls and failure paths

## Startup configuration

The [local startup checks](../../../part-2747/procstart/README.md) exercise explicit managed `erlang`, `lists` and `proc_lib`. The live event probe adds the selected `logger`, `logger_config`, `ets` and `persistent_term` providers. Use the managed and generated registrations together.

```powershell
py -3 "$modules/proclife/run.py" $hostPath $escript --strict
```

The runner verifies the OTP release, captures the oracle with one and two normal schedulers, builds explicit mixed and policy-restricted runtimes, runs all six profiles and sends each ETF result to a separate OTP verifier. The two mixed worker modes are C# and an explicitly selected `proc_events.beam` with imports limited to `erlang` and `proc_lib`. The strict profile uses the C# worker, the shared `part-2747/managed/NoOriginal.targets` and no original worker image. All runtime profiles run without an executable search path. Build outputs, logs, selected provider identities, worker hashes and results remain in the printed private directory.

## Observations and corrections

The first attempt to set logging through `logger:set_primary_config/2` stopped at `undef: logger_server:set_config/3`. This remains a separate dependency. The probe owns its logger configuration directly. An ordinary actor creates a named ETS table through `logger_config:new/1` and sets its primary level to `emergency` through `logger_config:set/3`. Its `logger:allow/2` checks require real denials for `error` and acceptance for `emergency`. The owner lives until all controller processes have completed. OTP starts with `-kernel logger_level emergency`. The checks exercise the suppressed-report branch. They do not establish logger_server or report delivery compatibility.

The first 289 rows produced 90 differences in each worker mode. There were 60 invalid timeout stacks, 20 init_fail stacks in requeued monitor messages and 10 lifecycle guard locations. The observed result ETFs for both modes had SHA-256 `6DF2863649EF85F5A8FEE89D56F28ABB7BD33CECA9B8DDBCB621AA744BE44FEA`. After those corrections both modes passed 289. Adding 34 direct parent and delivery cases exposed 20 more discrepancies per mode, with both observed result ETFs at SHA-256 `B0116E706ED3E2A4A8941460579B42C9561049071D6CCD40613E7B7D588FBAA6`. The local originals remain in `mo2744/artifacts/proclife/first-difference` and `parent-difference`, including scripts, logs and observed ETF.

* A guard failure now points to the [lifecycle function head](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L306-L347) and keeps the complete argument list.
* The active start frame is replaced by the correct [sync_start/2](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L438-L453) or [sync_start_monitor/2](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L582-L620) receive frame. Invalid timeout values point to 441 or 588. The mailbox still searches queued replies before validating the timeout. An invalid timeout leaves the live child and its existing monitor in place. A real finite timeout performs the established unlink, kill and drain protocol.
* [init_ack/1,2](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L675-L688) and [init_fail/2,3](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L735-L758) distinguish a failed parent match, the local tail call, actual delivery, exception class dispatch and an explicit raise. The caller's arity is retained only before the tail call. A supplied raise stack stays intact. Invalid class and shape failures retain the proper argument list or arity.

## Results

Each of the six Release profiles matched all 323 distinct inputs. The matrix is `mo2744/artifacts/hi/artifacts/proc-events-a4x76fyu/matrix.json`, SHA-256 `6B0C4054D8F7D5346F08A7E826C74F9371B1C11CBB0023118F95B82C5AEBCC06`. Both focus builds had zero warnings and errors. `Erlang.Style --check` found no remaining changed files. The Release catalogue selected `proc[_-]?lib` and passed 329/329. That catalogue includes the existing checks for queued startup replies, exact reported stacks, failure requeue and linked exits, plus the new direct strict-mode cases. Live OTP evidence comes from the separate runner.

| Outcome | Inputs per profile |
| --- | ---: |
| Successful start handshakes | 30 |
| Rejected starts | 105 |
| Child exit before acknowledgement | 60 |
| Zero and finite timeouts | 24 |
| Invalid timeout with live child and monitor | 60 |
| Lifecycle guard failures | 10 |
| Parent match failures | 6 |
| Invalid send destinations | 14 |
| Successful direct acknowledgements | 2 |
| Direct throw, error, exit and raise paths | 12 |

The controller preserves three unrelated messages and checks both ends of each live link and monitor. It releases held children, checks each real notification against the appropriate PID and reference when available, verifies the final monitor and link lists, and rejects unexpected messages. The anonymous invalid-timeout monitor has no public reference result, so its later DOWN must carry a reference for the exact child. Relative order of separate EXIT and DOWN notifications is outside this probe. Direct sends compare the real self PID before replacing only that occurrence in a failing `erlang:send/2` stack by `caller`. The independent OTP verifier compares entire ETF terms and checks the result counts. The matrix is bounded to the selected call forms, options, timeout classes and scheduler profiles.
