# Part 2530 — Move a checked field into its only binary use after a call

Base 6e4f2373605d2b2c150d3a00c684335affaa1ae9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4c8410ba5846f6951d5c43ec264a1b1287eb26088bd4e1b5526f351a0f819696. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-fields/report.json) | 0 | 8 | 0 | 0 | 42.733 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 38.978 |
| [Focused controls](controls/byte-check.json) | 10 | 0 | 0 | 0 | 6.137 |

10 of 18 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects get_tuple_element, bs_create_bin, allocate and call_ext in one function. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were compiled separately against the same installed inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 623 to 624 of 1248. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. The normalized instructions of demo:load_code/2 now match. Four additional generated-only keys are included in the ranking. The extra diagnostic change in ssl_config:group_pairs/1 is map printing order only. Both generated images have SHA-256 3ddfe2820eedfd1ba283c8af2afe5c56ca8b9706ae415753ca848e5329a112e9. The repeat-use negative control retains the live field and still differs in instructions. An initial diagnostic command supplied an unquoted S option and failed with unbound_var S in erl_eval. Quoting the atom produced the saved assembly.

Use the first destination of a single projection as the start of the stack pressure comparison. Preserve a checked tuple through the call and read into the dead result register on success. Build the binary in its outgoing argument with one live register. Advance the existing trim only through linear calls and copies, after proving there are no other reads or alternative entries. Keep failures, source locations and non-register segment operands intact.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 72/72 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent saved the field before the first call, built in the result register and trimmed late.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. Paired ERTS checks cover effects, repeat use, invalid tuples and a bad binary after the first effect. The OTP compiler SSA and assembly dumps also demonstrate sinking across an external call. All eight release modules ran module_info. Four also exercised attributes, formatting, mask expansion and an in-memory zip round trip. GUI calls were not exercised. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
