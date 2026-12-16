# Part 2410 — Separate lifted capture slots from continuation operands

Base 1b4877ddc61ca849df2e34735b5ff1b217eb7288. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9dd968336508ba03bb9e3fddc6fc34ce26f707971bab8fd4d47d4008073838a2. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 18.107 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.319 |
| [Focused controls](controls/byte-check.json) | 183 | 0 | 0 | 0 | 62.065 |

228 of 231 whole files agree. Gained diameter_make.beam. No losses. Both complete files contain 13,036 bytes with SHA-256 6f4b2f392697848e2c3c8a161d52d92a04b33e7de93d175fb486229a1335ef8e. The [control filter](controls.eval.txt) selects two captured values, external list subtraction or a closure with trim and a tail external call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1601 to 1603 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The lifted fold callback and its parent now agree.

Split list length, atom and catch-all columns before allocating frames. Check the first cell from the nonempty mapper proof, keep the remaining badmatch edge and release each dead prefix before a fold. Order free names of nested sequential call results using the existing atom order. Resolve captured operands from the lifted parameters and save only values live beyond subtraction. Ordinary calls keep their existing allocation.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 17/17 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. CS0119 in the mapper proof required an explicit Erlang.Pattern.Variable type. The first two previews ordered the captures correctly but later canonicalization undid the planned order. An isolated trace initially lacked the runtime dependency. Restoring the unchanged dependencies confirmed the lifted plan was selected. Preserve that reservation when the call consumes a formal and a capture. Matching all normalized instructions still left different physical function indices. Schedule a generator callback before siblings and visit the literal column before the list in the reverse schedule. The parent conflated ordinary parameters and appended captures. No control combined subtraction with both local tail and external calls. The wider selector includes all two-value captures and ordinary subtraction calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The second fixture checks a two-cell zipper, captured fold, named callback and bad_generator. The first fixture compares a lifted closure with an ordinary function, preserves multiplicities and checks badarg. Public calls exercise parsing and flattening with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
