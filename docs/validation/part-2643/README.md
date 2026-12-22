# OTP 29.2.1 baseline promotion

On 2026-12-22 the [reference](../../../reference-baseline.json) moved from [OTP-29.1.1](https://github.com/erlang/otp/commit/ad05823719d77c8faee87348ea39513d4e2f99c5) to [OTP-29.2.1](https://github.com/erlang/otp/commit/6c3c93a67d57d665c2fe204fcf587cb22eaf328f). The SDK remains 10.0.400. The [updater](../../../tools/Build/Erlang.OtpUpdate/README.md) prepares a candidate. This promotion also includes the reviewed runtime and fixture changes.

## Evidence by revision

* The [compiler investigation](../part-2641/README.md) compared the full Windows set of 1,366 images. Target passes matched 1,201 whole files. All 165 differences were attributed to optimizer and documentation changes between the shipped prebuild and installed compiler. Reproduction with 1,362 earlier-profile inputs and four platform inputs matched 1,365 images, then all 1,366 with target schema generation. Keep the target optimization passes for ordinary builds.
* The C# experiment generated, compiled and initialized 1,366 definitions. It sampled four direct calls. The independent Managed selection audit matched 1,597 exports in 29 modules. Neither experiment executes every function.
* The [runtime and manifest audit](../part-2642/README.md) covers 16 added behavioral cases, 3,844 comparisons per backend, 6,427 provider files, 3,051 imports and 1,728 named test digests. BackendSelection retains its frozen 29.1.1 fixture. Historical audit scopes keep their original versions. The new cmp_term/4 registration needs further verification.
* [Candidate CI](https://github.com/develmax/Erlang.Net/actions/runs/51030126047) passed 15 jobs at `e91cacf499b653f623d3fe927332958e3804c36b`. The first promotion commit kept the same src, tests and workflow trees. Subsequent PR checks required updates to CI inputs and the DETS observer fixture. See [parts 2644 and 2645](../../changelog/0218.md). To refresh [module readiness](../../MODULE_READINESS.md), the repository shard merger rechecked the head, catalogs, selection, uniqueness and passing status of the three fresh Windows handoffs (7,861 platform, 1,696 terms and 1,189 tooling). The report uses these 10,746 tests. Linux covered original resource controls. See the pull request checks for validation of the combined revision.

## Review and rollback

Verify the pinned tag and commit together, then compare the original library manifests, compiler generation, boot data and [API report](../../API_COMPATIBILITY.md) as one change. Check the fresh Windows join, Linux controls and original OTP comparisons on the proposed revision. A rollback must restore the prior tree including its fixtures and generated outputs. Changing only the pin leaves inconsistent inputs. No package publication is part of this change.
