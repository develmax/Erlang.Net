# Part 2045 — Check the heap boundary before proving projected roots

The direct compiler now inspects the candidate heap boundary before constructing the control-flow graph or checking projected tuple fields. Both ordinary constructors and the noncollecting dictionary pattern retain the existing root proof. The full diagnostic stack sample identified repeated graph construction in the shared-return pass while compiling the Megaco parser group.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct emitter | 3 | 1 | 2 | 0 | 0 |

The exact scope preserves all three output hashes from the frozen direct baseline. A single worker takes 119.125 seconds, including 111.708 seconds for megaco_text_parser_v2. The pinned Windows runtime prepares and loads all three generated files and executes module_info/1. The ex_frame_utils command event agrees on all 42 support calls. Four managed cases pass, covering checked tuple roots, stack-projected tuples, list construction and the source-pass fixture. [Scope](modules.txt) · [identities](identity.json) · [candidate results](candidate.json) · [timings](candidate.json.timings.json) · [baseline stack sample](baseline-stack-sample.txt) · [native loads](native-load.terms) · [event trace](ex-frame-native.terms) · [managed checks](focused.json).
