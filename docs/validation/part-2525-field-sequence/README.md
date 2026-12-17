# Part 2525 — Allocate tuple field calls and preserve nonempty reverse results

Base 64101c8d85699c477d1cd89f9815eb89eed09dc1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1c937224e4bcc89eba28f80a205d566a85d3e4f6b56273f949969a8b02e1af7e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 148.217 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 148.011 |
| [Focused controls](controls/byte-check.json) | 29 | 0 | 0 | 0 | 116.25 |

29 of 32 whole files agree. The candidates did not change status. The parent had lost xmerl_xpath_parse.beam relative to the Part 2507 inventory. The combined fix restores that control. No net loss or gain against the inventory on this selection. The [control filter](controls.eval.txt) selects an element BIF, allocation, local call and cons in one function. One candidate worker and one control worker. Source and output directories were separate. The parent was compiled on the three candidates. The control failure was bisected with the two successive compiler images. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 758 to 773 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 15 complete functions now agree across all three modules.

Read unary consumers of constant tuple positions in source order. The first successful element establishes a minimum tuple size. Only a proven index becomes get_tuple_element. Keep later checks in place after preceding calls, reuse the tuple slot at its last read and construct cons cells from results in reverse order. Fall back on other uses, non-fresh bindings and unresolved calls.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original field failure and a separate [projection regression](initial/initial-reverse/repro.json). 221/221 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled a result before reading the tuple for the last time and trimmed an extra Y slot. An isolated build reported CS0111 on a helper name already used for arithmetic projections. The tuple planner now has a distinct name. The first candidate missed the begin block around each list element. Unwrapping that block recovered fifteen functions. Controls exposed a prior one-bit Type regression in value/1. The generic producer fact introduced in Part 2524 hid nonempty reverse inputs from the projection analysis. Give that transfer priority over the general list result. A synthetic union distinguishes t_cons from t_list.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture checks a lower position, repeated reads, a tuple still needed in the result, failure before the first call, failure after a visible effect and a throwing first consumer. Three and four calls also match the normalized oracle. The negative fixture checked/1 retains two slots and still differs in instruction order. Both images of all three release modules exercised enc_AmmRequest, enc_ServiceChangeReply and failure cases of enc_ServiceChangeRequest, plus the prior length boundaries. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
