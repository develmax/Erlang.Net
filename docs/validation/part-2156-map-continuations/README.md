# Part 2156 — Returning callbacks and record ownership

Base 667eb380a423fe674d882d2b5bb05ecbe843a92c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 63C29A6C43DE1D6CD282B00F5BBCB47D030C81735BB64D1DFD719AAD28D7EB61, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [47-path sample](package/byte-check.json) | 3 | 44 | 0 | 0 | 18.162 |
| [Earlier matches](controls/byte-check.json) | 184 | 0 | 0 | 0 | 27.797 |

New whole-file matches are httpc_request, raw_file_io_delayed, snmpa_mib_lib. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2155. prim_eval uses the assembly input. Total 187 equal and 44 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 525 to 573 of 1435 on the 47 paths remaining after [Part 2155](../part-2155-guarded-projections/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 7 pairs. The release probes cover delayed file buffer initialization, ownership failures, invalid HTTP inputs and simulated SNMP table operations with a local process. Separate fixtures check closed and open length accumulators, dynamic fun branches, map failures, record ownership, iolist sizing and bad records. JSON log envelopes preserve trailing spaces in printed table rows. The synthetic disassemblies still have differences, recorded under [diagnostics](initial/package/). These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent](initial/parent-focused.log) fails on checked map extraction. An intermediate [build](initial/c-build.log) lacked the signal-row reader used by the state dispatch. Adding the reader resolved both diagnostics. Two callback bodies still had a redundant trim before call_fun. OTP setup_args/3 omits slot kills for a returning callback. The trim pass now skips a new trim at that site. The callback fixture also covers a constant result substituted after invocation. [The regression](initial/d-focused.log) passes. The final compiler first screens the shape of each potential map consumer before querying its callers.

[Explicit checks](selected-tests.txt) passed 1583/1584 on the first run. A [reflection fixture](initial/focused-775.log) invoked the linear trim pass using its prior three-argument signature. Supplying the default fourth argument retained all assertions and [passed the isolated rerun](initial/retry.json). The combined coverage is 1584/1584. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
