# In-place hibernation and suspended BEAM frames

OTP 29.2.1, [`erlang:hibernate/0`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/preloaded/src/erlang.erl#L3511-L3527) returns `ok` in the same call chain after a message arrives. The three static import shapes map to `i_hibernate`, with the continuation, deallocation or return after wake ([loader](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/emu/ops.tab#L893-L898), [interpreter](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/emu/trace_instrs.tab#L123-L136), [x86 JIT](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/jit/x86/instr_trace.cpp#L254-L282)). A dynamic apply reaches the exported wrapper.

## Collection boundary

* [`erts_hibernate`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/beam_common.c#L1568-L1602) saves no incoming X arguments for this instruction. An admitted message bypasses compaction. The mailbox wait checks signal admission again before parking.
* The [dedicated sweep](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c#L1012-L1135) retains the entire live stack together with all reachable terms. The final size is the sum of the live term words, stack words and `S_RESERVED`. On the x64 native-stack configuration the [reserve](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_vm.h#L102-L117) is four cells. The exit continuation consumes a further cell. The managed collector packs directly into its checked final slab. Its actual temporary peak still includes both source and destination when copying. The separately allocated Y-register arena retains its ownership and its charge against capacity. A foreign address, live borrow or insufficient copy allowance can prevent relocation.
* [`execute_sys_tasks`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_process.c#L10839-L10849) acknowledges explicit GC while hibernating. The managed test inspects the original and replacement buffers under the arena lock and requires one completed physical collection, no second pass for the explicit request and full retirement after normal wake or forced exit.

## Reproduction

Use the selected runtime build and a private output directory. The mixed probe invokes only the local test module as BEAM. `erlang`, `lists` and `erts_internal` use the selected managed providers. The runner records assembly, image, program and ETF digests, native disassembly and separate stdout/stderr. It launches the .NET worker with an empty PATH. The OTP schedulers use `+S 1:1` and `+S 2:2`. A repeatability mismatch fails the run.

```powershell
py -3 inline/run.py $DotNet $OTP2921 $ReleaseAssemblies --root $Scratch
py -3 inline/run.py $DotNet $OTP2921 $NextAssemblies --root $Scratch --replay $PreviousLogDirectory
```

The independent probes mirror the absolute bounds in [`hibernate_SUITE:in_place/1`](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/test/hibernate_SUITE.erl#L430-L515) for a minimal caller, 512 saved frames, 1024 live list elements and both together. Each also checks the ordinary waiting peer, a GC request during sleep, one wake and normal termination. Separate probes exercise each tail form, dynamic apply, an already queued pair and replacement of an image while the actor is suspended. OTP checks old-code retention with `check_process_code` and release by `code:soft_purge`. The mixed worker checks the actual old image on the suspended context and after its completion.

The original suite uses [`ct:sleep`](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/common_test/src/ct.erl#L1507-L1530), which calls [`test_server:adjusted_sleep`](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/common_test/src/test_server.erl#L1948-L1970) and accesses a live [`test_server_ctrl`](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/common_test/src/test_server_ctrl.erl#L482-L491). These independent probes do not establish execution under the Common Test controller. The unchanged suite cases are recorded separately in [the direct runner](../otphib/README.md).

## Results on the corrected call handoff

The starting mixed build passed only the queued case out of the initial seven. After correcting the instruction it passed four of the expanded ten cases, including the retained old-code checks. After [the physical register handoff](../hibbeam/README.md), all ten checks passed in each of the three workers. Every hibernating frame matched OTP before and after GC. Eight complete result terms matched including the ordinary waiting peer.

The two remaining complete differences come from the *ordinary* `receive` peer holding `lists:seq(1,1024)` before hibernation. For both `data` and `both`, OTP reported `heap_size` 1598 and `total_heap_size` 4184. The mixed peer reported 2586 for each. The independent sleeping actor measured 2060 for `data` and 2572 for `both` on all three workers. The raw runner preserves both full terms, and checks the original absolute bounds and relative inequality without excluding the waiting peer.
