namespace Erlang.NifNativeBackend;

internal static class ResourceQueueObservation
{
    internal static async ValueTask<Term> Execute(ProcessContext context, Term libraryPath)
    {
        var runtime = context.Runtime;
        Term loaded = await runtime.Modules.Call(
            context,
            ResourceProtocolNames.FamilyModule,
            ResourceQueueNames.Load,
            libraryPath,
            Term.I(0)
        );
        NifNativeHarness.Require(loaded.Equals(Term.A(ResourceQueueNames.LoadSucceeded)));

        return await runtime.Modules.Call(context, ResourceQueueNames.Module, ResourceProtocolNames.Run);
    }

    internal static bool BothCasesReturned(Term observed)
    {
        Term[] rows = Cons.Items(observed).ToArray();
        string[] modes = [ResourceQueueNames.Consume, ResourceQueueNames.Abandon];
        if (rows.Length != modes.Length) return false;
        for (int index = 0; index < rows.Length; index++)
        {
            if (rows[index] is not TupleTerm { Items: [Atom mode, TupleTerm { Items: [TupleTerm result, var cleanup] }] }
                || mode.Name != modes[index]
                || result.Items is not [Atom { Name: ResourceQueueNames.Returned }, _, _, _, _]) return false;
            Term[] actions = Cons.Items(cleanup).ToArray();
            if (actions is not [
                TupleTerm { Items: [Atom { Name: ResourceQueueNames.SenderCleanup }, Atom { Name: ResourceQueueNames.CleanupSucceeded }] },
                TupleTerm { Items: [Atom { Name: ResourceQueueNames.ReceiverCleanup }, Atom { Name: ResourceQueueNames.CleanupSucceeded }] }
            ]) return false;
        }

        return true;
    }
}
