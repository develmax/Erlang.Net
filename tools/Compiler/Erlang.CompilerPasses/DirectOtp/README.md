# Direct OTP source generation

This development command produces C# methods over the runtime's `Term` values. Each standalone module uses `RuntimeModuleSelection.Managed(module)`. Linked modules require explicit imports and callback owners. A normal build compiles the checked-in sources. It never starts the generator or OTP. The generated methods need neither the compiler assembly nor the execution model used by `CompileModuleFile`.

## Reproduction

Run at the repository root with SDK 10.0.400. Choose a fresh staging directory.

```powershell
$project = 'tools/Compiler/Erlang.CompilerPasses'
dotnet build $project -m:1 -c Release
dotnet run --project $project -c Release --no-build -- --direct-otp . artifacts/direct-otp-stage
dotnet run --project $project -c Release --no-build -- --check-direct-otp .
dotnet run --project $project -c Release --no-build -- --test-direct-otp .
dotnet run --project $project -c Release --no-build -- --test-linked-otp .
dotnet run --project $project -c Release --no-build -- --test-traversal-otp .
dotnet run --project $project -c Release --no-build -- --test-control-otp .
dotnet run --project $project -c Release --no-build -- --test-service-otp .
dotnet run --project $project -c Release --no-build -- --test-server-otp .
dotnet run --project $project -c Release --no-build -- --test-manager-otp .
dotnet run --project $project -c Release --no-build -- --test-library-otp .
dotnet run --project $project -c Release --no-build -- --test-compiler-otp .
dotnet run --project $project -c Release --no-build -- --test-data-otp .
```

The first command after the build requires a new output directory. It mirrors repository-relative paths there. The check regenerates everything in memory and compares every byte of every output, including [the manifest](manifest.json). It rejects extra C# files in the generated directory. The test commands exercise explicit refusals before publication.

## Standalone profile

[The input plan](inputs.json) names the OTP 29.2.1 sources, allowlisted headers, release images and API tables. Every file has a SHA-256 pin. Source reading uses the compiler's in-process EPP and lint passes with a closed include resolver. The generated compiler function for `erl_internal:add_predefined_functions/1` materializes callback declarations in source order. The generator verifies all public functions and rejects private bodies, transforms and runtime initialization in this cohort. Generated `module_info/0,1` are excluded from the public count. The compatibility capture independently reads the release import and export tables and checks the running OTP API.

The target subset includes ordered function heads, exact atom and integer patterns, variables, proper lists, atom and integer guards, tuple construction, single assignment and the explicit `erlang:error(badarg, Args)` form with the original arguments. Unsupported constructs stop the generator. Each function's manifest row identifies the C# method, source calls, clause count, implicit function-clause boundary and any calls through the module registry. Guard BIFs become type tests. The explicit error becomes a source exception. The standalone functions have no runtime registry edges. Supervisor child specifications and callback lists are ordinary Erlang terms.

The input sources remain in the original OTP projects. C# headers record the originating path and the source copyright notice. The auto-generated `beam_opcodes.erl` input is pinned to the compiler-10.0.10 release. See [validation and source provenance](../../../../docs/validation/part-2750/direct-otp/README.md) for the evidence and limitations.

## Linked profile

[The linked plan](linked-inputs.json) adds 25 modules, 69 public entries and 25 private value computations. The source pass now accepts acyclic local calls, tuple patterns, literal-key maps, exhaustive case branches and explicit supervisor calls. The only extra compiler directive accepted here is the exact warning suppression on `erlang:list_to_atom/1` in two OTP modules. A cycle, unbound local target, indirect callback, unreachable helper, unsupported operation or discrepancy with the pinned set of imports stops generation.

For example, select `RuntimeModuleSelection.Managed("dets_sup", ["supervisor"])` together with the chosen supervisor and its process dependencies. The application entry point `RuntimeModuleSelection.Managed("odbc_app", ["odbc_sup", "supervisor"])` also requires an owner for the callback. The runtime validates every imported MFA and callback against the selected BEAM, CLR or managed module before publication. Private methods stay private. The generated methods invoke other modules through the runtime registry. The declaration of a child process does not load the child or select its backend.

The manifest keeps `Modules` and `LinkedModules` separate. Each linked row gives the local call graph, direct registry edges, callback entries, required selections and private function bodies. The linked capture verifies each compiler-reported source path against the release image’s first file attribute, including the `base/` and `transport/` directories used by Diameter. The [results](../../../../docs/validation/part-2750/direct-otp/results.json) also list child start targets returned by the callbacks and the dynamic module argument of `diameter_transport_sup:start_child/2`.

## Traversal profile

[The traversal plan](traversal-inputs.json) adds four complete modules. `beam_flatten`, `beam_utils` and `xmerl_b64Bin_scan` require a selected owner of `lists`. For example, select both `RuntimeModuleSelection.Managed("beam_utils", ["lists"])` and `RuntimeModuleSelection.Managed("lists")`. The event callback `ct_master_status` can be selected alone. Each module's public functions, private bodies and registry edges appear under `TraversalModules` in manifest format 5.

