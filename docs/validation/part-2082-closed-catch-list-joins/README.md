# Part 2082 — Trim joined checked list continuations after a closed catch

The parent is `0076147f6ed0cc0c3c4e1d7bf3af98981c6655d3`. The Windows OTP 29.1.1 oracle is pinned to `ad05823719d77c8faee87348ea39513d4e2f99c5`. The compiler builds with SDK 10.0.400.

The late direct-emitter planner recognizes a closed catch whose tagged tuple contains an exact-length list. The tuple check precedes extraction. Each test preserves the original mismatch label, and the predecessor proof accounts for every edge to that label and the join. After catch cleanup, the list cursor uses X0 and its live heads use consecutive X registers. The heap check keeps that initialized prefix live and the constructor reads the same heads in the same order. The rule uses operand identity and the verified shape for one or more items.

Both continuations write their result to the now-available handler slot. The common call reads its saved input before the inactive low slot is trimmed. The retained result is addressed in the smaller frame. The call and its line bytes stay in order. The status failure remains an ordinary badmatch. The outer failed match releases the original two-slot frame. The planner declines prefixes with a different frame epoch or independent frame release. It uses the existing compiler projection graph, compact writer and the pinned OTP pre-codegen and beam_trim rules.

The parent regression fails its two-slot and trim assertions. The first compiler build failed on a list-pattern range over the instruction operand interface. A later generalized attempt exposed a pattern variable collision and missing plan arguments. The first fixture build used a runtime-internal operand constant and was corrected to use the existing decoded operand convention. The focused target proof from the first successful implementation is retained. [Parent failure](parent-focused.json) · [First compile](build.log) · [Generalized compile](build-final.log) · [Initial test build](test-build.log) · [Early target proof](initial/initial-target.terms).

## Final comparison

| Uncached selection | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Same twelve Windows release files | 0 | 12 | 0 | 0 | 5.33 s |
| Separate exact controls | 3 | 0 | 0 | 0 | 0.98 s |

There are zero gained and zero lost whole-file matches. Eleven cohort images reproduce the parent bytes. The only changed image is log_mf_h.beam, which shrinks from 8,752 to 8,740 bytes. The oracle is 8,592 bytes. All instructions, operands and source lines in read_index_file/1 agree with OTP after remapping local labels. Both have allocate 2,1 and trim 1,1 after the joined argument load. The excess-frame group drops from 11 functions to 10, with write_index_file/2 and other structural and metadata differences still open. [Final 12 files](candidate/report.json) · [Control files](controls/report.json) · [Physical bytes](physical-delta.json) · [Exact function proof](delivery-read_index_file.terms) · [Remaining rank](rank.terms).

## Load and behavior

Windows ERTS prepares all 15 final images. The changed log_mf_h loads and agrees with OTP on the exports and log index rotation starting from absent and valid index files. Three source fixture paths reproduce OTP's frame and trim layouts. The three paths exercise a one-element list, a reused head and a two-element list. Their runtime results agree on present, absent and empty or incomplete inputs. All 20 exact managed cases pass against the delivery compiler. [Native preparation](delivery-native-prepare.terms) · [Native log rotation](delivery-native-behavior.terms) · [Fixture layout](fixture/layout.terms) · [Fixture behavior](fixture/behavior.terms) · [Exact tests](delivery-focused.json).

The same 13 source-admission plans pass after the final source refresh. Resource529 verifies 5,773 dependency rows, and Pending membership contains exactly 6,440 paths. Readiness still uses the immutable Part 2071 full managed report and reports zero registered MFA delta. The full project matrix and 1,366-file byte gate remain open for this revision. [Source admission](source-admission-final.json) · [Resource admission](source-admission-resource-final.json) · [Membership](source-admission-membership.json) · [Readiness](readiness-result.json).
