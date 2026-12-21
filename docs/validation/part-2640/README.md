# Part 2640 · Full OTP upgrade rehearsal

Local Windows x64 run on 2026-12-21 and 2026-12-22. The detached candidate starts at Erlang.Net a969fecce918063731d94ebdf987fd943e09e902, pinned to OTP-29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. The [official OTP-29.2.1 release](https://github.com/erlang/otp/releases/tag/OTP-29.2.1) resolved to 6c3c93a67d57d665c2fe204fcf587cb22eaf328f. The active source tree remains pinned to OTP-29.1.1.

## Reproduction and scope

Follow the [command sequence](../../../tools/Build/Erlang.OtpUpdate/README.md). This run used the individual phases while developing the wrapper. The complete wrapper was syntax checked, with no second full run through the wrapper. The installed SDK was 10.0.404. The project pin is 10.0.400. Builds started from the external scratch directory. No hosted CI, full solution validation, non-Windows native tests or publication ran.

The updater regression repeated analysis and rejected malformed inputs. It verified 3,051 staged files and one deterministic BEAM probe. The [previous stage report](../part-2639/report.json) records the upstream delta. Preparation rechecked the Git tag, archive digest, import manifest and all 6,427 Windows provider files. [Prepared inputs](prepared.json) identify the archive, runtime image, PCRE2 and 301 modified paths in the pin pass, including 49 workflows. The independent reference verifier passed both unit tests. All 265 source headers and 29 generated public_key headers matched across runs.

The first runtime probe rejected stale resource bindings. The [rebinding pass](runtime-bindings.json) now derives them from the changed ERTS resources. The [boot table](boot.json) changed once then reached the same SHA-256 from a fresh 51-module run. Of those modules, 42 matched byte for byte and nine differed. Boot stability does not imply image equality.

## Image equality

| C# build profile | Identical files | Identical Code chunks |
| --- | ---: | ---: |
| [Target passes throughout](target.json) | 1,201 / 1,366 | 1,213 / 1,366 |
| [Base passes for prebuilt files and target passes for four platform files](profiles.json) | 1,365 / 1,366 | 1,366 / 1,366 |
| [Same partition with fresh target ASN.1 generation for schema-only input](regenerated.json) | 1,366 / 1,366 | 1,366 / 1,366 |

The [165 direct differences](target-differences.tsv) include 153 changed Code chunks. The release's windows.build.mk prebuild version is 10.0.4. The base project's older C# passes approximate that profile. Four platform paths come from wx.skip, megaco.skip and assembly source prim_eval.S. The control compiled 1,362 prebuilt images and differed only on ELDAPv3 in Attr and Dbgi. Inspection showed the older ASN.1 generator emitted 5.5.2 instead of 5.5.3. After observing that result, we added a separate rule for every shipped schema with an ebin image and no intermediate Erlang source. Only ELDAPv3 qualified. We independently recompiled it with the target generator. No rule tests image hashes to select a compiler.

The [final image inventory](images.tsv) identifies each path, profile and verified SHA-256. The independent verifier read every file again, checked the original hashes, rejected aliasing and compared the full sets byte for byte. No reference images supplied candidate bytes. The exact result covers this Windows release composition. It does not establish that target compiler passes alone reproduce the distributed prebuild, or that the runtime executes all modules correctly.

## Runtime and fixtures

- Prepared, generated C#, compiled with Roslyn and initialized 1,366/1,366 each. Per-module definitions were loaded from the generated assemblies. Direct calls to queue:reverse/1, gb_trees:lookup/2, gb_sets:is_element/2 and ordsets:union/2 matched OTP terms. This checks definition initialization and four calls. It does not run every export or every on_load handler.
- [Managed audit](managed.json) found all 29 selectable names among the 1,366 images. Twenty-six started independently. Their registered exports matched 1,410 OTP entries excluding module_info. The sole missing export among started modules was erts_internal:cmp_term/4. The tested code selection conflicted with init ownership. The io and dets selections encountered unsupported imports in erl_parse and dets_server. These results describe this dependency configuration. Six ETF comparisons passed across lists, queue, ordsets, string and the admitted regex provider.
- Rebuilt [548 BEAM test sources](fixtures.json) using deterministic compilation and [259 adjacent observer sources](observers.json) with debug_info and deterministic compilation. This produced 744 different files and 63 without a prior matching path. Original flags vary, so these counts do not measure regressions. The receipts identify 138 binaries without a same-stem source. A separate digest-checked expression reproduced [three DETS files](dets.json) byte for byte. Fresh ERTS reopened them and checked deleted, changed and retained keys. Prior native execution receipts, arbitrary observer outcomes and Linux source-build evidence were not regenerated or relabelled.

## Transfer and outstanding review

The [contract inventory](contracts.json) covers 105 tool JSON proposals, 173 retained test records and one retained BackendSelection provenance file. There were 1,134 refreshed path bindings after boot regeneration. The [receipt](contracts-inputs.json) binds the report to the boot table. Proposals are outside the patch. Indirect hashes, reviewed plans, historical tests, native observations, variant provenance, BIF and opcode handling still require approval or verification. Raw reports, assemblies, generated sources and review drafts remain in the isolated local run.

The [bundle](bundle.json) staged 1,281 changed paths. Packaging reproduced the same patch digest. The [transfer test](transfer.txt) rejected a tampered patch, duplicate application, tracked and untracked edits and repeated rollback. The recovered Git tree matched the original exactly. No branch was advanced by the updater and promotion remains disabled.
