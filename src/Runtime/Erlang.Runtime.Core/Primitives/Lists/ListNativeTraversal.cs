namespace Erlang;

internal static class ListNativeTraversal
{
    internal static ValueTask<Term> Reverse(ProcessContext context, Term list, Term tail)
        => QueueCoreReverse.RunBif(context, list, tail);

    internal static async ValueTask<Term> Member(ProcessContext context, Term item, Term list)
        => CoreModules.Boolean(await QueueMemberExecution.Search(
            context,
            item,
            list,
            false
        ));
}
