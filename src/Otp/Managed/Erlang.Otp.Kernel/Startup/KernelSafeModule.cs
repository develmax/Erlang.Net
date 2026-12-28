// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/kernel.erl.
// Copyright Ericsson AB 1996-2025. See licenses/OTP-LICENSE.txt.
using N = Erlang.KernelSafeNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal static class KernelSafeModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            target.RegisterReviewedManagedLibrary789(
                P.Kernel,
                N.Init,
                1,
                Init
            );
            target.RegisterReviewedManagedLibrary789(
                P.Kernel,
                ApplicationApi.Stop,
                1,
                static (_, _) => ValueTask.FromResult<Term>(A(P.Ok))
            );
        }));

    private static async ValueTask<Term> Init(ProcessContext context, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(P.Kernel, N.Init);
        if (args[0] is Nil or Atom { Name: N.OnLoad })
            throw new ErlangException(Term.Tuple(A(N.Unsupported), args[0]));
        if (args[0] is not Atom { Name: N.Safe })
            throw FileSource.Error(
                context,
                N.Init,
                args,
                A(ErlangErrorReasons.FunctionClause),
                N.InitLine,
                module: P.Kernel,
                source: N.Source
            );

        ValueTask<Term> Read(string key) => context.Runtime.Modules.Call(
            context,
            ApplicationModule.Name,
            ApplicationApi.GetEnv,
            A(P.Kernel),
            A(key)
        );

        // Keep the source's separate reads. The public environment table can
        // change between checks, including between the boot flag and its arguments.
        var flags = Map((N.Strategy, A(N.OneForOne)), (N.Intensity, I(N.MaxRestarts)), (N.Period, I(N.WindowSeconds)));
        var children = new List<Term>();
        if (Enabled(await Read(N.StartBoot)))
        {
            var hosts = await Read(N.BootSlaves) is TupleTerm { Items: [Atom { Name: P.Ok }, var slaves] }
                ? slaves : Nil.Value;
            children.Add(Child(N.Boot, N.BootModule, Term.List(hosts)));
        }
        if (Enabled(await Read(N.StartDisk)))
        {
            const string server = DiskLogReadLibraryNames.Server;
            const string supervisor = DiskLogServiceLibraryNames.Supervisor;
            children.Add(Child(server, server, shutdown: N.RegistryShutdownMilliseconds));
            children.Add(Child(supervisor, supervisor, type: N.Supervisor));
        }
        if (Enabled(await Read(N.StartPg))) children.Add(Child(N.Pg, N.Pg));

        return Term.Tuple(A(P.Ok), Term.Tuple(flags, Cons.From(children)));
    }

    private static bool Enabled(Term value) => value is TupleTerm { Items: [Atom { Name: P.Ok }, Atom { Name: P.True }] };

    private static MapTerm Child(
        string name,
        string module,
        Term? args = null,
        string type = N.Worker,
        int shutdown = N.ShutdownMilliseconds
    ) => Map(
        (N.Id, A(name)),
        (ApplicationApi.Start, Term.Tuple(A(module), A(N.StartLink), args ?? Nil.Value)),
        (N.Restart, A(N.Permanent)),
        (P.Shutdown, I(shutdown)),
        (P.Type, A(type)),
        (N.Modules, Term.List(A(module)))
    );

    private static MapTerm Map(params (string Key, Term Value)[] pairs)
        => new(pairs.Select(pair => KeyValuePair.Create<Term, Term>(A(pair.Key), pair.Value)));
}
