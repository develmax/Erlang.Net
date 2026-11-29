# Part 2036 — Separate a checked call result from the retry value

When a call result qualifies the success arm and the retry arm still reads the prior stack value, give the values separate homes before the test. Trim the frame on the success arm and keep the original value on the retry arm. The shared ownership walk must prove the frame and the pattern must expose an immediate self-restarting wait. A retry arm that overwrites the prior value has no such requirement and is left alone. The move-and-trim sequence follows the liveness and relocation rules in pinned OTP beam_trim.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 70 | 54 | 16 | 0 | 0 |
| Candidate | 70 | 54 | 16 | 0 | 0 |

The explicit uncached candidate comparison uses one worker and takes 13.847 seconds. Only user_sup changes hash, with zero new or lost whole-file matches. The parent's wait_for_user_p/1 retains a one-slot frame and writes the checked result after the test. The candidate restores the exact pinned 2-slot layout, move order, trim and retry with identical complete disassembly for this function. [Identity](identity.json) · [scope](modules.txt) · [parent](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [parent disassembly](baseline.wait.terms) · [candidate disassembly](candidate.wait.terms) · [OTP disassembly](otp.wait.terms).

Six selected managed tests pass, including the positive frame split and the negative overwrite case. The candidate, parent and OTP release image all load into isolated Windows ERTS nodes, wait for delayed registration, run the configured callback and restore the previous user process. The compiler build and layout checks passed. Layout formatting after the build affects whitespace. [Focused checks](focused.json) · [build](build.log) · [native probe](user-wait.eval) · [parent observation](baseline.native.terms) · [candidate observation](candidate.native.terms) · [OTP observation](otp.native.terms).

The known check_flags/3 slot order still differs. Whole release acceptance remains open.
