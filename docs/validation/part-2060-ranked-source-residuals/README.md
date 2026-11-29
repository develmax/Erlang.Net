# Part 2060 — Verify 48 source-pass residuals

The four-worker source compilation covers 48 files that were Different in the frozen full direct comparison. The selection is ordered by retained direct compiler timings, with separate generated-output and native-probe paths. Every complete generated image matches the installed pin. Setup took 13.744 seconds and uncached comparison took 3,187.028 seconds.

| Equal | Different | Unsupported | SourceRejected | CompilerError |
| ---: | ---: | ---: | ---: | ---: |
| 48 | 0 | 0 | 0 | 0 |

Two images already had source-pass matches in earlier scopes. The other 46 add distinct exact observations relative to the direct baseline, and no observed match is lost in this selection. The separate source compilations through this checkpoint cover 116 distinct former direct differences. The 541/1,366 figure remains the last completed full direct measurement. Whole-file equality in this scope also verifies the complete Code sections. [Manifest](modules.txt) · [raw results](candidate.json) · [timings](candidate.json.timings.json) · [scope and identities](identity.json).

Windows ERTS prepares all 48 files and checks the actual loaded modules' exports. Four initial sticky-directory errors were retained and retested after unstick in isolated sessions. All four retakes load the candidate and match exports. The TFTP binary callback also agrees on full-block continuation, final block, assembled output and rejected input, without opening a socket. [Native admission and digests](native-results.jsonl) · [runtime probe](tftp-native.eval) · [outcomes](tftp-candidate.terms).

The static provider audit compares explicit qualified calls in the 104 managed definitions against the compiler host registry. It records 6,358 syntactic sites and 63 absent signatures, with caller MFA sets. The provider includes file compiler modes, listings, profiling, debug encryption and arbitrary code loading outside the current forms-to-binary path. The static result does not establish executable reachability, and dynamic applies are outside its scope. No speculative host stub or runtime change was made. Use a concrete compiler failure and the actual release parameters to activate a dependency correction. [Audit report](provider-audit/report.json) · [diagnostic source](provider-audit/audit-source.cs.txt).

The two remaining targeted scopes and the frozen repository regression run separately. The full uncached candidate comparison has been queued behind the measured targeted scopes. This checkpoint adds scope evidence and does not repeat the full project regression.
