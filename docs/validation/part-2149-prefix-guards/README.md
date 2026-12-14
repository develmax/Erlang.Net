# Part 2149 — Prefix guards, native entries and projection lifetimes

Base 5cde3e7e00b99c8782843e99c02414a6a6efc4dd. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 6C44E5F5E06E018C86CBA11AFF94DF1E115471CA921635F1C9EA65685DEAF14A, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [96-path sample](package/byte-check.json) | 12 | 84 | 0 | 0 | 25.538 |
| [Earlier matches](controls/byte-check.json) | 135 | 0 | 0 | 0 | 18.297 |

New whole-file matches are dbg_wx_interpret, i, prim_net, http_response, http_util, httpd_example, cdv_info_wx, cdv_table_wx, pubkey_pem, ssh_acceptor_sup, ssl_crl, ssl_crl_hash_dir. No losses among the controls, including the initial 12, the next 48, the following 72 and three additional paths. prim_eval uses the assembly input. Total 147 equal and 84 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 1098 to 1198 of 2558 against the [previous sample](../part-2148-callback-streams/scout/stats.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. All 19 bodies on http_util already matched in [variant f](initial/f/report.json). The remaining Type difference was the binary unit after an is_binary branch. [Remaining functions](differences.tsv) and [first differences by pass](groups.json) include extra definitions and give diagnostic priorities, not proof of common causes.

Windows ERTS ran [15 original/generated pairs](native/results.json) in separate VMs. Probes cover all twelve new matches and three fixtures. They check record failures, a fallthrough, HTTP validation and delivery, date parsing and binary wrapping, PEM round trips, list traversal, invalid arguments, tuple dispatch, error recovery and closure invocation. The deliberate invalid window produced the same function_clause report except for the timestamp of the first line. Both [original](native/package-dbg_wx_interpret-original.log) and [generated](native/package-dbg_wx_interpret-generated.log) raw logs are retained. No native library was installed by the fixtures. Successful GUI startup, certificate verification and the complete APIs remain outside these probes.

## Local validation and failures

The native entry regression failed on the [parent](initial/parent-focused.log). [Variant d](initial/d-test.log) still saved three unused exception components. [Variant e](initial/e-test.json) keeps only the returned argument and try tag, with the marker after the saved argument. Explicit empty declarations, unrelated local calls and lifted functions are negative controls. [Selected cases](selected-tests.txt) passed 1461/1461. The [original failures](initial/) include C# compilation diagnostics, a missing conversion from iolist to binary in the PEM probe and one stale source binding for CodeGeneration.cs. The corrected probe was run against both images and the current source hash was verified against the diff.

SDK layout check, [source preflight](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) were checked. The three workflow edits update only checksums. Part 2129 remains the immutable full regression baseline. The final connected regression and uncached 1,366-path comparison are pending. Automatic inlining budgets remain approximate.
