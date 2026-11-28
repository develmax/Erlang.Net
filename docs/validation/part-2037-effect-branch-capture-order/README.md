# Part 2037 — Reserve checked list-arm captures in source order

Separate outgoing-only values from values carried past the ordinary call when a checked tuple-head branch builds a tuple from that call result. The register allocator reserves the survivors in pattern identity order. The checked list tail is a new value even when its X register already held the list argument. Physical stack numbering reverses the logical reservation, and independent stores and restores retain their existing scheduling. The effect and guard order stays intact. The pinned SSA dump shows the actual earlier argument and fresh-tail reservations in both arms. [Pinned reservation](pinned-reservation.txt) · [synthetic source](beam_two_effect_frames.erl) · [synthetic reservation](synthetic-reservation.txt) · [original allocation trace](allocation-trace.log).

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 70 | 54 | 16 | 0 | 0 |
| Candidate | 70 | 55 | 15 | 0 | 0 |

The explicit uncached candidate comparison takes 11.794 seconds with one worker. Only user_sup changes bytes. All 5,624 bytes now match, including the former Code and Attr differences. A separate capture from the same compiler writes the generated image before comparison and produces the same SHA-256 as the Windows OTP file. The complete check_flags/3 disassembly also agrees. [Identity](identity.json) · [scope](modules.txt) · [parent](baseline.json) · [candidate](candidate.json) · [timings](candidate.json.timings.json) · [delta](delta.json) · [hashes](byte-hashes.txt) · [prior instructions](baseline.flags.terms) · [candidate instructions](candidate.flags.terms) · [OTP instructions](otp.flags.terms).

Six scoped managed tests pass, including both effect arms and the guarded fallback. Two earlier attempts to sort captures without distinguishing the live range failed the new allocation assertion. A concurrent build also hit Windows commit pressure. Retrying the needed projects with single-worker builds recovered validation. Pinned ERTS loads the actual generated release image, executes delayed registration and restores the previous user process, then independently spawns a relay and forwards a message. Source-layout formatting after the compiler build affects whitespace. [Focused tests](focused.json) · [first assertion](targeted-first.log) · [second assertion](targeted-reordered.log) · [initial build error](initial-build-error.log) · [build](lifetime-build.log) · [registration observation](wait-candidate.terms) · [relay observation](relay-candidate.terms).

The full project regression is independently running on the frozen Part 2033 tree. The full 1,366-image release acceptance remains open.
