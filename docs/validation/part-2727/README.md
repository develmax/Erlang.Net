# Part 2727 - Nested report copying costs

Run from the checkout root on Windows with compatible Release output and OTP 29.2.1.

    py -3 docs/validation/part-2723/run.py RELEASE_DIRECTORY DOTNET ESCRIPT --heap --envelopes

The [matrix](matrix.txt) now requires exact equality of the minimum, both heap sizes and both reduction counters. All ten original comparisons passed, including cold and warm 233-word runs. The envelope sweep compared 50 snapshots across direct sends and tuple widths 1 through 9. Its width-two cases overlap the original sending control. The 26 list send checks and two 256-exit stress workloads passed. Parts 2718 through 2721 passed their existing assertions.

## Guest accounting

A nested three-argument lifecycle call without neighbours can reach two collections during report processing. For the first sweep, count the reason, trace, dictionary tuples, initial call and process_info result. The result owns a separate copy of the dictionary. The known source sites share their filename lists with the module on BEAM. Identity checks keep arbitrary filenames supplied by the caller in the accounting.

For this trace the two source filenames account for 48 words. The stack contributes 34 remaining words. The dictionary contributes 12, the initial call 10 and the snapshot 61. The first sweep therefore charges for 117 words. The surviving exception and dictionary account for 46 words at the second sweep.

[OTP traces](otp-shells.txt) show the additional live young words below. The model uses this measured allocation profile for the second sweep. The probe derives these values from gc_minor_end events independently of the reduction comparison. The sweep validates the calibration cases and does not establish parity for arbitrary filters.

| Tuple arity around the report | Additional young words |
| --- | --- |
| Direct or 1 | 0 |
| 2 or 3 | 6 |
| 4 through 7 | 24 |
| 8 or 9 | 4 |

The passive filter costs 11 + 4 reductions in copying work. Sending a pair costs 11 + 5. A direct report send also shares the two filenames, so the local copy has 125 words. A pair adds three words and reaches the 128-word threshold.

## Limits

This models guest reductions on the pinned workload. Physical collection, heap limits and the process memory counters continue to use the nonmoving collector. In particular, its filter samples still show 98 survivor words followed by 88 old words. Larger envelopes fall back to physical accounting for the second sweep. Multiple sends, different report contents, other OTP builds and arbitrary callback allocation sequences need independent checks. Full-suite validation remains pending.
