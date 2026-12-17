# Part 2438 — Share setup state across successful publication and both failure exits

Base 99002c21acafb2ad2eb5618d6663c75e1718cae6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0b30fcc47405506d7f7624a50094a4ec71f936836a693d1b3fc6bb20542e58e8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.107 |
| [Candidates](package/byte-check.json) | 48 | 0 | 0 | 0 | 17.153 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 8.167 |
| [Additional controls](remaining/byte-check.json) | 796 | 0 | 0 | 0 | 294.195 |

850 of 850 whole files agree. New whole-file match for application_master.beam, 15832 bytes, SHA-256 b15bd3f3d0f863afe11f30e231f4ecc9c14a14f34b58054cd22f563f9a147eb5. No file losses. The [control filter](controls.eval.txt) selects heap frame, record update, trim and badrecord. One worker per focused list, two for the additional controls. The control lists are disjoint.

The [next 25 modules](next-scope/modules.txt) from the [remaining 516](next-scope/remaining.txt) ran separately with the same compiler in 18.578 seconds. [Raw comparison](next-scope/probe/report.json) recorded zero equal, 24 different, zero unsupported and one source rejection. The merl_transform parse transform is still unsupported (ERL003). [Normalized instructions](next-scope/probe/queue.json) matched 379 of 679 functions. [First differences](next-scope/probe/groups.json) group 300 other functions by opcode pair. No runtime tests for the 25. This leaves 491 modules outside this measurement. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1648 to 1649 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). init/3 now matches in the normalized comparison.

Track the two group leader reads on separate edges. Build the record from its declared fields, preserve the whole result on the failure continuation, and reuse a checked result tuple only on its matching edge. Use closed local return evidence before omitting a success match.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated the record check and kept the full setup frame through both exit paths.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check successful publication, explicit error, two unexpected returns and the timing of the initial reply before an invalid record. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
