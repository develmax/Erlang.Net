// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2015-2025. All Rights Reserved.
// Modified from OTP-29.2.1 erts/preloaded/src/erl_tracer.erl.
namespace Erlang;

internal static class ErlTracerBehaviour
{
    // The running_procs callbacks are required. The running_ports callbacks are optional.
    private static readonly (string Suffix, bool Optional)[] Groups =
    [
        (string.Empty, false),
        ("_call", true),
        ("_garbage_collection", true),
        ("_ports", true),
        ("_procs", true),
        ("_receive", true),
        ("_running_ports", true),
        ("_running_procs", false),
        ("_send", true)
    ];

    private static readonly Term All = Signatures(false);
    private static readonly Term Optional = Signatures(true);

    private static Term Signatures(bool optional)
    {
        var groups = Groups.Where(entry => !optional || entry.Optional);

        return Cons.From(groups.Select(entry => Term.Tuple(Term.A(ErlTracerNames.Enabled + entry.Suffix), Term.I(3)))
            .Concat(groups.Select(entry => Term.Tuple(Term.A(ErlTracerNames.Trace + entry.Suffix), Term.I(5)))));
    }

    internal static Term Read(ProcessContext context, Term key)
    {
        if (key is Atom { Name: ErlTracerNames.Callbacks }) return All;
        if (key is Atom { Name: ErlTracerNames.Optional }) return Optional;
        using var frame = context.EnterGeneratedFunction(
            ErlTracerModule.Name,
            ErlTracerNames.BehaviourClause,
            1,
            Nil.Value,
            new object()
        );

        throw new ErlangException(ErlangErrorReasons.FunctionClause)
            .WithCapturedStack(context.CaptureErrorStack(Term.List(key), null));
    }
}
