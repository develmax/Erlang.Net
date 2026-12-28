# Part 2729 - Observing hibernate/3

Run from the checkout root with Release Erlang.Tests binaries, a .NET 10 host and the Windows OTP 29.2.1 escript executable.

    py -3 docs/validation/part-2729/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The [oracle](sleep.escript) and [managed observer](Sleep.cs) wait for a child to sleep through erlang or proc_lib. They compare six single queries with the list query and four with process_info/1. Both [snapshots](matrix.txt) matched exactly. Each child also checked that the hibernate function and location cleared on wake, received the triggering message and exited normally. The previous managed build rejected the list with badarg.

All 198 [focused cases](cases.txt) passed in batches of 100 and 98 with one --case per name. Part 2720 and Part 2723 comparison scripts passed. The full Part 2728 run predates this change.

For ordinary frames current_location uses the visible frame's source metadata, an empty list if metadata is absent and undefined if no frame is visible. The paired comparison covers sleeping transfers only. It does not establish general source fidelity, physical heap compaction, minimum heap restoration or hibernate/0 behavior. No MFA changed classification.
