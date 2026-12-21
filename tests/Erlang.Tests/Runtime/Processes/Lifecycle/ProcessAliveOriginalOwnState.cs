namespace Erlang.Tests;

internal static class ProcessAliveOriginalOwnState
{
    internal static void Check(Term value)
    {
        Term[] rows = Cons.Items(value).ToArray();
        ProcessAliveOriginalAccess.Require(rows.Length == ProcessAliveOriginalNames.OwnCases.Length);
        for (int index = 0; index < rows.Length; index++)
        {
            ProcessAliveOriginalAccess.Require(rows[index] is TupleTerm { Items.Count: 2 });
            var row = (TupleTerm)rows[index];
            ProcessAliveOriginalAccess.Require(row.Items[0].Equals(Term.A(ProcessAliveOriginalNames.OwnCases[index]))
                && row.Items[1] is TupleTerm { Items.Count: 2 });
            var result = (TupleTerm)row.Items[1];
            // The unchanged source checks exact invocation arguments and the top
            // native frame before returning this proof. Retain complete raw data.
            ProcessAliveOriginalAccess.Require(result.Items[0].Equals(Term.A(ProcessAliveOriginalNames.True))
                && result.Items[1] is TupleTerm { Items.Count: 4 });
            var caught = (TupleTerm)result.Items[1];
            ProcessAliveOriginalAccess.Require(caught.Items[0].Equals(Term.A(ProcessAliveOriginalNames.Exception))
                && caught.Items[1].Equals(Term.A(ProcessAliveOriginalNames.Error))
                && caught.Items[2].Equals(Term.A(ProcessAliveOriginalNames.BadArgument)));
            ProcessAliveOriginalAccess.Require(Cons.Items(caught.Items[3]).Any());
        }
    }
}
