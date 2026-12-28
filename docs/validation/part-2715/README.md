# Part 2715 — OTP contract boundaries

Windows x64, OTP 29.2.1. The [paired audit](report.json) sampled 906 of 1,683 selectable signatures across 37 modules. Each route matched all 4,637 observations. The [coverage matrix](coverage.csv) keeps direct results and report filenames from [Part 2713](../part-2713/README.md), including the 13 port failures. Its paired column uses this run only.

## What was checked

The capture adds process dictionary transitions, logger metadata, timer rejection, empty request collections, absent tables, checksum and packet examples, valid tuple and list operations, malformed binary operations and invalid process, file and port targets. The load_nif/2 observation is a returned bad_lib from indirect invocation. Invalid port identifiers do not exercise live pipe I/O. A service returning an error tuple counts as a return.

The [observed outcomes](outcomes.csv) include 167 signatures with both returns and exceptions, 599 with returns alone and 140 with raised errors alone. 777 signatures have no paired inputs. Sampling includes 13 of the 24 known differences and 345 of 541 pending ledger entries. No promotion follows from sampling.

## Replay

Run OTP 29.2.1 escript on tools/Validation/Erlang.OtpUpdateAudit/contracts.escript with a fresh empty directory. Each function and arity is checked against OTP exports. An initial draft mistakenly called system_profile/1 and stopped both routes at the unknown signature. OTP exports system_profile/0 and /2. The invalid two-argument target remains in the capture.

Use the [same binaries](hashes.json) as Part 2714 and .NET 10.0.11 to run the Release audit DLL with `--contracts . docs/validation/part-2715 OUTPUT.json`. The pinned [manifest](contracts.json) and [external terms](cases.etf) are included. Run `python docs/validation/part-2715/outcomes.py` to regenerate the outcome split. Source bindings, runtime regression and full-suite readiness inputs are unchanged from Part 2714.
