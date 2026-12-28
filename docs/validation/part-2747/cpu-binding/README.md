# Physical scheduler bindings on Windows

The [runner](run.py) uses OTP 29.2.1 and two Release probes. Each probe checks a 41-step protocol from [the reference VM](oracle.escript) and 156 readings per trial. The [caller](Program.cs) records each worker's initial mask. It moves to each admitted scheduler, reads the [current Windows processor and thread mask](PhysicalCpu.cs), compares both with the published binding, and verifies restoration after unbinding. The cases include online-count changes and blocked scheduling.

The [runtime state](../../../../src/Runtime/Erlang.Runtime.Core/Scheduling/Topology/CpuTopologyState.cs) uses the available Windows processor mask and a topology that can be represented for this group. An explicitly supplied topology and a detected one are separate states. The implementation does not change host-wide CPU policy. Other operating systems, processor groups, quotas, hot-plug and simultaneous external affinity changes need their own physical tests.

Use the `cpu-binding` profile from [integration and replay](../INTEGRATION.md). The strict probe checks the managed primitive directly. The mixed probe uses the compiled caller.
