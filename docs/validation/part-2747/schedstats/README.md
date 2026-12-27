# Scheduling statistics

From the root after applying the scheduling statistics patch and earlier changes, with the sibling `managed/NoOriginal.targets` available, run

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe
```

The harness uses an OTP 29.2.1 compiler and escript with `+S 1:1` and `+S 2:2`. It then builds two isolated .NET callers. Strict selects managed erlang, verifies the guard and excludes the interpreter, retained helpers and BEAM files. Mixed executes the same compiled BEAM caller used in the OTP oracle. The .NET launches have an empty PATH and no Erlang settings. The runner keeps all raw ETF results, compiler logs, stdout and stderr below artifacts.

Both profiles exercise 17 malformed values plus another error during measurement. They check enable and disable twice, clear with collection enabled and disabled, three collection intervals, destructive reads and stable totals. They change user priority and move a live actor between normal scheduler IDs. This includes moves during disabled work, followed by enable or clear. The next counted execution must compare its scheduler ID with the last counted execution even across those transitions.

The strict and mixed runners compare the error class, reason and erlang:system_flag frame exactly. They check the labels in order, nonnegative counts, migrations bounded by executions, per-priority progress, controlled changes of scheduler and addition across windows. They report full byte comparisons separately. In a VM with other active processes, incidental dispatches can change the raw counts. The stored bytes permit a direct audit of every sample.

The production hooks use the real selected guest work already counted for context switches. They exclude host initialization, completed or cancelled turns and inline continuations. Port counts use the real authenticated normal-lane permit and persist the prior lane in the native port row. An auxiliary job without a port turn does not count. The permanent tests schedule managed port turns on real lanes without loading any external native driver. They also check alternate runtime isolation, concurrent interval reads, setting-owner death and consistency with the context switch counter. No claim is made about native callback integration, scheduling rates under unrelated loads or equality of absolute VM counts.

Relevant pinned sources include OTP-29.2.1 `erts/emulator/beam/bif.c` lines 5258–5271, `erl_bif_info.c` lines 3409–3412, `erl_process.c` lines 788–818, 10208–10225 and 11949–12013, and `erl_port_task.c` lines 1710–1722. The managed implementation reuses the local dispatcher, priority, service statistics and driver turn machinery. No additional package or third-party implementation is required.
