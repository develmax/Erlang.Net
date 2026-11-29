# Part 2048 — Report linked source-pass worker exits

Observe the compile process completion reason before taking its result. Keep original host exceptions for a normal process exit and preserve caller cancellation. The regression fixture starts a linked worker, exits with an explicit atom and waits for a reply. The parent compiler reports OperationCanceledException. The candidate reports the worker's reason. All three selected managed checks pass. [Parent failure](parent.log) · [focused cases](focused.json) · [identities](identity.json).

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected | CompilerError |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ordinary host, httpd_esi | 1 | 1 | 0 | 0 | 0 | 0 |
| Instrumented inliner diagnostic, beam_utils | 1 | 0 | 0 | 0 | 0 | 1 |

The control takes 20.619 seconds after setup and retains the same 3,536-byte file. The Code section is included in this equality. Windows ERTS reproduces six header outcomes. The diagnostic runtime and provider report clr_error with NullReferenceException in 6.268 seconds after setup, in place of the previously hidden cancellation. That runtime variant is isolated and the result does not establish a failure cause for the ordinary host. [Control](control.json) · [timings](control.json.timings.json) · [native observations](control-native.terms) · [inliner error](inliner-error.json) · [diagnostic timings](inliner-error.json.timings.json).

The previous nine-file production scope stopped on its initial ASN.1 file after 607.452 seconds and 8,547,041,280 private bytes. The managed stack includes term adoption and prepared map graph capture. No whole-file status is assigned to that stopped run. The remaining smaller inputs use a fresh explicit scope. The full project regression was not rerun for this focused host change. [Stopped scope](wide-source-modules.txt) · [receipt](wide-source-stopped.json) · [stack](wide-source-stack.txt).
