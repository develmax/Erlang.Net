# Managed proc_lib guards and local startup

## Change

See the [integrated replay instructions](../INTEGRATION.md) for the exact process startup comparison.

A failing guard must preserve the original call arguments including the node, timeout and option list. The previous implementation had already removed some arguments before validation and lacked source locations. The new code carries that list to the failure path. It captures the function head or validation case at the point of failure, while the selected managed source frame is active. It keeps the startup option check and the later spawn call distinct. Other dispatch paths and the registered public signatures are unchanged.

The source points are the OTP 29.2.1 [spawn and link forms](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L151-L237), [option variants](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L243-L286), [ordinary starts](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L378-L452), [linked starts](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L464-L514) and [monitored starts](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/proc_lib.erl#L526-L620). For a three-element `monitor` tuple the generated case fails at 435, 512 or 578. The corresponding spawn sites are 436, 514 and 580.

## Reproduce

Run from the patched repository, with the paths in the integration guide.

```powershell
py -3 "$modules/procstart/run.py" $hostPath $escript --strict
```

Use `--debug` to request a separate Debug build. The results below use Release. The runner uses private output directories and checks the pinned OTP version. It compiles `proc_policy.erl`, starts real OTP with one and two normal schedulers, and captures each input and outcome in ETF. It checks the selected provider assemblies, pins the BEAM worker by SHA-256 in the mixed worker lane, and checks every term again in an independent Erlang verifier. The strict build uses the sibling `managed/NoOriginal.targets`. It omits the interpreter and original resources, starts with an empty executable search path, checks the fixture directory and asserts the VM execution policy after every case has run.

The controller calls the public registry with explicit managed `erlang`, `lists` and `proc_lib`. In one mixed profile and the strict profile the child is a registered C# function. In the other mixed profile only the worker is a supplied BEAM image with explicit registry imports. All profiles exercise managed `proc_lib`. The BEAM-on-.NET worker and the independent OTP oracle run separately. The probe project directly references the managed stdlib provider and conditionally references the interpreter.

## Evidence

Initial runs on the 892 original inputs failed 37 comparisons in each mixed worker mode. In 34 `function_clause` cases the source location was absent. Three `case_clause` stacks lacked the validation site. Both profiles passed 892 comparisons after correction. The local originals, logs and ETF captures remain in `mo2744/artifacts/procstart/first-difference`. The final input set adds 14 guard calls for the related spawn, link and start arities.

All six final profiles matched 906 distinct inputs each, with 514 completed worker protocols, 341 `badarg` exceptions, 48 `function_clause` exceptions and 3 `case_clause` exceptions. The matrix is `mo2744/artifacts/hi/artifacts/proc-start-nywdt54o/matrix.json`, SHA-256 `D3C547BC214A3D091C04A3B5F8EB39B43AB2ABF8A1EDF7EAA633A82F8CDA7AB7`. The 906 inputs repeat with the different worker and scheduler profiles. They do not constitute 5,436 distinct cases.

| Function | Inputs per profile |
| --- | ---: |
| `spawn_opt/2,3,4,5` | 124, 126, 128, 130 |
| `start/5`, `start_link/5`, `start_monitor/5` | 128 each |
| Related guard-only arities | 14 |

The option groups include valid and invalid combinations, resource limits, scheduler bounds, binary heap initialization, process defaults, named and anonymous parents, inherited ancestors and malformed call shapes. Each controller is a fresh process. It restores changed VM defaults. A waiting child reports the actual scheduler binding, asynchronous distribution flag, ancestors and initial call. The controller checks the parent, initial call APIs, label, physical ordinary and binary heap block sizes, monitor and link state, alias behavior, priority message reset, real `DOWN` and `EXIT` messages and a drained mailbox. The monitor reference and PID must be the ones observed at creation. The protocol accepts either relative order of the two final notifications. PID and reference identities are checked inside each VM. Stack comparisons keep the complete primitive and wrapper frames up to the test harness boundary. The marker `original_arguments` is emitted only when the stack argument list equals the exact arguments of that call.

The focused Release catalogue selected all 328 test names matching `proc[_-]?lib` and passed 328. This includes 39 MFA checks, 267 compiled-module cases, six connected spawn fixtures, the existing startup and option-stack checks, and the new 24 direct comparisons in `host_proc_lib_managed_guards_keep_arguments_and_source_sites`. The catalogue uses repository fixtures. The live OTP comparisons come from the independent runner above. `Erlang.Style --check` reported zero remaining files in the edited set. Both focused projects built with zero warnings and errors.

## Limits

The node argument of the live option matrix identifies the local node. The connected catalogue fixtures are separate evidence. This matrix does not cover every distributed interleaving, failed startup after a valid spawn, crash reports, hibernation, allocator timing, arbitrary scheduler schedules or a complete runtime compatibility claim. The physical checks compare exposed heap block counts under the stated controlled inputs. They do not compare native addresses, GC timing or CLR byte allocations.
