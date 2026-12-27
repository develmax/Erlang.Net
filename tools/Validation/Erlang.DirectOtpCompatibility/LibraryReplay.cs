using Erlang;
using static Erlang.Term;
using static LibraryCheckNames;
using static LinkedCheckNames;
using static ServerCheckNames;

internal static class LibraryReplay
{
    internal static void AddHost(HashSet<string> declared, List<RuntimeModuleSelection> options)
    {
        if (declared.Remove(Core))
        {
            declared.UnionWith(CoreDependencies);
            options.Add(RuntimeModuleSelection.Managed(Core, CoreDependencies));
        }
        if (declared.Contains(Supervisor))
            ServerReplay.AddHost(declared, options);
    }

    internal static async ValueTask Configure(ProcessContext context, string module)
    {
        if (module == Asn)
            await LibraryCaptureAdmission.Verify(context);
        if (module is not (DtlsSupervisor or InetsSupervisor))
            return;
        context.TrapExits = true;
        await ServiceReplay.Configure(context);
        if (module == InetsSupervisor && LocalApplicationHost.Attach(context.Runtime) is null)
            throw new InvalidDataException(DirectCheckNames.Invalid);
    }

    internal static async ValueTask<Term> Listen(ProcessContext context, LinkedCase test)
    {
        if (test.Name != DtlsSupervisor || test.Probe.Module != DtlsSupervisor)
            throw new InvalidDataException(DirectCheckNames.Invalid);
        if (test.Probe.Function == LookupListener)
        {
            Term result = await test.Invoke(context);
            if (result is TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
            {
                if (!pid.Equals(context.Self) || !context.Runtime.IsAlive(pid))
                    throw new InvalidDataException(DirectCheckNames.Invalid);

                return Tuple(A(Ok), A(Current));
            }

            return result;
        }
        if (test.Probe.Function != RegisterListener || test.Probe.Arguments is not [Atom fixture, var ip, var port])
            throw new InvalidDataException(DirectCheckNames.Invalid);
        Pid caller = context.Self;
        Term owner = caller;
        Pid handler = caller;
        switch (fixture.Name)
        {
            case Dead:
            case Stale:
                var worker = context.Runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
                await worker.Completion.WaitAsync(Deadline);
                if (context.Runtime.IsAlive(worker.Pid))
                    throw new InvalidDataException(DirectCheckNames.Invalid);
                if (fixture.Name == Dead)
                    owner = worker.Pid;
                else
                {
                    owner = A(ServiceCheckNames.Undefined);
                    handler = worker.Pid;
                }
                break;
            case Absent:
                owner = A(ServiceCheckNames.Undefined);
                break;
            case Current:
                break;
            default:
                throw new InvalidDataException(DirectCheckNames.Invalid);
        }

        return await test.Invoke(context, [Tuple(owner, handler), ip, port]);
    }
}