After lint and predefined function expansion, the compiler's port of `erl_expand_records:module/2` expands records and resolves local imports. The emitter translates exact list, alias, tuple and map patterns into C# tests. Numeric guards distinguish Erlang equality from exact inequality. A self call in tail position updates the arguments and continues a charged loop. The generator rejects non-tail recursion, mutual recursion, unreachable helpers and calls outside the reviewed graph. The list comprehension accepts one ordinary generator and a unary local transform. Both the transform and the continuation retain a source frame.

A single unary anonymous function supplied to `lists:map/2` is lifted into a private C# method. Its captured terms become explicit arguments. The local function identity is observable in the error stack for an improper list. The input plan records the release fingerprint for that identity. The oracle verifies the name, code index and environment order. The generated method itself comes from the original Erlang function and its expanded clauses. The registry imports stay separate from `DynamicCalls`, which records the caller-supplied `Fb/1` fallback of `beam_utils:label/3`. The runtime retains this callback's own selected implementation.

The command `--test-traversal-otp` checks three valid controls and 25 unsupported inputs. The profile admits only the reviewed guard forms, call targets, comprehension, callback shape and import declarations. This is a bounded compiler extension.

## Guards, exceptions and selected callbacks

[The fourth plan](control-inputs.json) uses the same closed source reader and record expansion as the traversal profile. `ControlModules` lists all entries, private functions and calls for `erl_bits`, `ftp_app`, `megaco_config_misc` and `snmpa_error`. Their required module sets are `["erlang"]`, `["ftp_sup"]`, `[]` and `["ets"]`, respectively. For the FTP application, also select the generated `ftp_sup` with `["supervisor"]` and the supervisor's process dependencies.

The compiler emits short-circuit branches and term comparisons, integer guards, tuple assignments, the specific `try ... catch throw:Error -> Error end` form and old-style catch around a call. A failed match keeps the original value. The managed throw path propagates a guest exception through the source frames. An unrelated error escapes a throw-only handler. Generated control flow catches Erlang exceptions only.

Source calls and optimized imports differ. The OTP compiler turns a three-clause boolean predicate into `is_boolean/1`, and the throw handler contributes `raise/3`. The generator checks these import identities against the recognized source shapes. `erl_bits` uses a selected `erlang:atom_to_list/1` for mismatch details. The SNMP entry looks up a configured module in ETS and calls the configured two-argument function through the current registry. Its dynamic target is recorded separately. A configured callback always needs its own implementation.

The command `--test-control-otp` checks six valid controls and rejects 27 unreviewed inputs. These include unsatisfied static dependencies, mismatched optimized imports, assignments, arbitrary exception bodies, unsupported guards and dynamic calls outside the admitted catch form.

## Services and callbacks

[The service plan](service-inputs.json) adds thirteen modules. Format 5 records 81 public entries and 15 private functions under `ServiceModules`. The five plans together generate 74 modules, 222 public entries, 65 private functions and 77 C# files. The manifest records the SHA-256 of every input and generated source. The [replay](../../../../docs/validation/part-2750/direct-otp/README.md) compares the resulting methods with the release.

The new source forms include nested pinned includes, a checked record update produced by `erl_expand_records`, arithmetic via the selected `erlang` library, exhaustive `if` expressions, a single-element prefix before `++`, and three list comprehension shapes. The four-option projection in `mnesia_ext_sup` evaluates its literal input in source order before calling `proplists:get_value/3`. The logger comprehensions read a list of modules or a snapshot of persistent terms. Each loop charges the caller, retains effects before an improper tail, and records separate evaluation and return positions. The only inline declaration admitted in this group names `get_primary_level/0` and `level_to_int/1`. The nested header in `logger_internal.hrl` has a pinned include edge to `kernel/include/logger.hrl`.

The release optimizes some constructs. For example, the checked record update in `megaco_timer` becomes instructions in BEAM and explicit `erlang:setelement/3` calls in C#. The logger's `maps:get/2` goes through the selected `erlang:map_get/2`. The manifest separates source calls and registry calls, including self dispatch through `et:trace_me/5`. The supervisor callback and the five event handler entries are checked against the selected owner. A handler passed to `alarm_handler:add_alarm_handler/1,2` stays a dynamic target.

Select `RuntimeModuleSelection.Managed("logger_config", ["erlang", "ets", "lists", "persistent_term"])` and select each of its four imported modules. The alarm handler's direct imports are `error_logger`, `gen_event` and `lists`. Its reporting path also exercises `logger` and `logger_config`. The host must select the services reached during invocation, including the supplied event handlers and supervisor child implementations. The runner documents one working selection in [LinkedReplay.cs](../../../Validation/Erlang.DirectOtpCompatibility/LinkedReplay.cs).

