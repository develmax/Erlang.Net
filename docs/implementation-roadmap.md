# Executable roadmap

The dependency-aware phases in the assignment remain the target. The initial vertical slice crosses terms/runtime/compiler/OTP/hybrid/build while keeping coverage explicitly partial.

| Phase | State | Next acceptance evidence |
|---|---|---|
| 0 Discovery | Partially compatible | Expand conditional exports, callback signatures/types, generated/NIF modules and OS contracts; finish candidate audits. |
| 1 Terms | Partially compatible | Live OTP oracle for equality/order/ETF, wider refs/external funs, complete formatting/bit operations and limits. |
| 2 Runtime | Partially compatible | Signal queue/race modelling, timers/flags/options, shutdown/cancellation edge cases and scheduler measurements. |
| 3 Compiler | Partially compatible | Add maps and bit syntax, macros/includes/records, try/if/comprehensions, precise positions and optimized IR. |
| 4 BIFs/standard modules | Partially compatible | Extend MFA contracts from inventory, with permanent error/side-effect tests for every function. |
| 5 OTP | Partially compatible | Dynamic supervision, Erlang callback modules, gen_server sys/alias/timeouts, then gen_statem/gen_event/application. |
| 6 Distribution/advanced runtime | Not started | Audit transport candidates, implement pinned node handshake/ETF contracts, exercise two real nodes. |
| 7 Hybrid syntax | Partially compatible | Complete expression-context rules, C# variable boundary and cross-block Erlang scopes; sync diagnostics. |
| 8 Build/IDE | Partially compatible | Independent package versioning, design-time semantics, full source maps/LSP/debugger mapping and multi-target checks. |
| 9 Full hardening | Not started | Applicable OTP suites, differential corpus, property/race fuzzing, comparable performance measurements. |

No phase is declared complete merely because Hello World succeeds. See NEXT_STEPS for the next dependency-ready unit.

## Erlang.Net Web roadmap

**Status: planned.** This track extends phase 8. The published desktop extension launches dotnet for language services, builds and debugging. A browser-only workspace cannot start those processes. Keep three environments distinct in the UI and in test results: local desktop, browser with a remote workspace host, and standalone browser. Ship each capability only after its corresponding tests pass.

### P0 — Edit Erlang in VS Code for the Web and work remotely in Codespaces

**User outcome.** Open an Erlang repository on github.dev or vscode.dev, follow a function definition and correct a syntax error without installing anything. Switch to a Codespace for a full SDK build and desktop-style debugging.

- Keep the Node entry point for desktop and remote hosts. Add a browser entry point to the same VSIX and share command IDs, grammar, configuration and editor features. Keep Node imports, child processes and local path handling outside the browser bundle.
- Use workspace URIs and the VS Code file provider for virtual repositories. Index modules and exports by name and arity in a worker. Start with syntax highlighting, bracket matching, symbols, navigation, local completions and syntax diagnostics. Support unsaved buffers, renames, read-only folders, cancellation and incremental updates. Label ambiguous or unresolved calls.
- Gate build and debug commands by actual host capabilities and workspace trust. Explain when a remote host is required. Provide a dev container with the supported SDK, restore instructions and a runnable SdkDebug example. Verify remote path mapping and breakpoints on CLR and BEAM.
- Add CI for the packaged extension on Windows, Linux and macOS plus a browser test with virtual files. Record OS and architecture separately. Exercise activation with no dotnet, offline editing after load, restricted workspaces and missing SDK diagnostics.

**Exit criteria.** One package activates on desktop and web. A browser test opens two modules, follows a call, edits a buffer and clears a diagnostic without a process launch. A separate Codespaces run restores, builds and stops at a source breakpoint. Record the supported feature matrix and any untested hosts.

### P1 — Run the compiler and language services in WebAssembly

**Dependency.** Reuse the P0 workspace adapter and worker protocol. Start with an isolated feasibility build before promising desktop parity.

- Audit the compiler, runtime and language server for dynamic code generation, reflection and trimming, native libraries, threads, blocking waits, process creation and filesystem assumptions. Measure download size, cold start, peak memory and cancellation time on a named browser and machine. Agree on budgets from this baseline.
- Compile a minimal module in a .NET WebAssembly worker. Map module paths, headers, includes and diagnostics to a bounded in-memory workspace. Replace stdio with versioned request and response messages. Reject unsupported transforms and native dependencies with a source location and remedy.
- Evaluate the existing BEAM interpreter first. Separate generation of C# text from CLR execution. Track any runtime compilation or assembly-loading limitation explicitly. Extend the language server with semantic diagnostics, hover, references and completion as individual checks pass.
- Limit execution time, memory, output and mailbox growth. Terminate the worker on timeout and recreate it cleanly. Avoid network or host file access from user programs. Keep source local unless the user chooses a remote workspace.

**Exit criteria.** With no local SDK, Erlang installation or execution server, compile and run fixtures for arithmetic, recursion, lists, pattern matching and message passing. Compare values, output and diagnostic locations with desktop fixtures. Test missing headers, invalid syntax, runaway programs and restart. Publish measurements and a list of unsupported operations. Keep remote execution available if a local feature is blocked.

### P2 — Publish an interactive Erlang.Net Playground

**Dependency.** Use the P1 worker only for validated capabilities. Build the editor and sample catalogue independently against recorded fixtures.

- Add a Playground page to the project site with a source editor, example picker, Run, Stop and Reset. Start with hello world, recursion, list transformations, then two processes exchanging a message. Show the module, entry function and arguments for each example.
- Separate standard output, return value and diagnostics. Link errors to the relevant source span. Offer generated C# and BEAM instructions when available, with the actual execution backend and compiler version visible.
- Preserve edits locally on request. Export source as a file and offer explicit sharing of selected source only. Treat shared text as untrusted, require Run, escape output and prevent automatic execution on load. Provide keyboard access, readable contrast and a compact layout.
- Build versioned static assets, verify cache updates and test the deployed site under its repository subpath. Show a clear explanation when WebAssembly is unavailable and link to a remote sample.

**Exit criteria.** A fresh browser can run each example, fix a highlighted error, stop an infinite loop, run again and reload an exported example. Check Chromium, Firefox and WebKit, record failures and verify that editing and running do not transmit source to a server.

### P3 — Debug Erlang processes in the browser

**Dependency.** Reuse P1 execution and source mapping with P0 editor integration and P2 controls. Keep remote SDK debugging usable independently.

- Connect an inline Debug Adapter Protocol implementation to the worker. Define launch, pause, resume, terminate and restart semantics. Bind breakpoints to executable source spans and explain unbound lines, generated forms and unsupported conditions.
- Implement step into, over and out, stack frames, scopes, lazy inspection of tuples, lists, maps and binaries, and safe watches over bound variables. Cap depth and bytes. Invalidate variable handles when execution resumes.
- Map Erlang processes to selectable debug threads. Show PID, current function, state and bounded mailbox previews. Define whether a pause stops one process or the scheduler. Test receives, timeouts, exits and exceptions.
- Add an opt-in bounded message trace with sender, recipient, sequence and source location. Visualize the exchange between processes, flag dropped events and hide payloads by default. Document timing effects and clear traces when the session ends.

**Exit criteria.** A repeatable two-process example stops on a send and receive, steps through nested calls, inspects a bound term and shows the corresponding message in both editor and Playground. Verify cancellation while paused, stale handles, worker failure, restart and absence of leftover processes. Compare source lines and final results against the desktop debugger for the shared subset.
