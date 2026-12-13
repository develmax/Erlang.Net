# Part 2126 — Schedule message dispatch and selective reply lifetimes

Parent c6936d61f500393caad55470ae563ac0fb3c4a1d. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA256 7AC524DA7D6DA8E82846B401F59CF092820C120213D8C1D7A140658374476AD3.

## Files

Fresh Erlang.BeamCorpus compilation at 09:59 MSK. [Twelve files](sample/byte-check.json) in 4.462 s with 10 Equal and 2 Different (exit 1). [Three separate controls](controls/byte-check.json) in 0.952 s, all Equal. Both scopes have zero Unsupported and zero SourceRejected. [Only diameter_etcp changed](final-physical-delta.json). Gained one and lost none. All 9,700 bytes match SHA256 80cb0ed090ba4df476553f839a8d0cf361fe2fdeee7095486f791423bc71e11e.

## Evidence

- [Parent failure](parent-focused.log) and [first candidate](single/report.json). Final [focused tests](focused.log) passed 66/66, including synthetic record dispatch and a negative case with two dictionary keys.
- [Instructions](instructions/entry-delta.json) advanced from 230 to 241 of 266. The 32/32 diameter_etcp functions include both generated closures. [Remaining differences](instructions/differences.tsv) comprise 25 reference entries and one extra.
- The [first VM probe](native/reference-race.log) expected a fixed failure reason after a process had already exited. The pinned VM delivered noproc. The [corrected probe](native/diameter_etcp.eval) verifies refusal directly via the listener and waits for an acceptor before connecting. Separate [reference](native/reference.log) and [candidate](native/candidate.log) VMs agree on loading, local listen, connect, data delivery, close, preserved unrelated messages and invalid dispatch.
- Source admission and SDK style passed. Readiness retains the Part 2071 historical full baseline. No fresh full regression or release-wide acceptance.
