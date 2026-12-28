// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2015-2025. All Rights Reserved.
// Modified from OTP-29.2.1 erts/preloaded/src/erl_tracer.erl.
using Api = Erlang.ErlTracerNames;

namespace Erlang;

/// <summary>The default tracing callbacks for a managed runtime.</summary>
public static class ErlTracerModule
{
    public const string Name = SequenceTraceNames.DefaultTracer;

    public static IReadOnlyList<(string Name, int Arity)> Exports { get; } = Array.AsReadOnly(new (string, int)[]
    {
        (Api.Enabled, 3), (Api.Trace, 5), (Api.Behaviour, 1), (Api.ModuleInfo, 0), (Api.ModuleInfo, 1), (Api.OnLoad, 0)
    });

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var export in Exports)
            {
                string function = export.Name;
                target.RegisterReviewedManagedLibrary789(
                    Name,
                    function,
                    export.Arity,
                    (context, arguments) => Invoke(context, function, arguments)
                );
            }
            var owner = ModuleCodeFingerprints.Owner(typeof(ErlTracerModule));
            var functions = Exports.Prepend((Api.OnLoad, 0)).Append((Api.BehaviourClause, 1)).Distinct();
            target.PublishModuleCode(
                Name,
                new ModuleCodeDescriptor(
                    functions,
                    Exports,
                    owner.Fingerprint,
                    owner.Compilation,
                    attributePolicy: ModuleAttributePolicy.PreserveDecoded
                )
            );
        }));

    private static async ValueTask<Term> Invoke(ProcessContext context, string function, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Name, function);
        switch (function)
        {
            case Api.Enabled:
                return ErlTracerCallbacks.Enabled(
                    context.Runtime,
                    args[0],
                    args[1],
                    args[2]
                );
            case Api.Trace:
                return await ErlTracerCallbacks.Trace(context, args);
            case Api.Behaviour:
                return ErlTracerBehaviour.Read(context, args[0]);
            case Api.ModuleInfo:
                using (context.EnterGeneratedFunction(
                    Name,
                    function,
                    args.Count,
                    Nil.Value,
                    new object()
                ))
                    return await context.Runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        ErlangModuleNames.GetModuleInformation,
                        args.Count == 0 ? [Term.A(Name)] : [Term.A(Name), args[0]]
                    );
            case Api.OnLoad:
                throw AlreadyInitialized(context);
            default:
                throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
        }
    }

    private static ErlangException AlreadyInitialized(ProcessContext context)
    {
        // The callbacks are installed atomically at publication. A subsequent on_load/0
        // matches the preloaded module's reload failure without invoking a native loader.
        using var frame = context.EnterGeneratedFunction(
            Name,
            Api.OnLoad,
            0,
            Term.List(
                Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(Api.SourceFile)),
                Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(Api.LoadLine))
            ),
            new object()
        );
        Term reload = Term.Tuple(Term.A(NifNativeDefaultLoaderNames.Reload), Term.String(NifNativeLoadReasonText.Reload544));
        Term reason = Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), Term.Tuple(Term.A(ErlangExceptionClasses.Error), reload));

        return new ErlangException(reason).WithCapturedStack(context.CaptureErrorStack(Term.I(0), null));
    }
}
