using System.Text;
using Erlang;
namespace Erlang.Tests;

internal static class InternalTextAuxHostChecks
{
    internal static async Task TextBudget()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction body = InternalTextAuxHostAccess.Body(runtime, InternalTextAuxHostNames.Text, 2);
        await actor.InvokeAsync(async context =>
        {
            foreach (var row in new (Term Value, int Limit, string Limited, string Full)[]
            {
                (Term.I(123),2,"123","123"),
                (Term.A("abc"),2,"abc... ","abc"),
                (Term.A("λ"),3,"'λ'... ","'λ'"),
                (Term.Tuple(Term.I(1),Term.I(2)),2,"{1,... ","{1,2}"),
                (Term.Tuple(Term.I(1),Term.I(2)),3,"{1,2}... ","{1,2}"),
                (Term.String("abc"),2,"\"a... ","\"abc\""),
                (new BitString(Encoding.ASCII.GetBytes("abc")),2,"<<\"ab... ","<<\"abc\">>"),
                (new BitString(new byte[]{0,1,2}),2,"<<0,1... ","<<0,1,2>>"),
                (new BitString(new byte[]{160},3),2,"<<5:3>>","<<5:3>>")
            })
            {
                InternalTextAuxHostAccess.Require((await body(context, [row.Value, Term.I(row.Limit)])).Equals(InternalTextAuxHostAccess.Bytes(row.Limited)));
                InternalTextAuxHostAccess.Require((await body(context, [row.Value, Term.A(InternalTextAuxHostNames.Undefined)])).Equals(InternalTextAuxHostAccess.Bytes(row.Full)));
                InternalTextAuxHostAccess.Require(InternalTextAuxHostAccess.Display(runtime, row.Value).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(row.Full + "\n")));
            }

            return true;
        });
    }

    internal static async Task OwnerAndFailure()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext own = await actor.Ready;
        ErlangFunction body = InternalTextAuxHostAccess.Body(runtime, InternalTextAuxHostNames.Text, 2);
        await actor.InvokeAsync(async context =>
        {
            Term[] args = [Term.A("foo"), Term.I(1)];
            bool refused = false;
            try
            {
                await body(context, args);
            }
            catch (ErlangException error)
            {
                refused = error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Term.A(InternalTextAuxHostNames.BadArgument));
                Term frame = Cons.Items(error.StackTraceTerm).First();
                InternalTextAuxHostAccess.Require(frame is TupleTerm { Items: [Atom { Name: InternalTextAuxHostNames.Module }, Atom { Name: InternalTextAuxHostNames.Text }, var values, _] } && values.Equals(Cons.From(args)));
            }
            InternalTextAuxHostAccess.Require(refused);

            return true;
        });
        await using var foreign = new ProcessRuntime(1);
        await foreign.InitializeModulesAsync(_ => { });
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        await other.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                await body(context, [Nil.Value, Term.I(2)]);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            InternalTextAuxHostAccess.Require(refused);

            return true;
        });
        await actor.DisposeAsync();
        await runtime.DisposeAsync();
        bool closed = false;
        try
        {
            await body(own, [Nil.Value, Term.I(2)]);
        }
        catch (ObjectDisposedException)
        {
            closed = true;
        }
        InternalTextAuxHostAccess.Require(closed);
    }

    internal static async Task AuxiliaryParticipants()
    {
        await using var runtime = new ProcessRuntime(InternalTextAuxHostNames.Participants);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction body = InternalTextAuxHostAccess.Body(runtime, InternalTextAuxHostNames.Auxiliary, 0);
        await actor.InvokeAsync(async context =>
        {
            InternalTextAuxHostAccess.Require((await body(context, Array.Empty<Term>())).Equals(Term.I(InternalTextAuxHostNames.Participants)));
            await runtime.Modules.Call(
                context,
                InternalTextAuxHostNames.Runtime,
                InternalTextAuxHostNames.SystemFlag,
                Term.A(InternalTextAuxHostNames.Online),
                Term.I(1)
            );
            InternalTextAuxHostAccess.Require((await body(context, Array.Empty<Term>())).Equals(Term.I(InternalTextAuxHostNames.Participants)));

            return true;
        });
        IReadOnlyList<int> identities = await InternalTextAuxHostAccess.RunAuxiliary(runtime);
        InternalTextAuxHostAccess.Require(identities.SequenceEqual(Enumerable.Range(1, InternalTextAuxHostNames.Participants)));
        await actor.InvokeAsync(async context =>
{
    await runtime.Modules.Call(
        context,
        InternalTextAuxHostNames.Runtime,
        InternalTextAuxHostNames.SystemFlag,
        Term.A(InternalTextAuxHostNames.Online),
        Term.I(InternalTextAuxHostNames.Participants)
    );

    return true;
});
    }
}
