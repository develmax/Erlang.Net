# Part 2134 — Numeric state and selective receives

Base f44bbb7289899d4a2ac8715f2f759e2fcdb4ec15. Pinned Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 F1908056233786516747BBD1CCA2FA3B33D4CDA5BCA8A92A15BBEEE493020362, SDK 10.0.400, runtime 10.0.11. Local checks on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](compiled/byte-check.json) | 2 | 39 | 0 | 0 | 6.105 |
| [Previous matches](controls/byte-check.json) | 22 | 0 | 0 | 0 | 3.974 |

Fresh isolated compilation without a compilation cache. The two directories contain manifests, receipts, compiler digest, driver output and independent physical byte comparisons. New matches random and dbg_debugged. Zero losses among the seven previous gains, twelve initial images and three separate controls including prim_eval from assembly. Total 9/48 in the Part 2129 scout.

- [Normalized entries](delta.json) rose from 272 to 282 of 553 across 41 files. The 48 paths now have 374 of 645 equal functions. [First differences](differences.tsv) and [groups](groups.json) include missing and extra entries. The reader from rank-opcode-differences.eval reused reference disassemblies.
- [Native behavior](native/results.json) paired original and generated images on Windows ERTS with one scheduler per process. Each pair loaded and returned identical output. The random probe exercises dictionary and explicit tuple states, both seed forms, invalid inputs and error ordering. The debugger probe uses the same [controlled peer](native/dbg_ieval.erl) for both runs. It checks selective receive, retained nonmatching messages, nested receive, commands, exceptions, dynamic application and process death. This isolates the protocol from a full debugger session. The [fixture](native/state_math.erl) varies operators, arity, scaling and private monitor dispatch. Pinned erlc compiled the fixture reference and peer.
- Initial [C# compilation errors](initial/first-build.log) involved pattern qualification and a clause traversal overload. [The new test failed on the parent](initial/parent-focused.json). The [first fixture probe](initial/exercise.eval) expected badarith from abs on an atom. [Both images](initial/exercise-native.json) returned badarg. The corrected assertion passed and the initial output logs are preserved.
- [Explicit harness selection](selected-tests.txt) passed 763/763 in five batches. SDK layout, [source admission](source-admission.json), [resource plan](source-resource.json) and [MFA bindings](mfa.json) passed. CI changes are hashes only. [Readiness](readiness-result.json) retains the immutable Part 2129 full managed report as both historical evidence and delta baseline. No full project regression or 1,366-file acceptance in this iteration.
