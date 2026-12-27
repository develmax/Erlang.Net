// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2017-2025. All Rights Reserved.
// Modified: lib/kernel/src/kernel_refc.erl from OTP-29.2.1 ported to C#.
using Api = Erlang.GenServerFunctionNames;
using Protocol = Erlang.GenServerProtocolAtoms;
using Source = Erlang.KernelRefcSource;

namespace Erlang;

/// <summary>Process-owned reference counts for resources controlled through kernel_refc.</summary>
public static class KernelRefcModule
{
    public const string Name = ErtsInternalProtocol.KernelRefc;
    private const string WallTime = ErtsInternalFunctions.SchedulerWallTime;

    public static IReadOnlyList<(string Name, int Arity)> Exports { get; } = Array.AsReadOnly(new (string, int)[]
    {
        (Api.StartLink, 0), (WallTime, 1), (Api.Init, 1), (Api.HandleCall, 3),
        (Api.HandleCast, 2), (Api.HandleInfo, 2), (Api.Terminate, 2), (Api.CodeChange, 3)
    });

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
            case Api.StartLink:
                return await context.Runtime.Modules.Call(
                    context,
                    GenServerModule.Name,
                    function,
                    Term.Tuple(Term.A(Protocol.Local), Term.A(Name)),
                    Term.A(Name),
                    Nil.Value,
                    Nil.Value
                );
            case WallTime:
                return await context.Runtime.Modules.Call(
                    context,
                    GenServerModule.Name,
                    Api.Call,
                    Term.A(Name),
                    Term.Tuple(Term.A(WallTime), context.Self, args[0]),
                    Term.A(Protocol.Infinity)
                );
            case Api.Init:
                if (args[0] is not Nil)
                    throw Source.Clause(
                        context,
                        function,
                        Source.Init,
                        args[0]
                    );
                using (Source.Scope(
                    context,
                    function,
                    1,
                    Source.InitResource
                ))
                {
                    await Resource(context, Term.A(WallTime), false);
                }

