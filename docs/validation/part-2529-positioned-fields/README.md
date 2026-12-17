# Part 2529 — Schedule positioned field reads across conversion calls

Base 16625d2211a09882453c22bb0321f76bd2739b50. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 19dbafc772c53b7e913d6796d9b751e11b394b2c4adca645f5fe88ef3a0b38ff. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 132.833 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 128.273 |
| [Focused controls](controls/byte-check.json) | 28 | 0 | 0 | 0 | 83.817 |

28 of 31 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects bit_size and band, or get and set position with an external call. One candidate worker and one control worker. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 924 to 961 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 37 more functions now agree across all three modules. The negative again/1 fixture with an additional result field keeps the original value and still differs in instructions.

Keep the input until the last fallible field match. Use bit_size success to start a match without a second type check. Save positions across a measured field and recover the exact pre-match tail on failure. Delay frame allocation until conversion. Return a fixed integer and its tail directly without a frame.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 37/37 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reserved seven slots for a padded field and four for a dynamic binary read. The oracle reserves only one across conversion.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture checks fixed-width and sized fields, padding, a reused source, a non-bitstring and short reads at both sites. Public checks cover dec_EventName, dec_Name, dec_ErrorCode and dec_AuthData, including truncated values and the earlier selection and fragmentation cases. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
