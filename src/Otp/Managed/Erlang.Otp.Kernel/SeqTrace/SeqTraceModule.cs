// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1998-2025. All Rights Reserved.
// Modified: lib/kernel/src/seq_trace.erl from OTP-29.2.1 ported to C#.
using Api = Erlang.SeqTraceFunctionNames;
using Source = Erlang.SeqTraceSource;
using Trace = Erlang.SequenceTraceNames;

namespace Erlang;

/// <summary>Sequential tracing over the active runtime's process tokens and sequential tracer.</summary>
public static class SeqTraceModule
{
    public const string Name = Trace.Module;

    public static IReadOnlyList<(string Name, int Arity)> Exports { get; } = Array.AsReadOnly(new (string, int)[]
    {
        (Api.SetToken, 1), (Api.SetToken, 2), (Api.GetToken, 0), (Api.GetToken, 1),
        (Api.Print, 1), (Api.Print, 2), (Api.ResetTrace, 0),
        (Api.SetSystemTracer, 1), (Api.GetSystemTracer, 0)
    });

    private static readonly (string Component, SequenceTraceFlags Mask)[] Flags =
    [
        (Trace.PrintEvent, SequenceTraceFlags.Print),
        (Trace.Send, SequenceTraceFlags.Send),
        (Trace.Receive, SequenceTraceFlags.Receive),
        (Trace.Timestamp, SequenceTraceFlags.Timestamp),
        (Trace.StrictMonotonicTimestamp, SequenceTraceFlags.StrictMonotonicTimestamp),
        (Trace.MonotonicTimestamp, SequenceTraceFlags.MonotonicTimestamp)
    ];

    public static void Register(ModuleRegistry registry)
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
        }));

    private static async ValueTask<Term> Invoke(ProcessContext context, string function, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Name, function);
        switch (function)
        {
            case Api.SetToken when args.Count == 1:
                return await SetToken(context, args[0]);
            case Api.SetToken:
                using (Source.Scope(
                    context,
                    function,
                    2,
                    Source.SetComponent
                ))
                    return await Bif(
                        context,
                        Trace.Set,
                        args[0],
                        args[1]
                    );
            case Api.GetToken when args.Count == 0:
                using (Source.Scope(
                    context,
                    function,
                    0,
                    Source.GetToken
                ))
                {
                    Term info = await Bif(
                        context,
                        ProcessInfoNames.Function,
                        context.Self,
                        Term.A(Trace.Token)
                    );

                    return await Bif(
                        context,
                        ErlangModuleNames.Element,
                        Term.I(2),
                        info
                    );
                }
            case Api.GetToken:
                using (Source.Scope(
                    context,
                    function,
                    1,
                    Source.GetComponent
                ))
                    return await Bif(context, Trace.Info, args[0]);
            case Api.Print when args.Count == 1:
                using (Source.Scope(
                    context,
                    function,
                    1,
                    Source.Print
                ))
                    await Bif(context, Trace.Print, args[0]);

                return Term.A(Trace.Success);
            case Api.Print:
                if (args[0] is Atom)
                    throw Source.Error(
                        context,
                        function,
                        Source.InvalidLabel,
                        ErlangErrorReasons.BadArgument,
                        args[0],
                        args[1]
                    );
                using (Source.Scope(
                    context,
                    function,
                    2,
                    Source.PrintLabel
                ))
                    await Bif(
                        context,
                        Trace.Print,
                        args[0],
                        args[1]
                    );

                return Term.A(Trace.Success);
            case Api.ResetTrace:
                using (Source.Scope(
                    context,
                    function,
                    0,
                    Source.Reset
                ))
                    return await Bif(
                        context,
                        Trace.SystemFlag,
                        Term.A(RuntimeSystemFlagNames.ResetSequentialTrace),
                        CoreModules.Boolean(true)
                    );
            case Api.SetSystemTracer:
                return await SetTracer(context, args[0]);
            case Api.GetSystemTracer:
                using (Source.Scope(
                    context,
                    function,
                    0,
                    Source.GetTracer
                ))
                {
                    Term info = await Bif(context, Trace.SystemInfo, Term.A(Trace.SystemTracer));

                    return await Bif(
                        context,
                        ErlangModuleNames.Element,
                        Term.I(2),
                        info
                    );
                }
            default:
                throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
        }
    }

    private static async ValueTask<Term> SetToken(ProcessContext context, Term token)
    {
        if (token is Nil)
        {
            using var frame = Source.Scope(
                context,
                Api.SetToken,
                1,
                Source.ClearToken
            );

            return await Bif(
                context,
                Trace.Set,
                Term.A(Trace.Token),
                Nil.Value
            );
        }
        if (token is not TupleTerm { Items: [var flags, var label, var serial, _, var last] })
            throw Source.Error(
                context,
                Api.SetToken,
                Source.TokenClause,
                ErlangErrorReasons.FunctionClause,
                token
            );

        // OTP decodes every flag before changing the label. A later serial error leaves the label set.
        Term[] values = new Term[Flags.Length];
        using (Source.Scope(
            context,
            Api.SetToken,
            1,
            Source.Decode
        ))
        {
            for (int index = 0; index < Flags.Length; index++)
            {
                using var frame = Source.Scope(
                    context,
                    Source.DecodeFlags,
                    1,
                    Source.FirstFlag + index
                );
                var bit = (Integer)await Bif(
                    context,
                    ErlangOperators.BitwiseAnd,
                    flags,
                    Term.I((long)Flags[index].Mask)
                );
                values[index] = CoreModules.Boolean(bit.Value.Sign > 0);
            }
        }

        using (Source.Scope(
            context,
            Source.SetToken2,
            1,
            Source.WriteComponent
        ))
        {
            await Bif(
                context,
                Trace.Set,
                Term.A(Trace.Label),
                label
            );
            await Bif(
                context,
                Trace.Set,
                Term.A(Trace.Serial),
                Term.Tuple(last, serial)
            );
            for (int index = 0; index < Flags.Length; index++)
                await Bif(
                    context,
                    Trace.Set,
                    Term.A(Flags[index].Component),
                    values[index]
                );
        }

        return Term.A(Trace.Success);
    }

    private static async ValueTask<Term> SetTracer(ProcessContext context, Term tracer)
    {
        int line = Source.SetTracer;
        if (tracer is TupleTerm { Items: [var module, var state] })
        {
            Term loaded;
            using (Source.Scope(
                context,
                Api.SetSystemTracer,
                1,
                Source.ModuleLoaded
            ))
                loaded = await Bif(context, ModuleLoadingNames.ModuleLoaded, module);
            if (loaded is Atom { Name: ErlangBooleanAtoms.False })
            {
                using var frame = Source.Scope(
                    context,
                    Api.SetSystemTracer,
                    1,
                    Source.Probe
                );
                await context.Runtime.Modules.Call(
                    context,
                    ((Atom)module).Name,
                    Api.Enabled,
                    Term.A(Api.TraceStatus),
                    context.Self,
                    state
                );
            }
            line = Source.SetModule;
        }
        using (Source.Scope(
            context,
            Api.SetSystemTracer,
            1,
            line
        ))
            return await Bif(
                context,
                Trace.SystemFlag,
                Term.A(Trace.SystemTracer),
                tracer
            );
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );
}
