# Part 2722 - Nested proc_lib reductions

The inner wake_up call now accounts for its own entry once. The parent checks the registered lifecycle implementation and arity before charging dispatch. The report builder charges work after its snapshot, including dictionary traversal, message and link queries. Logger dispatch and filter callbacks use separate scheduler charges. This is a model of OTP work, not a count of CLR instructions.

## Reproduce

From the checkout root on Windows with the Release test output and OTP 29.2.1 installed:

    py -3 docs/validation/part-2722/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The [stage probe](stages.escript) exports functions from a temporary in-memory copy of the pinned proc_lib abstract forms under a different module name. The main comparison uses the installed proc_lib unchanged. All measurements run in separate VMs. A large initial heap isolates ordinary work from copying collections. A process_info reductions sample costs one reduction, verified with an empty interval.

[Passive measurements](passive-phases.txt) give 66 for my_info, including 23 for messages and 14 for cleaning a two-entry dictionary. Linked info without neighbours costs 16. Logger macro dispatch costs 41 including a single stop callback. [Sending the report](send-phases.txt) costs three more. The managed host filter saves the report in a list, so the logger baseline excludes the observer's send. Other filters, format depths and neighbour counts have no exact cost guarantee.

## Observations

The [matrix](matrix.txt) preserves both original and managed snapshots. The first run uses a cold module-level cache. Further rows reuse the cache. All inner stacks and reduction counts agree. The passive controls at 610 and 987 words match both snapshots. The driver enforces these checks and records other outer differences.

| Cold default heap | Inner reductions | Outer reductions | Outer heap |
| --- | ---: | ---: | ---: |
| OTP with filter send | 32 | 198 | 610 |
| OTP with passive filter | 32 | 194 | 610 |
| Managed before | 33 | 60 | 233 |
| Managed after | 32 | 179 | 233 |

[OTP collection events with a send](gc.txt) show 117 words after the major collection and 52 across generations after the next minor collection. The pinned [ERTS gc_cost](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_gc.c) charges 11 and 5 reductions for that copying work. The [passive path](passive.txt) retains 46 words at the minor collection and incurs 11 and 4. The managed collector does not reproduce these moves or this heap growth. The implementation does not insert collection costs based on the requested minimum. Physical heap and collector parity remain open.

The 541 focused cases, 62 lifecycle exits and 58 reports from Part 2720, the increased heap check, 32 caught exits and six linked and distributed controls passed. Part 2721 still prints the raw active-filter difference. Full-suite validation remains pending.
