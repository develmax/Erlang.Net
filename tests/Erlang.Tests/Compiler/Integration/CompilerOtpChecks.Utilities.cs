using M = Erlang.DirectOtpModuleNames;
using U = Erlang.Tests.UtilityOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static partial class CompilerOtpChecks
{
    private static void RegisterUtilities(Action<string, Func<Task>> test)
    {
        test(U.NameAllocation, () => Run(VerifyNameAllocation));
        test(U.NameMailbox, () => Run(VerifyNameMailbox));
        test(U.NameFailure, () => Run(VerifyNameFailure));
        test(U.EnvironmentUpdate, () => Run(VerifyEnvironmentUpdate));
        test(U.LazyBinding, () => Run(VerifyLazyBinding));
        test(U.MapError, () => Run(VerifyMapError));
        test(U.RangeGrowth, () => Run(VerifyRangeGrowth));
        test(U.DistinctKeys, () => Run(VerifyDistinctKeys));
        test(U.VersionBranch, () => Run(VerifyVersionBranch));
        test(U.VersionFormat, () => Run(VerifyVersionFormat));
        test(U.MalformedVersions, () => Run(VerifyMalformedVersions));
    }

    private static ValueTask<Term> Allocator(ProcessContext context, string operation, params Term[] args)
        => Call(
            context,
            M.Name_asn1ct_name,
            operation,
            args
        );

    private static ValueTask<Term> EnvironmentCall(ProcessContext context, string operation, params Term[] args)
        => Call(
            context,
            M.Name_rec_env,
            operation,
            args
        );

    private static ValueTask<Term> VersionCall(ProcessContext context, string operation, params Term[] args)
        => Call(
            context,
            M.Name_versions,
            operation,
            args
        );

    private static async Task VerifyNameAllocation(ProcessContext context)
    {
        var name = A(U.Name);
        Require((await Allocator(context, U.Start)).Equals(A(U.Ok)));
        Require((await Allocator(context, U.Current, name)).Equals(name));
        Require((await Allocator(context, U.Next, name)).Equals(A(U.FirstName)));
        await Allocator(context, U.New, name);
        await Allocator(context, U.New, name);
        Require((await Allocator(context, U.All, name)).Equals(List(A(U.FirstName), A(U.SecondName))));
        Require((await Allocator(context, U.Previous, name)).Equals(A(U.FirstName)));
        await Allocator(context, U.Start);
        Require(await Allocator(context, U.All, name) is Nil);
    }

    private static async Task VerifyNameMailbox(ProcessContext context)
    {
        await Allocator(context, U.Start);
        var marker = Tuple(A(U.NotAReply), A(U.Invalid));
        context.Runtime.Send(context.Self, marker);
        Require((await Allocator(context, U.Current, A(U.Name))).Equals(A(U.Name)));
        Require(marker.Equals(await context.ReceiveAsync<Term>(value => value, GenContractNames.Deadline)));
    }

    private static async Task VerifyNameFailure(ProcessContext context)
    {
        await Allocator(context, U.Start);
        try
        {
            await Allocator(context, U.Previous, A(U.Name));
            throw new InvalidOperationException(CompilerOtpTestNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Exit && error.Reason.Equals(A(U.Missing)));
        }
        Require((await Allocator(context, U.Current, A(U.Name))).Equals(A(U.Name)));
    }

    private static async Task VerifyEnvironmentUpdate(ProcessContext context)
    {
        var empty = await EnvironmentCall(context, U.Empty);
        var first = await EnvironmentCall(
            context,
            U.Bind,
            I(1),
            A(U.Name),
            empty
        );
        var next = await EnvironmentCall(
            context,
            U.Bind,
            I(1),
            A(U.FirstName),
            first
        );
        Require((await EnvironmentCall(
            context,
            U.Get,
            I(1),
            first
        )).Equals(A(U.Name)));
        Require((await EnvironmentCall(
            context,
            U.Lookup,
            I(1),
            next
        )).Equals(Tuple(A(U.Ok), A(U.FirstName))));
        Require((await EnvironmentCall(
            context,
            U.Delete,
            I(1),
            next
        )).Equals(empty));
    }

    private static async Task VerifyLazyBinding(ProcessContext context)
    {
        var empty = await EnvironmentCall(context, U.Empty);
        var identity = new ExternalFunctionIdentity(A(ErlangModuleNames.Module), A(U.Minimum), 2);
        var callback = context.Runtime.Functions.External(context.Runtime, identity);
        var env = await EnvironmentCall(
            context,
            U.Recursive,
            List(I(1), I(2)),
            List(I(8), I(9)),
            callback,
            empty
        );
        Require(env is Cons { Head: TupleTerm { Items: [Atom { Name: U.Record }, MapTerm first, var copy] } }
            && first.Equals(copy) && first.Entries.All(item => item.Value is FunctionTerm { Arity: 1 }));
        var pruned = await EnvironmentCall(
            context,
            U.Delete,
            I(1),
            env
        );
        Require((await EnvironmentCall(
            context,
            U.Get,
            I(2),
            pruned
        )).Equals(I(9)));
        Require((await EnvironmentCall(context, U.Keys, pruned)).Equals(List(I(2))));
        Require((await EnvironmentCall(
            context,
            U.Get,
            I(1),
            env
        )).Equals(I(8)));
    }

    private static async Task VerifyMapError(ProcessContext context)
    {
        try
        {
            await EnvironmentCall(context, U.Size, List(Tuple(A(U.Map), A(U.Invalid))));
            throw new InvalidOperationException(CompilerOtpTestNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Tuple(A(U.BadMap), A(U.Invalid))));
            Require(Cons.Items(error.StackTraceTerm).ToArray() is [_, TupleTerm
            {
                Items: [Atom { Name: M.Name_rec_env }, Atom { Name: U.EnvironmentSize }, _, _]
            }, ..]);
        }
    }

    private static async Task VerifyRangeGrowth(ProcessContext context)
    {
        // OTP's default seed yields 957 and 472. Two collisions force the
        // next draw through the enlarged range before the callback runs.
        var empty = await EnvironmentCall(context, U.Empty);
        var first = await EnvironmentCall(
            context,
            U.Bind,
            I(U.FirstKey),
            A(U.Name),
            empty
        );
        var input = await EnvironmentCall(
            context,
            U.Bind,
            I(U.SecondKey),
            A(U.Name),
            first
        );
        Require((await EnvironmentCall(context, U.NewKey, input)).Equals(I(U.GrownKey)));
    }

    private static async Task VerifyDistinctKeys(ProcessContext context)
    {
        var empty = await EnvironmentCall(context, U.Empty);
        var keys = await EnvironmentCall(
            context,
            U.NewKeys,
            I(U.KeyCount),
            empty
        );
        Require(Cons.Items(keys).Distinct().Count() == U.KeyCount);
        Require((await EnvironmentCall(context, U.Size, empty)).Equals(I(0)));
    }

    private static async Task VerifyVersionBranch(ProcessContext context)
    {
        var branch = await VersionCall(context, U.Branch, new BitString("35.3.0.2"u8));
        Require(branch.Equals(new BitString("35.3.0."u8)));
        Require((await VersionCall(context, U.BranchBase, branch)).Equals(new BitString("35.3"u8)));
    }

    private static async Task VerifyVersionFormat(ProcessContext context)
    {
        var version = new BitString("29.2.1"u8);
        var parts = await VersionCall(context, U.VersionList, version);
        Require(parts.Equals(List(I(29), I(2), I(1))));
        Require((await VersionCall(context, U.VersionText, parts)).Equals(version));
        Require((await VersionCall(
            context,
            U.Compare,
            version,
            new BitString("29.2"u8)
        )).Equals(A(U.Descendant)));
    }

    private static async Task VerifyMalformedVersions(ProcessContext context)
    {
        foreach (Term version in new Term[] { new BitString("29.02"u8), new BitString([0x30, 0xC2]), new BitString("0😀.1"u8) })
        {
            Require((await VersionCall(context, U.Check, version)).Equals(A(U.False)));
            try
            {
                await VersionCall(context, U.VersionList, version);
                throw new InvalidOperationException(CompilerOtpTestNames.Failure);
            }
            catch (ErlangException error)
            {
                Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            }
        }
    }
}
