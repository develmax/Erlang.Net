# Part 2061 — Verify early source admission and update the residual worklist

The diagnostic copy of Erlang.BeamCorpus uses the real source discovery, generated-source rules, include maps and Part 2057 compiler. It stops after the production abstract-form preparation call. The full manifest yields 1,365 Prepared source inputs and one AssemblyProfile. There are zero MissingForms, NoProfile, SourceRejected or CompilerError observations. One worker takes 301.758 seconds from launch to exit. The first diagnostic build missed the source digest helper and Erlang namespace import. The corrected copy uses the same compiler assemblies. This check creates no BEAM images. [Raw admission report](admission/admission.json) · [receipt](admission/receipt.json) · [first build error](admission/initial-build.log) · [diagnostic delta](admission/admission-only.patch).

The pinned release contains fifteen section names. All 1,366 files carry Code, Attr, CInf, Dbgi, Line and Type. The 1,365 source profiles use debug_info, and 322 supply the explicit sys_pre_attributes transform option. The profile inventory has no compressed_literals, encrypt_debug_info or listing option. Source-defined options are outside that census. The compiler matches section content during the running whole-file comparison. [Section roster](chunks/roster.json) · [profile option counts](options/option-counts.json).

The working list filters the archived Part 2049 module/function inventory by the 116 confirmed source-pass gains. It leaves 709 direct differences without an archived source witness. Rows are overlapping historical diagnostic families. Use the original function inventory with the excluded-path file for exact function keys and the retained ranking script to regenerate the filtered map.

| Direct diagnostic family | Images with an archived source match | Images awaiting a source witness | Remaining function keys |
| --- | ---: | ---: | ---: |
| Frame placement | 98 | 693 | 14,299 |
| Excess frame homes | 88 | 671 | 7,200 |
| Argument copies and frame initialization | 75 | 626 | 4,164 |
| Constructor and branch domains | 48 | 517 | 2,085 |
| Lifted and private function keys | 28 | 335 | 3,988 |

[Working paths](worklist/needs-source-witness.txt) · [archived gains](worklist/observed-gains.txt) · [family counts](worklist/remaining-summary.terms) · [unfiltered module and function inventory](../part-2049-rank-full-direct-residuals/rank-functions.terms).

The full uncached comparison started on six workers with the pinned compiler and provider. The completed 48-image scope supported starting it while the two smaller diagnostic scopes finish independently. The project regression continues separately on the frozen Part 2057 source. Source admission and section inventories provide no new byte or execution claims. [Full start identity](start.json) · [launch decision](queue-supersession.json) · [diagnostic hashes](identity.json).
