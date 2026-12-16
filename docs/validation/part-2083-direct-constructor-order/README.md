# Part 2083 — Reuse checked tagged tuples and order disjoint list constructors

Parent `23b3e8423a5f2c3cc028a95148137e195c015088`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `0513C8A5EC6C715F384F753C73103802A4AAB31A3531784F255140DC29617CE7`.

The entry alias matcher now accepts mixed literal and bound-variable tuple fields. Equality uses the original field order and value. A different literal or reordered fields still require a new tuple. The checked cons classifier now admits a checked tuple or literal head. Both the dedicated planner and the generic entry emitter can lower disjoint cons and nil clauses with the cons first. Fresh bindings and the existing nil fallback proof preserve the rejection path.

## Whole files

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 0 | 12 | 0 | 0 | 5.49 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.05 s |

Zero whole-file matches gained or lost. Nine measured images reproduce the parent bytes. The changed images are log_mf_h, net_adm, and xmerl_sax_old_dom. log_mf_h drops from 8,740 to 8,724 bytes, with 8,592 in the reference. The other two changed images keep their previous lengths. [Final selection](modules.txt) · [Whole-file report](candidate/report.json) · [Control report](controls/report.json) · [Physical delta](physical-delta.json).

## Instructions and behavior

The complete normalized log_mf_h:handle_info/2 body now agrees with OTP. The previous read_index_file/1 body stays equal. The xmerl_sax_old_dom:parse_attributes/6 entry now takes the cons branch first, as in OTP. Projection scheduling and frame width still differ. The changed net_adm:do_ping_1/3 block reassigns physical Y homes for its live values. Its frame scheduling still differs from OTP. [Parent functions](baseline-functions.log) · [Final functions](final-instructions.log) · [Rank](rank.terms).

The updated permanent regression fails against the parent. The final compiler passes all 21 selected managed cases and the five additional related compiler cases. The independent fixture compares same-tag reuse, different-tag reconstruction, empty and populated lists, and function_clause on a rejected head. Windows ERTS prepares all twelve release candidates and loads the three changed modules. Their exported signatures and selected log rotation, XML attribute parsing, and network-administration results match OTP. The two fixture and release witness streams compare equal. [Managed result](focused.json) · [Dependency cases](dependencies.json) · [Parent failure](parent-focused.log) · [Windows ERTS](candidate-native.terms).

The diagnostic runner originally treated CRLF as separate Unicode grapheme delimiters, expected a tuple from erlang:prepare_loading/2, and let the intentionally malformed IP error escape. The final runner splits the manifest as bytes, checks the preparation reference, and captures the error reason from both VMs. [Diagnostic errors](diagnostic-failures.txt).

## Delivery gates

The build passed with zero errors and warnings. Thirteen source-admission groups and the 5,773 Resource529 dependency rows passed. Workflow changes refresh the three corresponding hash pins. The historical Part 2071 complete managed report remains the readiness source. The CLI reports 733 registered MFAs with zero delta. The full project matrix and the 1,366-file byte acceptance remain open. [Build](build-final.log) · [Source admission](source-admission.json) · [Resource admission](source-admission-resource.json) · [Readiness](readiness-result.json).
