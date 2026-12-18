# Part 2596 • Lazy transform loading

Commit `98d435beb5602335a65e3b243d2acb7b7a9d5fc1` changes the explicit external code path only. The [previous 1,366-file comparison](../part-2595-otp-inputs/corpus/receipt.json) measured `2d236c742`. Release compilation does not construct BeamTransformCodePath, so no further release compilation was needed for this change.

## Reference and design

Read OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. [error_handler:undefined_function/3](https://github.com/erlang/otp/blob/ad05823719d77c8faee87348ea39513d4e2f99c5/lib/kernel/src/error_handler.erl) ensures the module is loaded before checking exports and applying the requested function. The [code server](https://github.com/erlang/otp/blob/ad05823719d77c8faee87348ea39513d4e2f99c5/lib/kernel/src/code_server.erl) keeps an on-load image only for the successful termination reason.

The previous compiler host recursively published the static import graph. A computed call had no import entry. Conversely, the host attempted to publish unused imports even when their branch was never taken. The new host resolves an initial provider from the trusted search path, registers a private runtime error handler, and defers each remote dependency to first call. A per-compilation pending load is shared, with failure eviction. The registry runs the callback in its own process and handles publication and retirement. A missing export can use the module's exported `$handle_undefined_function/2` callback.

## Independent comparisons

[Six cases](cases/comparison.json) use the same [subject](../part-2595-otp-inputs/transforms/path_subject.erl). For each case, compile the provider sources with OTP `compile:file/2` and `[binary,deterministic]`. Add the provider directory using `code:add_patha/1` in a fresh VM. Record the import table of path_first and the result of compiling the subject. Successful OTP examples load the output and require `path_subject:value() =:= 42`. Compile the same file with `erlang compile-beam path_subject.erl path_subject.beam -pa provider` and compare the entire output with OTP. The checked-in tests also generate the providers with Erlang.Net.

| Case | Before | After |
| --- | --- | --- |
| [Computed module](cases/dynamic/otp.log) | undef | Equal |
| [Provider initializer](cases/provider/otp.log) | Staging required | Equal |
| [Late dependency initializer](cases/dependency/otp.log) | undef | Equal |
| [Unused failing initializer](cases/unused/otp.log) | Staging required | Equal |
| [Non-ok return](cases/rejected/otp.log) | Missing dynamic module | Expected undef |
| [Raised exception](cases/raised/otp.log) | Missing dynamic module | Expected undef |

For successful cases Equal 4, Different 0, Unsupported 0, SourceRejected 0, new 4, lost 0. Two negative cases produce no file and are excluded from these counts. The check compares rejection and the Erlang reason, without claiming identical CLI error formatting. The [retry probe](retry/probe.eval) first confirms that no module is published after failure, then loads corrected code in that same VM. The compiler test repeats both provider and dependency failures in a single host.

[Initial build](lazy1.log) detected an incorrect delegate signature. The [first targeted run](dynamic1.json) passed both existing controls but compared the Erlang undef atom to a CLR string. [The corrected case](dynamic2.json) requires exact atom equality and successful recovery. [Admission](pins/dynamic79-pre.json), [source bindings](pins/current79/bindings.log), [MFA evidence](pins/current79/mfa.json) and [native resource inputs](pins/current79/resource.json) passed. The [21 registered modules](registered.json) have 733 entries with zero delta.

The implementation does not establish complete code-server equivalence. Cross-provider process dictionary sharing, cyclic initialization and hot replacement have separate lifetimes and remain outside these cases.

## Project validation

The [original regression](validation/gate/receipt.json) started on 2d236c742. [All 10,734 tests](../part-2595-otp-inputs/regression/full-managed.json) passed with the same names as Part 2593. The external loader work then changed the build input during validation. [The incremental check](validation/gate/stderr.log) detected regeneration of HelloHybrid.GlobalUsings.g.g.cs. The first [continuation](validation/recover79/receipt.json) also rebuilt the compiler after the commit changed its assembly version. The [next preparation](validation/recover80/started.json) records the new compiler digest. [The diagnostic build](validation/recover80/targets.log) confirmed up-to-date preprocessing targets.

The recovery used the original tools/validate.ps1 setup and preflight (lines 1 through 44) followed by the original tooling and packaging section (line 143 to the end), with the original tools directory as the script root. No validation assertion changed. The [continuation](validation/recover80/receipt.json) exited zero after the incremental check, disabled preprocessing negative test, clean rebuild, package consumers, cold catalog, packaged CLI and readiness. [The packaged executable](cases/packaged.json) also passed all six cases on 98d435beb. Each of the four successful outputs was loaded and returned 42 on ERTS. Both negative cases emitted no file.

These are combined results. The full suite and release comparison preceded the isolated loader change. The new host has focused tests and package coverage. The readiness baseline is the immutable Part 2593 report. No package was published.
