namespace Erlang.Tests;

internal static class DebugUnalignedChecks
{
    internal static async Task Source()
    {
        await using var runtime = new ProcessRuntime();
        await DebugUnalignedAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            BitString[] inputs = [new([]), new([0xA8], 5), new([0, 255, 128, 1]), new(new byte[64]), new(new byte[129])];
            foreach (BitString input in inputs)
                for (int offset = 1; offset < 8; offset++)
                {
                    BitString result = (BitString)await runtime.Modules.Call(
                        context,
                        DebugUnalignedNames.Module,
                        DebugUnalignedNames.Function,
                        input,
                        Term.I(offset)
                    );
                    DebugUnalignedAccess.Representation(input, result, offset);
                    BitString nested = (BitString)await runtime.Modules.Call(
                        context,
                        DebugUnalignedNames.Module,
                        DebugUnalignedNames.Function,
                        result,
                        Term.I(8 - offset)
                    );
                    DebugUnalignedAccess.Representation(result, nested, 8 - offset);
                }

            return true;
        });
    }

    internal static async Task Owner()
    {
        await using var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        await DebugUnalignedAccess.Initialize(runtime);
        await foreign.InitializeModulesAsync(_ => { });
        ErlangFunction body = DebugUnalignedAccess.Capture(runtime);
        await using (var other = new RuntimeNodeFoundationHostActor(foreign))
            await other.InvokeAsync(async context =>
            {
                bool rejected = false;
                try
                {
                    await body(context, [new BitString([]), Term.I(1)]);
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }
                DebugUnalignedAccess.Require(rejected);

                return true;
            });
        ProcessContext? saved = null;
        await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
            await actor.InvokeAsync(async context =>
            {
                saved = context;
                foreach (Term offset in new Term[] { Term.I(0), Term.I(8), Term.I(-1), new Integer(System.Numerics.BigInteger.One << 100), Term.A(DebugUnalignedNames.Invalid) })
                {
                    bool badarg = false;
                    try
                    {
                        await body(context, [new BitString([]), offset]);
                    }
                    catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                    {
                        badarg = true;
                    }
                    DebugUnalignedAccess.Require(badarg);
                }
                DebugLocksAccess.Cancel(context);
                bool canceled = false;
                try
                {
                    await body(context, [new BitString([]), Term.I(1)]);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                DebugUnalignedAccess.Require(canceled);

                return true;
            });
        await runtime.DisposeAsync();
        bool closed = false;
        try
        {
            await body(saved!, [new BitString([]), Term.I(1)]);
        }
        catch (ObjectDisposedException)
        {
            closed = true;
        }
        DebugUnalignedAccess.Require(closed);
    }
}
