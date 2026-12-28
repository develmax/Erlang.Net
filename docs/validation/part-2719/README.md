# Part 2719 — Managed proc_lib continuations and reductions

The [28 lifecycle cases](../part-2717/README.md) produced [24 reports](fields.json). All exits, layouts, stack and heap sizes match OTP 29.2.1. The same result holds with the minimum set to 500 (rounded to 610). Reductions match 20 reports in each run. The four signatures remain open.

## Stack accounting

The local path uses the Y registers and saved continuations from beam_disasm on the installed proc_lib image. exit_p retains three locals after trimming, crash_report retains one, my_info_1 allocates fifteen and get_process_info allocates two. Each frame also saves one continuation. my_info tail calls without an initial call and otherwise saves one local and a continuation. The [direct](base.escript) and [tail](tail.escript) probes show three and four words respectively for a one-local caller. These isolate the entry and tail BIF continuations. The resulting logical stack is visible through process_info. Physical GC accounting remains unchanged. Other managed modules and arbitrary mixed call stacks have no general inferred frame layout.

## Reductions

The scheduler charges managed calls and the three argument conversions per dummy argument. The logger charge models a warm lookup. The [additional OTP probe](repeat.escript) repeats an exit, an absent export and an absent module four times. Pass its ETF to [reports.escript](../part-2717/reports.escript). The [observations](repeat.log) include 14 reductions on first wake_up versus 12 later, 25 for an absent export and 40 for an absent module. The managed dispatch lacks the equivalent full error_handler and code server path. No missing-module adjustment is applied.

## Validation

From the repository root, use the Release test directory and matching dotnet executable.

    py -3 docs/validation/part-2717/replay.py RELEASE DOTNET
    py -3 docs/validation/part-2719/check.py artifacts/proc-lib-report-replay/fields.json
    py -3 docs/validation/part-2718/minimum.py ESCRIPT RELEASE DOTNET
    py -3 docs/validation/part-2719/check.py artifacts/proc-lib-minimum/result/fields.json 610
    py -3 docs/validation/part-2719/unwind.py RELEASE DOTNET

The checker rejects the previous capture at case zero. The unwind probe caught 32 successive exits in one actor and checked stack restoration after each. All four Part 2717 groups passed (480 distinct cases) with the rebuilt Runtime and managed Stdlib in the prior Release test output. Windows x64, SDK 10.0.405, runtime 10.0.11. The full validation suite remains pending.
