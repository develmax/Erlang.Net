# Direct OTP compatibility replay

Run the [validation script](../../../docs/validation/part-2750/direct-otp/run.ps1) from the repository root to pin inputs, regenerate C#, capture OTP 29.2.1 calls and compare all implementations.

The capture reads the installed OTP code and verifies each image hash, public export and import against the development manifest. It enumerates literal function heads in `erl_bifs` and `beam_opcodes`, perturbs names and arities and covers obsolete codes. It also checks callback declarations, malformed arguments, exact numeric distinctions, binary and list forms, supervisor contributions and guard alternatives.

| Argument after the direct capture | Observation |
| --- | --- |
| `Managed` | Strict C# with individual module startup and a second run with all modules selected |
| `Beam ROOT` | Original pinned images with shared erlang primitives |
| `Connected CONSUMER` | A separately compiled BEAM caller that imports every generated entry and makes non-tail calls |
| `Isolated` | Strict C# in a fresh runtime output with PATH cleared and no BEAM engine, compiler or CLR syntax model |

The direct ETF file contains only calls, terms, API metadata and expectations. The connected image lives in a separate fixture. Each lane compares values, exception class, reason and the captured source frames. Direct comparisons run in paired batches on separate actors. The isolated replay verifies the process environment and the assembly list. Process allocation and peak working set counters describe the measured run only.

The connected fixture adds release consumers `beam_call_types` and `beam_ssa` plus a focused compiler-suite decoder image. Run the tool with `--admission IMAGE` to observe the complete suite’s preparation result independently. The [original diagnostic](../../../docs/validation/part-2750/direct-otp/full-suite-admission.txt) explains the smaller export set used for the decoder replay. The oracle always observes the full image.

The compiler translation uses the source terms while generating C#. The runtime files contain direct methods, domain constants and registrations. See [generator instructions](../../Compiler/Erlang.CompilerPasses/DirectOtp/README.md).

## Supervisor calls

`capture.escript ROOT OUTPUT --linked` writes the linked corpus and a separate set of startup images. Run `--linked CAPTURE Managed`, `--linked CAPTURE Beam ROOT` and `--linked CAPTURE Isolated` on the same data. The first and last modes require per-module admission, rejection of omitted dependencies and a second execution with the whole group selected. The original lane uses the release caller images and the same supervisor, process and callback dependencies as the managed lanes.

The test starts and stops real supervisors, checks duplicate name registration and handles real `$gen_call` messages in a protocol observer to inspect the exact arguments placed in `start_child`. It compares returned terms and captured guest stacks exactly. A live PID is replaced by the test marker only after equality with the known registered actor is established. `--linked-admission IMAGE_SET` rejects deliberately missing exports and checks the managed application entry with the unmodified ODBC BEAM callback.

Automatic child startup may require further application modules. The reported lifecycle subset is explicit. The observer exercises request construction and replies without starting database, TLS or network workers.

## Traversals and callbacks

`capture.escript ROOT OUTPUT --traversal` writes a standalone term corpus and a separate BEAM caller. Use `--traversal CAPTURE` followed by the same four modes as the direct capture. The additional mode `OriginalLists ROOT` selects the original OTP 29.2.1 `lists.beam` beneath the generated modules and checks both the image digest and the owner of `lists:map/2`. The `Beam` mode selects the four original OTP modules with the managed lists library. This distinguishes caller and dependency failures.

The corpus covers state records, every byte value in the XML base64 scanner, floating guard operands, compiler allocation and debug instructions, proper and improper tails, long lists, exact map keys, successful and invalid callbacks and captured function environments. The only executable external functions in the fixture are `lists:reverse/1,2` dispatched through the active process registry. A local fun in an expected error stack is reconstructed only for exact term comparison. An attempt to execute this expected value fails the test. A separate host check supplies a live closure and verifies fallback order and effects.

## Guard and exception cases

`capture.escript ROOT OUTPUT --control` creates `control.etf`. Run `--control CAPTURE Managed`, `--control CAPTURE Beam ROOT` and `--control CAPTURE Isolated` on that corpus. Each original caller image uses the same selected dependencies as its generated counterpart, including the generated FTP supervisor.

The SNMP cases use a named table and a small reporter on each runtime. Its contract either returns a tagged payload, throws it or exits with it. The oracle creates the reporter in memory as a separate test fixture. The .NET runner registers a managed reporter with the same contract. Neither implementation replaces an OTP module under comparison. For missing and invalid reporters the old-style catch returns the guest stack as data. The capture requires both the failure and the reporting frame and removes only the surrounding test caller frames. The FTP application lifecycle cases use live processes and the same registration checks as the linked supervisors.

## Services, configuration and list keys

Run `capture.escript ROOT OUTPUT --service` and `capture.escript ROOT OUTPUT --keys` to write two independent inputs. For each command use the same switch on the .NET runner followed by its ETF path and one of `Managed`, `Beam ROOT` or `Isolated`. The service group tests thirteen whole modules. The second capture exercises the four existing list operations independently of all generated callers. Each case compares the result or the exception class, reason and guest stack.

The service capture starts real event managers, transport supervisors and registered processes. It observes child specifications and scripted supervisor replies through live process messages. Only identities already compared to their source process are replaced by markers. No protocol socket or database is started. The logger uses its own named ETS table and the selected persistent-term implementation in each runtime. Both the oracle and the runner set the primary threshold to emergency, then perform and observe the same state changes. To check failing comprehensions independently of table order, each VM reads the actual snapshot, poisons one key by position and verifies the order again before the call. The guest frames are compared without modification.

The `Beam` service lane runs the release caller images on .NET with managed dependencies. The separate key lane selects the release `lists.beam` itself and checks the owner of all four functions. The two managed lanes require explicit module selection and check the sticky runtime guard after exercising the code. The isolated process checks its environment and assemblies both before and after each replay.

## Servers and shared dependencies

Use the capture and replay switches `--server`, `--monitor` and `--prefix` for the server group, node monitor and list prefix. The server replay uses registered supervisors, a remote debugger call on the local node, explicit application settings, an actual handler watcher and a session table. The node monitor run checks the source subscription counts through `process_flag/2`. The prefix run checks repeated numeric keys, early termination and improper tails.

## Managers and stateful calls

Use `--manager` to capture and replay the seventh group. Each module runs its sequence of calls in a single process, preserving the table owner and process dictionary across invocations. Startup cases use the selected C# implementations of `mnesia_kernel_sup`, `ssl_admin_sup` and `tftp_sup` even when the original parent image runs on .NET. An intentionally unavailable worker produces an observable rollback.

The counter cases verify the local `ets:match/2` order before comparing keyed results. Set bucket order can differ across runtimes. The test separately checks the outer handle order obtained from the reversed list of matches with duplicate handles removed. It retains integer and float keys as distinct terms when their numeric values coincide. For a caught missing-table exception embedded inside the reason, the test verifies the complete guest prefix and removes the outer validation script frames.

See [the validation report](../../../docs/validation/part-2750/direct-otp/README.md) for observed failures, per-entry counts, explicit runtime selection and isolation checks.
