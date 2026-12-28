# Part 2731 - Process creation, heap limits and native filenames

[Audit of all 24 entries](audit.json) gives one direct test name, the checked behavior and remaining limitations per signature. No entry is promoted on the strength of a finite comparison.

## Reproduce on Windows x64

Run from the checkout root with a Release Erlang.Tests output directory, a .NET 10 dotnet.exe and the OTP 29.2.1 escript.exe with erlc.exe beside it. The scripts use the installed oracle. The local sibling Git clone lacks the 29.2.1 tag, so no source was taken from its different HEAD.

    py -3 docs/validation/part-2731/run.py RELEASE_DIRECTORY DOTNET ESCRIPT
    py -3 docs/validation/part-2731/regression.py RELEASE_DIRECTORY DOTNET
    ESCRIPT docs/validation/part-2731/notices.escript
    ESCRIPT docs/validation/part-2731/nif.escript

[Managed](Spawn.cs) and [OTP](spawn.escript) probes compare the same launch forms on the local node. An explicitly selected node is local in these checks. The functional cases use exported function identities. A raw opaque host callback has no Erlang MFA and is not a valid fun_info_mfa control. The initial diagnostic with such a callback timed out before the worker signalled readiness.

## Results

The [matrix](matrix.txt) records 15 launches, 22 exit reasons and two warning sequences. Both sides also require garbage_collection statistics to advance on a forced collection, and system_flag to return the previous minimum on change and restore. The 15 children report their actual parent and a tuple label. Both process_info forms agree on the 610-word heap and GC policy for a 512-word request with a 376-word system minimum. The six connected proc_lib tests independently check the remote parent against the decoded spawn packet.

The runner compiles a 300-element tuple constructor with pinned erlc. OTP runs the module directly and the managed worker invokes the same BEAM image through BeamModule.Invoke. Each receives one PID argument. The observer reads the monitored exit.

| fullsweep_after | Last tested kill | First tested normal | Before the fix |
| --- | ---: | ---: | --- |
| 65535 | 611 | 612 | 609 through 611 survived |
| 0 | 465 | 466 | 466, 467 and 608 were killed |

The BEAM allocation instruction carries a 301-word request. The first minor attempt needs a 610-word destination plus the two words for the argument list. The forced major case checks two 233-word spaces. A source-location mirror used 78 additional words in the instrumented run. Those cells remain owned and collected. They are excluded from the guest copying estimate. The reduction check excludes spare slab cells to avoid killing a process that already passed the collection check.

In the last two rows the child has a limit of 300 with killing disabled. The parent consumes DOWN before reading the logger mailbox. A diagnostic previously failed with ObjectDisposedException on ProcessTermSequence after the child released its source frame. The notice now owns a detached stack. The probe forces traversal of that stack and checks each triple of peak words, heap block words and occupied heap words. The minor attempt and major fallback produce two notices. A forced major produces one. Intermediate reduction checks previously generated an extra 379-word notice. This comparison does not cover every field. The measured managed stack in this host-invoked BEAM frame was zero versus two words in OTP.

The [OTP warning samples](notices.txt) show the pre-sweep roots, heap block reservation and fallback from minor to major. HeapNoticeChecks covers 32 policy combinations and now checks the reservation and first snapshot. It does not assert every field of every notice.

The [Windows filename samples](nif.txt) check badarg and stack metadata for binary NUL, including a trailing NUL, and load_failed for missing paths. The managed invalid-input test checks the same stack shape. The accepted-domain test checks that the filenames reach the loader, not the localized message. The ordinary missing-binary fixture now uses an actual missing path on Windows. The NUL case remains covered separately. Unix behavior was left unchanged.

## Regression history

All 869 selected tests passed on the final runtime, including the 24 direct MFA cases. Every selected case appeared once. The initial [two failures](first-failures.json) came from the old Windows assumption about an embedded NUL in a missing filename and a thread-local allocation measurement. The missing-name case now uses a NUL-free binary on Windows and the invalid-name case tests NUL explicitly. The allocation test ran in its own process without changing its budget. The cause of the earlier allocation failure was not established. Parts 2720, 2723, 2729 and 2730 were replayed after the delayed notice fix. The final test directory uses the Release harness and the rebuilt Release runtime and BEAM assemblies. Their digests are recorded in the [report](regression.json).

## Limits

This matrix does not establish equivalence of arbitrary heap graphs, old-generation pressure, shared-binary races, GC timing at every opcode, exact global counters or every process_info selector. The distributed checks do not cover arbitrary remote neighbour reports and logger overload. Other native platforms and the complete NIF callback and upgrade ABI remain open. No full 10,746-case run was made on these binaries.
