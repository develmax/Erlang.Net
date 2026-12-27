# Part 2698 — Native macOS runner selection

On 849f34d the handbook, examples, code quality, BEAM and CLR workflows passed. [Delivery](https://github.com/develmax/Erlang.Net/actions/runs/51599850991) finished its other builds but three attempts to run the Arm64 job ended before checkout. GitHub reported runner acquisition failure and constrained macOS Arm64 capacity.

Only the osx-arm64 runner label changes. Verify the new PR revision with both SDKs, the extracted binaries and the dependent collect job. Previous green jobs apply to the earlier revision only.
