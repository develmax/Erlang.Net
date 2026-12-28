# Part 2743 - Shared binary lifetime across sender and receiver exit

From the repository root, set $release to the Part 2742 Release test output with the rebuilt Erlang.Runtime.dll. This Windows x64 run used artifacts/p59/tests, .NET 10 and OTP 29.2.1.

```powershell
foreach ($pair in @('60 32','300 64','12 512','30 1')) {
    $n,$d = $pair.Split(' ')
    py -3 docs/validation/part-2743/run.py $release artifacts/p7/dotnet/dotnet.exe $n $d "$env:USERPROFILE/otp-review-1221/oracle/bin/escript.exe"
    if ($LASTEXITCODE) { throw "Failed $pair" }
}
```

[Output](results.txt) reports mode, rounds, prefix depth and DOWN count. Across both mailbox modes each engine ran 804 trials with 1,608 notifications. Every trial queues an indexed prefix with a shared 4 KiB payload, selectively consumes a marker, collects and sends another batch. Three schedules repeat equally often.

1. The observer waits for sender DOWN before allowing the receiver to collect and drain both batches.
2. The sender issues the drain signal immediately before normal exit.
3. The observer sends kill to the receiver after the prefix barrier while the sender is free to publish the second batch and exit. No particular overlap is guaranteed.

The drain paths check every index and byte in order. Both monitors must report the correct PID, reference and reason and become inactive. The managed side checks shared native references after the prefix, rules out early retirement in the first schedule and awaits retirement for every pair. This does not cover externally killing the sender, remote processes or the full suite.
