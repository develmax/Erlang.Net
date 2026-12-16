# Part 2517 — Share length bounds across binary conversion and generator arms

Base 477a3754929c2286be6cedfe7c2e63a3e9e8f23e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b6f0509547659c0587500e3a130f79db34464e984a6553922ba074d24440d18b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 165.426 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 157.034 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 3.767 |

1 of 4 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects an octet conversion, byte_size, integer bound test and cons in one function. One candidate worker and one control worker. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 737 to 758 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 21 complete functions now agree across all three modules.

Reuse the length field and bound emitters for byte_size after successful conversion. Keep the binary in X0 across non-calling branches. Reserve the cons words alongside fixed binary construction. A proper recursive mapper preserves only the input tail and the result, then retires a slot before recursion. Preserve the conversion BIF and the fallback argument.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 60/60 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled both values and executed the byte size BIF from the stack.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture uses different widths and bounds and checks invalid input. Both images of each release module exercised enc_ErrorText and enc_Value with mixed byte lists, nested binary data, short and extended lengths, a 16384-byte fragment and invalid octets. The prior enc_StatisticsDescriptor boundary checks also ran. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
