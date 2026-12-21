using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class InternalTraceHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalTraceHostNames.Failure);
    }

    internal static Task<Term> Call(RuntimeNodeFoundationHostActor actor, string name, params Term[] args)
        => actor.InvokeAsync(async context => await context.Runtime.Modules.Call(
            context,
            InternalTraceHostNames.Module,
            name,
            args
        ));

    internal static Task<Term> Create(RuntimeNodeFoundationHostActor actor, Term tracer)
        => Call(
            actor,
            InternalTraceHostNames.Create,
            Term.A(InternalTraceHostNames.SessionName),
            tracer,
            Nil.Value
        );

    internal static Task<Term?> ReceiveTrace(RuntimeNodeFoundationHostActor actor, TimeSpan timeout)
        => actor.InvokeAsync(async context => await context.Mailbox.ReceiveAsync<Term>(
            term => term is TupleTerm tuple && tuple.Items.Count > 0 && tuple.Items[0].Equals(Term.A(InternalTraceHostNames.Message)) ? term : null,
            timeout,
            context.Cancellation
        ));

    internal static int SessionCount(ProcessRuntime runtime)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object root = typeof(ProcessRuntime).GetProperty(InternalTraceHostNames.TracingOwner, flags)!.GetValue(runtime)!;

        return ((ICollection)root.GetType().GetField(InternalTraceHostNames.SessionDirectory, flags)!.GetValue(root)!).Count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static async Task<(Term Weak, WeakReference<ResourceReferenceTerm> Resource)> CreateWeak(RuntimeNodeFoundationHostActor actor)
        => await actor.InvokeAsync(async context =>
        {
            var session = (TupleTerm)await context.Runtime.Modules.Call(
                context,
                InternalTraceHostNames.Module,
                InternalTraceHostNames.Create,
                Term.A(InternalTraceHostNames.SessionName),
                Term.A(InternalTraceHostNames.Undefined),
                Nil.Value
            );

            return (session.Items[1], new WeakReference<ResourceReferenceTerm>((ResourceReferenceTerm)session.Items[0]));
        });
}
