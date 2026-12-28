# Receiving compiler and type terms in their target VM

The [transport report](results.json) compares the existing graph, pretty printer and compiler type captures in fresh runtimes. The [source fixtures](../../../../../tools/Validation/Erlang.DirectOtpCompatibility/map_transport_capture.hrl) call the same Windows OTP 29.2.1 APIs with ERTS 17.1.4. They use the original graph inputs directly, without checking an expected order of atom names. The previous controlled and ambient profiles are unchanged.

## What changed

The default ETF representation of a small OTP map can preserve the order of its keys in the sending VM. Deterministic ETF sorts the keys and can change the order of the first occurrence of an atom in the stream. A receiving VM allocates atom identities in its own table. Those identities affect flat map traversal. For this corpus, the graph stream first introduces the five vertex names in the order `c,b,a,d,e`. Its deterministic equivalent introduces them as `a,b,c,d,e`. The record field names first occur as `f,g` in both type streams.

The [validator](../../../../../tools/Validation/Erlang.DirectOtpCompatibility/CaptureTransport.cs) performs one complete decode in the receiving VM. It never registers a list of names or reorders the decoded keys. The original deterministic capture is separately decoded on the host for a full term equality check before any call is replayed. Both compiler profiles use the existing validation-only function identities. A changed input with its first two calls swapped must fail the equality check for each profile and mode.

OTP also checks byte equality between the deterministic encoding of the received wire terms and the canonical encoding of the original terms. The canonical inputs are compared byte for byte by digest with the earlier captures. The [archive](archive.json) records the original output hashes and the hashes of the files normalized to LF.

The [legacy check](legacy.json) recaptured all five affected profiles with the shared fixture helper. Their ETF digests stayed identical. The ordinary Managed validation tool replayed all 24,699 calls with the original options and matched all 3,344 exception traces. The focused runs used a rebuilt validation tool against existing 124-module binaries.

## Measurements

Each cell counts matching results and full exception traces. The compiler profile covers 83 public functions and 631 exception cases. The type profile covers 28 public functions and 267 exception cases. The BEAM column runs the original images on .NET. The isolated column runs the generated C# with the BEAM engine and original images excluded and PATH and Erlang environment variables cleared.

| Capture and decoder | Managed | BEAM | Isolated |
|---|---:|---:|---:|
| Compiler, original ambient host | 3247/3297 | 3252/3297 | 3247/3297 |
| Compiler, deterministic ETF in VM | [3252/3297](compiler-Managed-canonical.json) | [3252/3297](compiler-Beam-canonical.json) | [3252/3297](compiler-Isolated-canonical.json) |
| Compiler, default ETF in VM | [3297/3297](compiler-Managed-wire.json) | [3297/3297](compiler-Beam-wire.json) | [3297/3297](compiler-Isolated-wire.json) |
| Types, original ambient host | 3923/3924 | 3924/3924 | 3923/3924 |
| Types, deterministic ETF in VM | [3924/3924](types-Managed-canonical.json) | [3924/3924](types-Beam-canonical.json) | [3924/3924](types-Isolated-canonical.json) |
| Types, default ETF in VM | [3924/3924](types-Managed-wire.json) | [3924/3924](types-Beam-wire.json) | [3924/3924](types-Isolated-wire.json) |

The 45 remaining differences with deterministic input in the receiving VM are graph enumerations. All corresponding exception traces match. The previous host-side type difference was a stack frame selected after an earlier field failed. All values and reasons in that profile already matched. A different history of atom creation, including unrelated terms appearing earlier in a stream, can still change the order of map iteration. No runtime ordering rule changed.

## Reproduction

From the repository root, use PowerShell 7.4+, SDK 10.0.400 and two fresh output directories. The first command builds the ordinary and isolated validation tools and runs the existing reference profiles. The second runs just the new [transport checks](../Compare-MapTransport.ps1).

```powershell
$proof = './docs/validation/part-2750/direct-otp'
& "$proof/run.ps1" -OtpCheckout ../otp -OracleBin $OracleBin -ObserveAtomOrder -Output artifacts/reference
& "$proof/Compare-MapTransport.ps1" -ReferenceRun artifacts/reference -Output artifacts/transport -OracleBin $OracleBin
```

For separate invocations, use `-Step Capture` once, `-Step Replay` for the requested combinations, then `-Step Report` on the same output directory. The replay step accepts `-ModuleProfile`, `-Mode` and `-Encoding`. The report requires all 18 outcomes, including the six rejections. The [assembler report](../assembler.md) describes the 124-module base. The transport check changes only the validation tool and its fixtures.
