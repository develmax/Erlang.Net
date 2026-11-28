# Part 2051 — Exercise the expanded binary source-pass provider

The pinned 100-module provider compiles four explicit profiled Erlang sources using two workers and no compilation result cache. Setup takes 8.701 seconds and comparison takes 342.472 seconds. The binary source dominates the elapsed time at 342.469 seconds.

| Whole files in the same scope | Equal | Different | Unsupported | SourceRejected | Other |
| --- | ---: | ---: | ---: | ---: | ---: |
| Frozen full direct comparison | 1 | 3 | 0 | 0 | 0 |
| Managed source passes | 4 | 0 | 0 | 0 | 0 |

The complete binary, erl_anno and erl_bits files gain equality. The exact crypto_ec_curves control retains equality. All four prepare and load in Windows ERTS. Eighteen observations agree across ordinary binary operations, argument rejection, location annotation, bit type validation and a curve lookup. The exact comparison includes the Code sections. [Scope](modules.txt) · [results](expanded.json) · [timings](expanded.json.timings.json) · [identities](identity.json) · [native probe](native-observe.eval).

Generator input diagnostics now live in the corpus diagnostic catalog. The duplicate manifest and occupied destination checks return the expected message and leave the destination intact. The initial isolated tool build lacked its copied dependencies. Staging the same dependency binaries allowed the scoped retake to pass. No compiler behavior was changed in this tool cleanup. The broader project gate did not rerun. [Initial build error](tool-build-missing-input.log) · [tool build](tool-build.log) · [duplicate probe](duplicate.log) · [occupied destination](nonempty.log) · [style check](layout-final.log).
