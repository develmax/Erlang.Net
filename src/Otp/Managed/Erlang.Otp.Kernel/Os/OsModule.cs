// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule(ProcessContext context)
{
    private static readonly (string Function, int Arity)[] Exports =
    [
        (OsNativeNames.Type, 0), (OsNames.Version, 0), (OsNativeNames.GetEnv, 0), (OsNativeNames.GetEnv, 2),
        (OsNativeNames.PerfCounter, 1), (Find, 1), (Find, 2), (InitializeShell, 0), (Cmd, 1), (Cmd, 2)
    ];

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity) in Exports)
                target.Register(
                    OsNativeNames.Module,
                    function,
                    arity,
                    (caller, args) => new OsModule(caller).Invoke(function, args)
                );
        }));

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(OsNativeNames.Module, function);

        return (function, args.Count) switch
        {
            (OsNativeNames.Type, 0) => await SystemInfo(RuntimeBootstrapSystemInfo.OsType),
            (OsNames.Version, 0) => await SystemInfo(RuntimeBootstrapSystemInfo.OsVersion),
            (OsNativeNames.GetEnv, 0) => await EnvironmentStrings(),
            (OsNativeNames.GetEnv, 2) => await GetEnvironment(args),
            (OsNativeNames.PerfCounter, 1) => await Performance(args),
            (Find, 1) => await FindOnPath(args[0]),
            (Find, 2) => await FindExecutable(args[0], args[1]),
            (InitializeShell, 0) => await Initialize(),
            (Cmd, _) => await Command(args),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }

    private static Atom A(string name) => Term.A(name);

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Bif(string function, params Term[] args)
        => Call(ErlangModuleNames.Module, function, args);

    private ValueTask<Term> SystemInfo(string key)
        => Bif(OsNativeNames.SystemInfo, A(key));

    private async ValueTask<Term> EnvironmentStrings()
    {
        using var site = Site(OsNativeNames.GetEnv, 0, L.Environment);
        var rows = await Call(OsNativeNames.Module, OsNativeNames.Env);
        var result = new List<Term>();
        foreach (var row in Cons.Items(rows))
        {
            if (row is TupleTerm { Items: [var key, var value] })
                result.Add(await Call(ListModuleNames.Module, Flatten, Term.List(key, Term.I('='), value)));
        }

        return Cons.From(result);
    }

    private async ValueTask<Term> GetEnvironment(IReadOnlyList<Term> args)
    {
        try
        {
            var result = await Call(OsNativeNames.Module, OsNativeNames.GetEnv, args[0]);

            return result is Atom { Name: ErlangBooleanAtoms.False } ? args[1] : result;
        }
        catch (ErlangException error) when (error.ExceptionClass == CommonAtomNames.Error)
        {
            throw BadArgument(OsNativeNames.GetEnv, args);
        }
    }

    private async ValueTask<Term> Performance(IReadOnlyList<Term> args)
    {
        try
        {
            var now = await Call(OsNativeNames.Module, OsNativeNames.PerfCounter);

            return await Bif(
                ErlangClockNames.Convert,
                now,
                A(ErlangClockNames.PerfCounter),
                args[0]
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == CommonAtomNames.Error)
        {
            throw BadArgument(OsNativeNames.PerfCounter, args);
        }
    }
}
