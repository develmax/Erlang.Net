# Local files, compression and random state

The linked Release tests use fresh OTP 29.2.1 results on Windows x64. The Managed and Beam columns in [the receipts](results/) identify the selected implementation of the target on .NET. Both can depend on shared C# primitives. For zlib the linked driver selects only C# and uses original test code. A compiled Erlang guest also calls rand. These routes include the BEAM engine. The [pure receipts](results/pure/) cover a separate source copy containing six managed projects and no original source tree, images or BEAM executor. The pure drivers compile five or six of those assemblies and exercise the indicated C# contracts independently.

| Contract | Results shared with the pure driver | Additional linked check |
| --- | --- | --- |
| [Local file](results/file.json) | 1,473 observations, four owner episodes | Ten direct suite callbacks and directory effects |
| [Relative position](results/relative-position.json) | 68 seeks across four kinds of descriptor | Also replayed with compressed files |
| [Delayed writes](results/delayed.json) | 207 operations in 15 groups, nine owner episodes, lock contention and stale timers | Two file suite callbacks |
| [Compression](results/compressed.json) | 366 operations, 25 state calls and 11 owner episodes | Seven callbacks including concatenated gzip members |
| [RAM files](results/ram-file.json) | 354 calls, ownership and 12 protocol examples | Eight callbacks with 44 I/O requests, plus a separate sparse comparison on .NET |
| [Directory operations](results/filelib.json) | 387 fixed and 485 live observations | Eleven selected suite cases |
| [Random state](results/rand.json) | 1,535 calls with 298 caught exceptions, state transfer and interruption | [Compiled guest](results/rand-local.json) exercising ten seeds and user callbacks |
| [zlib](results/zlib.json) | 1,227 observations across 181 sequences, four ownership scenarios, 642 encoder and decoder comparisons in the matrix | 24 of 25 callbacks plus a separate captured workload |

Counts describe the individual programs. Several reuse an input or exercise the same operation from different callers. They cannot be added to the permanent test count.

## What changed

The local server owns a descriptor per open and follows the device owner. Raw and server handles now take separate paths through buffering and file primitives. For a floating relative position, the positioning primitive must reject the argument after the read buffer has been discarded. Eight rows of the first 36-case run differed. The expanded case also exposed lock inversion on a repeated seek. The integrated 5,053-byte trace matches OTP in each route. The checks retain server liveness, position, results and close status.

Delayed writes must keep the payload alive across a producer collection and owner shutdown. The tests force collections on both sides of the transfer, observe visible bytes, contend on the buffer and reopen the file exclusively. Compression adds streaming reads and writes, failure, flush, seek and exit handling. The RAM driver uses sparse 1,024-byte pages and validates explicit offsets and partial vector writes. Its large sparse boundary is a .NET cross-check. No native 2 GiB allocation was requested.

In the fixed directory contract, 308 successful results and 79 errors match OTP. In the live tree the corresponding counts are 471 and 14. Each live ETF includes paths in a fresh work directory. The linked and pure byte counts differ, and each capture matches its own freshly generated reference. All routes produce the same seven paths with the pre-existing regular file preserved. This Windows account could not create a directory symlink. The suite harness confines fixture changes to the test tree. Separate checks are still needed for symlinks, native filename encodings, other platforms, parallel filesystem changes and wider loader behaviour.

The rand implementation uses a private registration to authorize direct calls to its own handlers. A user-supplied local identity cannot acquire that authority by matching a name. The guest exercises forced collections between draws, dictionary state and an external callback that replaces the current state.

The selected zlib callbacks produce the same 67,004 bytes as native OTP. The unchanged `api_deflateParams/1` previously exceeded its one-minute timetrap. Its replay covers 6,947 individual zlib calls on 1,009 streams and matches the complete 33,471,569-byte result, with references checked by identity before substitution. Keep the original timeout open. The direct callbacks in this report do not run the complete Common Test application.

## Reproduce

Use Python 3.12 without optimization, SDK 10.0.400, a Windows OTP 29.2.1 installation, a Git repository containing the OTP tag and the newly built mixed Release output. Run from the repository root with a fresh folder under `artifacts`. The native tools generate expectations and compile test guests. The standalone replay uses the reduced source tree.

```powershell
$io = "docs/validation/part-2748/io"
$out = "artifacts/io-2748-replay"
$env:DOTNET_DefaultStackSize = "2000000"
$cases = "file", "filelib", "relative-position", "delayed", "compressed", "ram-file", "zlib", "rand"
py -3 -B "$io/strip.py" "$out/source"
if ($LASTEXITCODE) { throw "strip" }
py -3 -B "$io/replay.py" linked $dotnet $otp $otpSource $mixed "$out/linked" @cases rand-local
if ($LASTEXITCODE) { throw "linked" }
py -3 -B "$io/replay.py" pure $dotnet $otp $otpSource "$out/source" "$out/pure" @cases
if ($LASTEXITCODE) { throw "pure" }
```

Use the following separate command to include the timed callback. The other receipt files stay available if the callback exceeds its limit.

```powershell
py -3 -B "$io/zlib/run.py" all $dotnet $otp $mixed $otpSource
```
