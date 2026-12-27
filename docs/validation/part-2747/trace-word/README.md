# Trace control word

Run from the repository root with the managed-only changes and trace-word patch applied. Retain the sibling `managed/NoOriginal.targets`.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe <otp-git-directory>
```

The runner checks the installed OTP version, source fingerprints and original library image hashes. It builds each .NET profile into a fresh directory. Its printed path contains logs, compiler output and the ETF reference. Both .NET processes run with an empty PATH and no Erlang startup variables.

* OTP 29.2.1 compiles and runs the unchanged `match_spec_SUITE:trace_control_word/1` in a monitored actor. The suite uses its original `trace_sessions` wrapper and a public named ETS table without dynamic sessions.
* The OTP probe then records 80 calls and 80 subsequent state observations. Each result includes its exact return term or exception class, reason and complete top Erlang frame. It records 15 live call trace messages across four patterns, including previous values, the high bit, guard suppression, invalid nested operations and right-to-left expression order. The only trace normalization replaces a verified worker PID. A delivery barrier bounds each pattern.
* Strict .NET selects Managed erlang and a C# echo target, with no interpreter assembly, pinned helper resources or BEAM files. It replays the ETF calls and new trace workloads using the runtime's real dispatch and mailboxes. No original test module runs there.
* Mixed .NET uses the original suite, wrapper, `io`, `net_kernel`, `ets` and echo target BEAM alongside the Managed lists library and the runtime primitive registry. It runs the same suite case plus the full ETF comparison. A host group leader accepts the diagnostic `io_request` protocol and prints the terms. The formatting and the full Common Test suite are outside this check.

OTP references are `erts/emulator/beam/bif.c`, `erl_bif_info.c` and `erl_db_util.c` at OTP-29.2.1. The non-mutating test action validates first, reads the word and leaves it unchanged. Real actions and `system_flag/2` exchange an unsigned 32-bit word atomically per runtime. The patch also corrects unknown system-flag option error metadata. It does not close the whole `system_flag/2`, `system_info/1` or tracing surface.
