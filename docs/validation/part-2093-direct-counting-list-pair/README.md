# Part 2093 — Keep counted list pair inputs and the increment in registers

Source parent `f93d08e78a53fc1b9d7a436e226cae6e8e8b3aa5`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Delivery compiler SHA-256 `8D090740EDD5AC7765EEBA00D4F8CEE54313438B0FD777E7C09AF86AE47710B6`.

The direct emitter checks the cons arm before the disjoint empty list arm when binding a constructed case pair containing a counted list. It keeps both unpacked values in the GC-visible register prefix through the increment and builds the list before saving the two joined values. The proof requires fresh head and tail bindings and keeps the original term for case failures. The first experiment limited the shape to a checked record access and did not change Xmerl. Tracing showed that build_dom receives an ordinary bound variable at the pair binder. The final implementation accepts that ordinary case and uses the existing checked-record path where available. [Initial comparison](diagnostics/record-selector-probe.json) · [Selector trace](diagnostics/selector-trace.log) · [Candidate build_dom](diagnostics/build-dom.gen) · [Reference build_dom](diagnostics/build-dom.ref).

| Uncached input | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release paths | 1 | 11 | 0 | 0 | 10.6329582 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 1.3563994 s |

EUnit stays byte-identical. No whole-file matches gained or lost. Only xmerl_sax_old_dom changed, from 10,524 to 10,520 bytes against the installed 10,512-byte file. Eleven of its twelve normalized functions match. The whole selection still has 164 matching normalized bodies of 266. The remaining comparison in build_dom includes early event and state projections, the start-element frame and the end-element nested record update. [Whole files](candidate/report.json) · [Exact controls](controls/report.json) · [Digests](physical-delta.json) · [Instructions](final-instructions.log) · [Opcode rank](rank.terms).

All 37 selected compiler cases pass. The expanded permanent case rejects the parent and checks a bound head as a control. Windows ERTS prepares all fifteen measured images and runs the EUnit event log scenario. The Xmerl probes agree on DOM values, malformed attributes, empty and improper counters, the unmatched counter case and badarith. [Managed](focused.json) · [Parent failure](parent-focused.log) · [EUnit execution](final-native.log) · [Xmerl probe](xmerl-behavior.eval) · [Reference behavior](reference-native.log) · [Candidate behavior](candidate-native.log).

Build and changed-file style pass. Thirteen focused source-admission checks and 5,779 Resource529 rows pass. Readiness uses the immutable Part 2071 full managed evidence and retains 733 registered MFAs with zero delta. Full current-head CI and 1,366-file acceptance remain open. [Build](build.log) · [Source checks](source-admission.json) · [Readiness](readiness-result.json).
