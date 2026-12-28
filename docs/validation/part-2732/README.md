# Part 2732 - Process stacks, handlers and hibernate arguments

The [audit](audit.json) tracks all 24 known differences by signature. The [stack samples](matrix.txt) and [hibernate samples](compound.txt) compare Windows x64 Release builds with OTP 29.2.1. The reference is the installed distribution. The sibling checkout does not have the pinned tag.

## Reproduce

Use the checkout root, a Release Erlang.Tests output directory, the .NET 10 host and the installed OTP escript.exe with erlc.exe beside it.

    py -3 docs/validation/part-2732/run.py RELEASE_DIRECTORY DOTNET ESCRIPT
    py -3 docs/validation/part-2732/compound.py RELEASE_DIRECTORY DOTNET ESCRIPT
    py -3 docs/validation/part-2732/regression.py RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2731/regression.py RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2720/verify.py ESCRIPT RELEASE_DIRECTORY DOTNET
    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

Repeat run.py from parts 2729 through 2731 with the same arguments to check the earlier 45 comparison rows.

## Interpreting the measurements

The first six rows contain the BEAM function, stack words and active handlers. Both engines run the same newly compiled image. The observer waits for the worker to block and checks the stack field inside garbage_collection_info as well. A saved return address adds one word per frame. The protected call has one handler, the nested call has two and the recovery clause has none.

The next five rows query catchlevel from inside the actor. The reference runs in a separate monitored process so the escript launcher contributes no handlers. A separate nested function prevents the OTP compiler from merging two protected regions. The managed side uses the source expression evaluator. It counts live logical regions and does not reproduce every optimization that can eliminate a handler.

The final four rows show function, fullsweep_after and warning tuples containing requested total, reserved block, occupied heap and stack words. The two temporary words apply to the allocation slow path. The physical collector and its backing storage remain distinct from ERTS.

The hibernate rows contain module, list length, minimum heap, sleep measurements and wake heap. Before the change the first eight cases tested (lengths 1 and 120) reported five sleeping words. Lengths 180 and 183 also exercise the exact 376-word class and the transition to 610. The managed callback checks the complete tuple. The observer compares it again after receiving DOWN. The compact path sizes the argument list and nested cons cells, tuples and immediate small integers before rooting them. It skips unsupported, repeated or oversized compound nodes. Live slabs cannot be moved and may increase the observed capacity. The comparison covers neither arbitrary literal sharing nor remote logger pressure.

The scripts compare every row in order. The initial source test using an older Erlang.Runtime.Clr assembly reported zero throughout. The rebuilt runtime passed all five. The separate [140 cases](cases.txt) exclude overlap with the 869 cases in Part 2731. No whole-API status changes follow from these samples.

## Lifetime regression

An intermediate build returned borrowed sleep-heap cells from the wake transfer. The Part 2720 replay failed comparing a retained report after exit. The compact root now stays internal and the callback receives the original portable transfer values. The replay matched 62 exits and 58 reports after this change. Part 2723 passed with both fixed and variable report pressure. The 31 rows here and the 45 earlier rows all matched. This is focused validation on Windows x64. The full suite and Unix native execution were not run.

The [results](results.json) include 1,009 distinct passing cases. A negative control using the intermediate runtime reproduced ObjectDisposedException after DOWN. All 16 transfers passed with the final runtime.