                return Term.Tuple(Term.A(Protocol.Ok), new MapTerm([new(Term.A(WallTime), new MapTerm([]))]));
            case Api.HandleCall:
                return await HandleCall(context, args[0], args[2]);
            case Api.HandleInfo:
                if (args[0] is TupleTerm
                    {
                        Items: [Atom { Name: ProcessMessageTags.MonitorDown }, _,
                    Atom { Name: ProcessMonitorKinds.Process }, var pid, _]
                    })
                {
                    using var frame = Source.Scope(
                        context,
                        function,
                        2,
                        Source.MapCleanup
                    );
                    var cleanup = new KernelRefcCleanupRecipe(context.Runtime.Functions).Rebind([pid]);
                    Term state = await context.Runtime.Modules.Call(
                        context,
                        MapModuleNames.Module,
                        MapModuleNames.Map,
                        cleanup,
                        args[1]
                    );

                    return Term.Tuple(Term.A(Protocol.Noreply), state);
                }
                goto case Api.HandleCast;
            case Api.HandleCast:
                return Term.Tuple(Term.A(Protocol.Noreply), args[1]);
            case Api.Terminate:
                return Term.A(Protocol.Ok);
            case Api.CodeChange:
                return Term.Tuple(Term.A(Protocol.Ok), args[1]);
            default:
                throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
        }
    }

    private static async ValueTask<Term> HandleCall(ProcessContext context, Term request, Term state)
    {
        if (request is not TupleTerm
            {
                Items: [var resource, var pid,
            Atom { Name: Protocol.True or Protocol.False } enabled]
            })
            return Term.Tuple(Term.A(Protocol.Reply), Term.A(ErlangErrorReasons.BadArgument), state);

        bool start = enabled.Name == Protocol.True;
        using var frame = Source.Scope(
            context,
            Api.HandleCall,
            3,
            start ? Source.CallStart : Source.CallStop
        );
        Term counts = await Bif(
            context,
            ErlangModuleNames.MapGet,
            resource,
            state
        );
        var (reply, changed) = await Change(
            context,
            resource,
            counts,
            pid,
            start
        );
        Term updated = MapOperations.Put(
            resource,
            changed,
            state,
            existing: true,
            runtime: context.Runtime
        );

        return Term.Tuple(Term.A(Protocol.Reply), Term.A(reply ? Protocol.True : Protocol.False), updated);
    }

    private static async ValueTask<(bool Reply, Term Counts)> Change(
        ProcessContext context,
        Term resource,
        Term counts,
        Term pid,
        bool start
    )
    {
        string function = start ? Source.Start : Source.Stop;
        if (counts is not MapTerm map)
            throw Source.CounterError(
                context,
                function,
                0,
                ErlangErrorReasons.BadMap,
                counts
            );
        bool active = map.Entries.Count != 0;
        if (!map.TryGet(pid, out Term? entry) || entry is Atom { Name: Protocol.Undefined })
        {
            if (!start)
                return (active, counts);
            Term monitor;
            using (Source.Scope(
                context,
                function,
                3,
                Source.Monitor
            ))
            {
                monitor = await Bif(
                    context,
                    ErlangModuleNames.Monitor,
                    Term.A(ProcessMonitorKinds.Process),
                    pid
                );
            }
            if (!active)
            {
                using var frame = Source.Scope(
                    context,
                    function,
                    3,
                    Source.Enable
                );
                await Resource(context, resource, true);
            }

            return (active, MapOperations.Put(
                pid,
                Term.Tuple(Term.I(1), monitor),
                map,
                runtime: context.Runtime
            ));
        }
        if (entry is not TupleTerm { Items: [var count, var reference] })
            throw Source.CounterError(
                context,
                function,
                start ? Source.StartCase : Source.StopCase,
                ErlangErrorReasons.CaseClause,
                entry!
            );
        if (!start && count.Equals(Term.I(1)))
        {
            using (Source.Scope(
                context,
                function,
                3,
                Source.Demonitor
            ))
            {
                await Bif(
                    context,
                    ErlangModuleNames.Demonitor,
                    reference,
                    Term.List(Term.A(ProcessMonitorOptionNames.Flush))
                );
            }

            return (true, await Remove(
                context,
                resource,
                counts,
                pid,
                false
            ));
        }
        using var arithmetic = Source.Scope(
            context,
            function,
            3,
            start ? Source.Increment : Source.Decrement
        );
        Term next = await Bif(
            context,
            start ? ErlangOperators.Plus : ErlangOperators.Minus,
            count,
            Term.I(1)
        );

        return (true, MapOperations.Put(
            pid,
            Term.Tuple(next, reference),
            map,
            runtime: context.Runtime
        ));
    }

    internal static async ValueTask<Term> Cleanup(
        ProcessContext context,
        Term resource,
        Term counts,
        Term pid
    )
    {
        using (Source.Scope(
            context,
            Source.Cleanup,
            3,
            Source.ContainsPid
        ))
        {
            if (await Bif(
                context,
                ErlangModuleNames.IsMapKey,
                pid,
                counts
            ) is Atom { Name: Protocol.False })
                return counts;
        }

        return await Remove(
            context,
            resource,
            counts,
            pid,
            true
        );
    }

    private static async ValueTask<Term> Remove(
        ProcessContext context,
        Term resource,
        Term counts,
        Term pid,
        bool cleanup
    )
    {
        string function = cleanup ? Source.Cleanup : Source.Stop;
        Term remaining;
        using (Source.Scope(
            context,
            function,
            3,
            cleanup ? Source.CleanupRemove : Source.Remove
        ))
        {
            remaining = await context.Runtime.Modules.Call(
                context,
                MapModuleNames.Module,
                MapModuleNames.Remove,
                pid,
                counts
            );
        }
        if (remaining is MapTerm { Entries.Count: 0 })
        {
            using var frame = Source.Scope(
                context,
                function,
                3,
                cleanup ? Source.CleanupDisable : Source.Disable
            );
            await Resource(context, resource, false);
        }

        return remaining;
    }

    private static ValueTask<Term> Bif(
        ProcessContext context,
        string function,
        Term first,
        Term second
    )
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            first,
            second
        );

    private static ValueTask<Term> Resource(ProcessContext context, Term resource, bool enabled)
    {
        Term value = Term.A(enabled ? Protocol.True : Protocol.False);
        if (resource is not Atom { Name: WallTime })
            throw Source.Clause(
                context,
                Source.Resource,
                Source.ResourceClause,
                resource,
                value
            );

        return context.Runtime.Modules.Call(
            context,
            ErtsInternalContract.Module,
            WallTime,
            value
        );
    }
}