The command `--test-service-otp` checks nine valid controls and rejects 32 unsupported inputs. These checks cover incomplete imports, callback owner mismatches, arbitrary indirect calls, unrecognized arithmetic, partial conditionals, unexpected record operations and comprehension shapes.

## Server and manager profiles

The [server](server-inputs.json) and [manager](manager-inputs.json) plans add 12 and 14 modules in formats 6 and 7. The lowered methods include process lifecycle calls, named and anonymous callbacks, ETS operations, nested list traversal and checked numeric conversions. See the [validation record](../../../../docs/validation/part-2750/direct-otp/README.md) for exact results, including service startup failures and table ordering.

## Library profile

Format 8 adds [eleven library modules](library-inputs.json). The resulting manifest covers 111 modules, 364 public entries, 200 private bodies and 114 generated files. Run `--test-library-otp .` alongside the previous profile checks. It verifies sixteen accepted inputs and rejects 48 malformed or unsupported variants. This includes mismatched callback layouts, altered clause-failure names, repeated or exported folded helpers, unsupported map comprehensions and invalid imports.

The input pins distinguish each source function, the private bodies folded by the release compiler and the release callback entries. A folded helper still executes its translated source body. Its continuation identifies the caller and uses the faulting source line. A partial lifted lambda retains the supplied arguments in its separate clause-failure entry. Its ordinary function identity retains the free variables. The 27 callback sites use the release index, arity, module fingerprint and environment size. Validation compares all sites with the release function table and checks the folded names against the private-function table. Both tables serve as validation data. The runtime executes C# methods.

The generator checks the supported shapes after the compiler's record expansion. It recognizes direct map filtering, list comprehensions with source predicates, local lambdas, guard arithmetic and short-circuit operators. Tail calls through a fun have no pending return point. Ordinary calls keep a source location for the continuation. Before non-tail recursion runs short of CLR stack, the generated method yields through the current Erlang process. These checks preserve the existing entry and reduction accounting.

The access path for `asn1ct_eval_ext` is unusual. OTP builds its release source from three versioned ASN.1 inputs. The [validation script](../../../../docs/validation/part-2750/direct-otp/run.ps1) checks their hashes and regenerates the release input with the selected OTP installation in a fresh directory. The ordinary compiler and runtime use the checked-in sources and generated C# without running the release tool.

## Compiler utilities and functional graphs

Format 9 adds the [source plan](compiler-inputs.json) for `prettypr` and `graph`. The manifest at this stage records 113 modules, 447 public entries, 280 private bodies and 116 C# outputs. The compiler profile reuses the library lowering rules and adds first-class local references, nested callbacks with verified FunT identities, strict and filtering generators, exact map updates and selected guest exception handlers. Each input must cover its release API and account for both source and image imports. The first 111 method files and complete pinned module records have a [byte-level regression check](../../../../docs/validation/part-2750/direct-otp/Verify-Previous.ps1).

A non-tail recursive call retains one source continuation per syntactic call site. Two calls on the same line still have distinct identities. The source emitter tracks direct calls, callbacks, registry edges and compiler-generated helpers separately. Passing a fun through a higher-order call records its argument name and arity. Runtime invocations use the selected module registry and the normal callback boundary.

A development-only `--inspect-direct-otp . PLAN` command runs the latest source profile in memory once per supplied module. It emits one JSON record per input, including the first rejection category and position when available. It does not install generated modules or modify approved source plans. See the [dependency and source probe](../../../../docs/validation/part-2750/direct-otp/Inspect-Closure.ps1) for input preparation and verification.

## Data profile

Format 10 adds the [data plan](data-inputs.json) for `xmerl_ucs` from OTP 29.2.1. The ten profiles together generate 114 modules, 478 public entries, 298 private functions and 117 C# outputs. The additional plan records 31 exports, 18 source helpers and all 11 closed unary callback identities. A synthetic list comprehension continuation has its own attribution. It is outside the private source function count.

The profile accepts explicit signed or unsigned 16-bit and 32-bit integer prefixes with big or little byte order and a final binary tail. A short or non-binary input falls through to the next clause. The runtime reads the fixed fields and preserves the remaining bit slice. Character literals, byte mask guards, named list callbacks and a single unary list comprehension retain their source conditions. A tail comprehension returns directly through its synthetic helper. A case that maps the result of `lists:all/2` back to the same boolean also uses a tail call when it has exactly two unguarded truth-table branches. The release's handling of UCS, UTF and historical character sets stays in the generated module.

The data command runs thirteen accepted and 25 rejected fixtures. Refusals include unapproved segment layouts, size expressions, variable bit tails, dynamic encoding, missing or mismatched callback identity, undeclared imports and unsupported comprehensions. The [previous-source checks](../../../../docs/validation/part-2750/direct-otp/Verify-Previous.ps1) with `-IncludeCompiler` verify the preceding 113 entries at the module level. The development inspection command now probes the data profile with the same input checks as generation, emission and no installation.

See [the data replay](../../../../docs/validation/part-2750/direct-otp/data.md) for exact release comparisons, dependency selection and limitations.
