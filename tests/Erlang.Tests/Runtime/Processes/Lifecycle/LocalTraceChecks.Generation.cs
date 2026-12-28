using static Erlang.Term;
using static Erlang.Tests.LocalTraceNames;
using Closure = Erlang.Tests.BeamClosureHostNames;
using Fixtures = Erlang.Tests.NifBeamEntryHostNames;
using Trace = Erlang.ProcessTraceNames;

namespace Erlang.Tests;

internal sealed partial class LocalTraceChecks
{
    internal static async Task Generation()
    {
        foreach (bool same in new[] { false, true })
        {
            await using var runtime = await Create(false);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await using var child = new RuntimeNodeFoundationHostActor(runtime);
            try
            {
                await actor.InvokeAsync(context => new LocalTraceChecks(context, child).CheckGeneration(same));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"{Failure} {same}", error);
            }
        }
    }

    private async Task<bool> CheckGeneration(bool same)
    {
        var firstBytes = BeamStoredFunctionAccess.Bytes();
        var first = Publish(parent.Runtime, firstBytes);
        var old = (FunctionTerm)await Invoke(first.Name, Closure.Make, I(Closure.Capture));
        var helper = Tuple(A(first.Name), A(Closure.Generated), I(2));
        var make = Tuple(A(first.Name), A(Closure.Make), I(1));
        var argument = I(Closure.Argument);
        var captured = Call(
            first.Name,
            Closure.Generated,
            argument,
            I(Closure.Capture)
        );
        var result = I(Closure.Result);

        Task<Term> Apply(FunctionTerm function, Term value)
            => target.InvokeAsync(child => function.Invoke(child, [value]).AsTask());

        await Configure();
        await Pattern(
            helper,
            Yes,
            LocalOptions,
            1
        );
        Equal(result, await Apply(old, argument));
        await Expect(captured);
        var exception = Match(ExceptionTrace);
        await Pattern(
            helper,
            exception,
            LocalOptions,
            1
        );
        Equal(result, await Apply(old, argument));
        await Expect(captured, Event(Trace.Return, helper, result));
        try
        {
            await Apply(old, A(Invalid));
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            Equal(A(ErlangErrorReasons.BadArithmetic), error.Reason);
        }
        await Expect(
            Call(
                first.Name,
                Closure.Generated,
                A(Invalid),
                I(Closure.Capture)
            ),
            Event(Trace.Exception, helper, Tuple(A(ErlangExceptionClasses.Error), A(ErlangErrorReasons.BadArithmetic)))
        );
        await Pattern(
            make,
            Yes,
            LocalOptions,
            1
        );
        Equal(Tuple(A(Closure.Success), result, Yes), await Invoke(first.Name, Closure.Run));
        await Expect(Call(first.Name, Closure.Make, I(Closure.Capture)), captured, Event(Trace.Return, helper, result));

        var replacement = same ? firstBytes : Resource(Fixtures.ClosureChangedModule677, Fixtures.ClosureChangedHash677);
        var second = Publish(parent.Runtime, replacement);
        if (first.Name != second.Name || first.NativeMd5.Equals(second.NativeMd5) != same)
            throw new InvalidOperationException(Failure);
        // Exercise old code before any query can retire a stale weak target.
        Equal(result, await Apply(old, argument));
        var current = (FunctionTerm)await Invoke(second.Name, Closure.Make, I(Closure.OtherCapture));
        Equal(I(Closure.OtherResult), await Apply(current, argument));
        await Expect();
        await Info(helper, No, No);
        await Info(make, No, No);

        await Pattern(
            helper,
            Yes,
            LocalOptions,
            1
        );
        Equal(I(Closure.OtherResult), await Apply(current, argument));
        await Expect(Call(
            second.Name,
            Closure.Generated,
            argument,
            I(Closure.OtherCapture)
        ));
        Equal(result, await Apply(old, argument));
        // A byte-identical reload redirects the existing fun entry. Changed
        // code retains its old execution generation until purge.
        await Expect(same ? [captured] : []);
        var isolated = BeamModule.Prepare(firstBytes);
        var unrelated = (FunctionTerm)await target.InvokeAsync(child => isolated.Invoke(child, Closure.Make, I(Closure.Capture)).AsTask());
        Equal(result, await Apply(unrelated, argument));
        await Expect();
        await Pattern(
            helper,
            No,
            LocalOptions,
            1
        );
        Equal(result, await Apply(old, argument));
        await Expect();

        return true;
    }
}
