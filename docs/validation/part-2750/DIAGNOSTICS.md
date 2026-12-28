# Additional reduction and loading profiles

These runs use the same Release inputs as SEQUENCE.md.
The integer work measurements and list-loading diagnostics have independent
controllers. Keep the failed diagnostics alongside the 14 default profiles.

## Arithmetic in live processes

A fresh run of all 18 workloads agreed at every sampled operation.
The signed integer inputs include shifts, guards, carries, aliases,
exact negative powers of two, failing operations and saturation.
The OTP 29.2.1 scheduler repeats agree byte for byte with the earlier
reference and the current .NET process. Each BEAM caller selects the
managed erlang module. The arithmetic implementation charges the work
of the actual paths, including temporary digit counts, identity paths,
saturation, shared quotient and remainder work and copied match-spec
results. A temporary guard does not charge work to the observing actor
for arithmetic performed on another process.

| Workload | Earlier matching costs | Current matching costs and values |
|---|---:|---:|
| Instructions, exports, paired operations, slice | 1,372/4,903 | 4,903/4,903 |
| Guards, signed shifts, exceptions, match_spec_test | 477/676 | 676/676 |
| Digit boundaries, carries and aliases | 593/2,170 | 2,170/2,170 |

The separate 156-row spec group in the ETS replay started at 41 matching
costs. After the arithmetic and copied-body changes it reached 56. After
the ETS changes all 156 agree. These observations are excluded from the
7,749 arithmetic total. The guard-specific control in the 676-row group
uses a distinct guest.

## Loading and collection diagnostics

The explicit --profiles cold unreserved repeat returned 1 because both
comparisons still differ. All observations completed. The managed and
original BEAM list providers on .NET agree byte for byte in each such
case. The two native scheduler repeats also agree with each other.

| Diagnostic | Matching charges per provider | Remaining differences |
|---|---:|---|
| cold at 233 words | 35/39 | seq/2 with 7, seq/3 with 9 and 11, equal endpoints with zero step at 12 |
| cold at 610 words | 39/39 | Final heap history |
| cold at 17,731 words | 39/39 | Final heap history |
| unreserved | 37/39 | seq/2 with 5 costs 5 on OTP and 11 on .NET. seq/3 with 9 costs 6 on OTP and 17 on .NET. |

The cold worker lets OTP load seq_sites on first use. The .NET worker
already has both images installed. All three initial worker snapshots
agree. For the 233-word worker the final native snapshot is
{3,233,609,376,0,86,136,98} while the .NET snapshot is
{3,376,986,610,0,43,112,130}. Explicitly preloading that caller in
OTP makes all 117 worker costs and all complete snapshots match.
The unreserved case measures calls on the controller itself.
Both providers still agree on all 14 unreserved error frame pairs.

This does not establish general cold loading or collection equivalence.
No charge offset, timeout change or ignored row was applied. The primary
actors and sites profiles remain independent controls. The failed cases
are retained in seqdiag1 and the individual costs and snapshots appear
in site-evidence.json. The earlier arithmetic receipts, mismatch counts
and input identities are compared in arith1-baseline.json.
