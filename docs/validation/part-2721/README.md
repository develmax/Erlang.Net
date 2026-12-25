# Part 2721 - Linked processes and nested proc_lib failures

A managed protected invocation now keeps its two locals and saved continuation live during the target call. The frame unwinds before the outer exit handler runs. The previous build failed the nested comparison with 29 words instead of 32 in the first report.

## Reproduction on Windows

From the repository root use Python 3.10 or newer, the Release test output, a .NET 10 executable and the OTP 29.2.1 installation's bin/escript.exe.

    py -3 docs/validation/part-2721/run.py RELEASE_DIRECTORY DOTNET ESCRIPT

The driver builds a standalone probe and uses the existing test assembly's internal connection fixtures. It starts isolated OTP peers with a temporary loopback EPMD, a fresh cookie and file-only hostname lookup. The managed endpoints exchange distribution packets through the in-process test controllers. This comparison runs the two implementations separately.

## Results

| Topology | Observed on both sides |
| --- | --- |
| Three unregistered workers | Labels 3, 2, 1 |
| Eighteen workers | Labels 15 through 1 in descending order |
| Second worker traps exits | Only label 1 |
| First and third workers linked | Labels 3, 2, 1 exactly once |
| Hidden remote worker | No neighbour entry, linked exit delivered |
| Visible remote worker | One entry with the remote PID, linked exit delivered |

The local comparison checks neighbour key order, queue length, initial call and label order. The managed probe also checks ancestor identity, registration, trap flags and PID association. Workers retain a private message. Neither messages nor full dictionaries occur in the neighbour fields. Host callback resource counters and current functions are outside this comparison.

The nested probe calls wake_up from init_p with an unregistered parent. Both reports retain the child PID, parent, initial call and exception frames. The driver checks the stack values and prints reduction differences separately.

| Report | OTP stack | Managed stack | OTP reductions | Managed reductions |
| --- | ---: | ---: | ---: | ---: |
| Inner | 32 | 32 | 32 | 33 |
| Outer | 29 | 29 | 198 | 60 |

The outer snapshot includes work done by the inner report and logger. That work is only partially charged in the managed implementation. The two reduction differences remain open. No full-ledger promotion is implied.

The Part 2720 comparison, 500-word minimum run and 32 caught exits passed with the rebuilt managed Stdlib (SHA-256 710EC37BC48AD647178D72980C556E02DE551952D9909819AAF45465C4FB3829) in the previous Release test output. The full repository suite remains pending.

All 541 distinct focused tests from Parts 2717 and 2720 passed.
