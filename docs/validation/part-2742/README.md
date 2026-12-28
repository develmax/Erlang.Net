# Part 2742 - Concurrent send, kill, monitors and collection

Windows x64, .NET 10 Release and OTP 29.2.1. The original runtime at 291f06e68 raised InvalidOperationException when the receiving heap closed during binary staging. Closing now signals disposal so the existing send path can recheck the target under the runtime lock. Other snapshot checks remain in place.

From the repository root on Windows with the Part 2741 environment, set $release to the Release test directory containing the rebuilt runtime and run

```powershell
py -3 docs/validation/part-2742/check.py
py -3 docs/validation/part-2742/run.py $release artifacts/p7/dotnet/dotnet.exe 60 32 "$env:USERPROFILE/otp-review-1221/oracle/bin/escript.exe"
```

The runner builds a separate .NET 10 probe referencing the supplied Release test output. It compares independent OTP 29.2.1 and managed outcomes against common bounds. The two logs are under artifacts/race-2742. Each verified row reports mode, rounds, prefix depth, successful monitor cancellations and dynamic monitors observing noproc.

Each round starts a trapping target, queues a prefix containing a shared 4 KiB binary, forces a collection and arms a second process to send kill. The owner adds a new monitor, sends a second batch and races demonitor with termination. The target attempts further collections after release. The schedule deliberately allows termination before these collections finish.

* In round 0 modulo 3, kill waits for the midpoint of the second batch. The dynamic monitor must observe killed.
* In round 1 modulo 3, the owner waits for target death before registering the dynamic monitor. It must observe noproc.
* The third round races both operations. Either reason is allowed.

A permanent monitor must receive killed. Successful removal with info must suppress DOWN. If removal loses, the observer expects the original notification. A separately flushed monitor must not leave a notification. A post-exit monitor must report noproc. The managed probe checks eventual release of the native binary after the owner exits. Instantaneous scheduling counts can differ across engines.

check.py enumerates legal orderings for a simplified three-event model and checks the summary parser with malformed and out-of-range controls. It does not exercise process scheduling or establish runtime parity.

## Recorded results

Repeat the runner with rounds/depth 60/32, 300/64, 12/512 and 30/1. [Recorded output](results.txt) includes the original failure, the paired runs and the focused regression selection. Both engines passed 804 trials each. All managed runs returned to the initial native reference count and retired the backing after owner exit. The first managed draft waited for process completion in phase 1, allowing cancellation before the observer processed its signals. Both probes now consume the permanent DOWN in that phase before registering the dynamic monitor.

The parser accepted 426 modeled samples and rejected 56 controls. The Part 2741 runner passed again at 16/512. The Part 2734 selection was filtered case-insensitively for heap, binary, monitor, mailbox, collection or sharing, excluding oracle/ and ordsets. All 20 selected cases passed. This is local process coverage only. The full suite and distributed delivery remain untested in this part.
