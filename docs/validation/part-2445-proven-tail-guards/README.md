# Part 2445 — Remove list and binary guards only after proving every private tail input

Base cb252d72ae606c8c883fab2305b2409b257dd51d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ce7e445f842bac80788b7a4154d85f2637f54d37ac37a0b370e0861b20690251. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 29.52 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 17.332 |
| [Focused controls](controls/byte-check.json) | 48 | 0 | 0 | 0 | 166.029 |

48 of 72 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short tail calls with list or binary tests or a reverse/2 tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 392 to 394 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). concat_tags/2 decode_strings/2 now match in the normalized comparison.

Combine binary segment captures with the interprocedural list result fixed point. A successful append preserves a proper right spine. Require unchanged incoming registers and a literal-only suffix. Keep guards for escaped, public and unknown callers.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 23/23 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained list and binary tests even on closed proven inputs.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks list-producing recursion and binary branches. Public, escaped and unconstrained cases still reject a partial byte and a non-list. Compare TFTP read, write, error, option acknowledgment and incomplete requests. The ASN.1 in-memory database exercises selective decoding with zero, one and two tags through prepare/2, plus error formatting. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
