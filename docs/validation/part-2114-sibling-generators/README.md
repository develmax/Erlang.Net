# Part 2114 — Lift sibling list generators with dynamic producers and retained cons cells

Parent `8d1c7739a0776c372791ebd5d1bfbbb4ee24d081`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct C# compiler SHA-256 `A0CFC4B39C2FD286F7C337B00C0A419D0A066620EFDE9619C575AD42DC814925`. SDK 10.0.400.

The parent evaluates the dynamic remote source once, before the generator binds its pattern. The existing lexical capture analysis separates variables introduced in a sequential element from captured values. A relaxed cons alias with a guard can return the whole cell. A mismatch or false guard skips the row. Protected contexts and unsupported sources retain the existing path. The implementation reuses recursive list lowering and definition numbering with the pinned v3_core lc_tq1 as the reference.

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 4.9626116 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 1.0198277 s |

Only EUnit matches in the twelve. Zero gained or lost. The cprof file grew from 10,316 to 10,436 bytes against a 10,320-byte reference. Its Code payload fell from 1,917 to 1,905 bytes against 1,783. The helper names and local table entries now exist. The entry frame width fell from seven to three and ImpT and Line now compare equal. AtU8, Code, ExpT, FunT, LocT, Attr and Type still differ. [Hashes](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json) · [Parent instructions](instructions/generators.parent) · [Candidate](instructions/generators.actual) · [Reference](instructions/generators.ref).

## Cumulative instruction diagnostic

[Function counts and changes](instructions/entry-delta.json) compare the same twelve images from Part 2109 with Part 2114 by module, function and arity. Each listing rebases local labels and ignores the lambda digest. All other printed operands, line entries and instructions must agree. Cached reference listings and unchanged candidate listings were reused. Whole-file acceptance always uses the fresh BeamCorpus comparison above.

Of 266 reference functions, matches increased from 177 to 181. Four gained and zero lost. No reference function is missing. [Open differences](instructions/differences.tsv) lists all 85 unequal reference functions and two additional local functions with the first differing instruction. The [opcode rank](final-rank.terms) groups opcode changes independently of operand differences. A changed label can precede a downstream difference in allocation or clause order.

| Priority | Compiler work | Evidence and scope |
| --- | --- | --- |
| 1 | Clause selection and placement of checked projections before frame allocation | Five functions across diameter_etcp, httpd_script_env and log_mf_h. The two build_dom branches also require delayed projections and correct failure labels |
| 2 | Generator input proof and relaxed skip branches | Seven cprof comprehension helpers and the strict sys_messages helper. Three new cprof helpers allocate before testing the list |
| 3 | Frame width, slot order and trim | Five excess initial allocate widths in four modules. Two net_adm list entry schedules now need different slot numbering |
| 4 | Local call reachability and final table order | Extra snmp_app error_msg/2 and sys_messages quote_source/4. Resolve before comparing atom indexes and derived hashes |

## Behavioral checks

The [Windows probe](native/cprof.eval) loads each image in a separate one-scheduler ERTS process, checks empty reports, enables a call counter, calls an alias twice and checks limits below, at and above two. [Candidate](native/candidate.log) and [reference](native/reference.log) match.

The added sibling case [fails on the parent](parent-focused.log). [All 25 focused cases](focused.log) passed with the new DLL. They include dynamic producer failure, protected calls, malformed generators, row order, lexical captures and strict sibling controls. [Compiler](build.log) · [Harness](test-build.log) · [SDK layout](style-check.log) · [13 source checks](source-admission.json) · [5,779 Resource529 rows](source-resource.json). [Readiness](readiness-result.json) retains the Part 2071 full managed baseline. The complete regression and full release comparison remain open.
