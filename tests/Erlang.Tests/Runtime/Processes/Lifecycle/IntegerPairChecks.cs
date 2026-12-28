using System.Numerics;
using BindingFlags = System.Reflection.BindingFlags;
using static Erlang.Tests.IntegerPairNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Bounds = Erlang.Tests.ListIntegerFragmentNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Identity = Erlang.Tests.IntegerIdentityNames;
using Roots = Erlang.Tests.BeamOwnedRootsNames;
using Trace = Erlang.Tests.InternalTraceHostNames;

namespace Erlang.Tests;

internal static class IntegerPairChecks
{
    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
        => IntegerArithmeticChecks.Create(Module, (Source, SourceDigest), (Image, ImageDigest));

    private static ValueTask<Term> Evaluate(
        ProcessContext context,
        Term left,
        Term right,
        Term extra,
        string order
    ) => context.Runtime.Modules.Call(
        context,
        Module,
        Combine,
        left,
        right,
        extra,
        Term.A(order)
    );

    // The combined operation normalizes only once. A one-bit product
    // overflow can cancel, even at the maximum signed digit count.
    private static async Task Limits(RuntimeNodeFoundationHostActor actor)
    {
        foreach (var order in new[] { First, Last, Separate })
            foreach (var sign in new[] { 1, -1 })
            {
                BigInteger value = sign * (BigInteger.One << (Bounds.DigitLimit * IntPtr.Size * 8 - 1));
                foreach (var (factor, extra) in new (int Factor, BigInteger Extra)[]
                {
                (2, -value), (2, -sign), (2, 0), (2, sign),
                (1, value), (1, value - sign), (-1, -value), (-1, sign - value), (-2, value)
                })
                {
                    bool representable = Math.Abs(factor) == 2
                        ? order != Separate && extra.Sign == -sign * Math.Sign(factor)
                        : BigInteger.Abs(extra) < BigInteger.Abs(value);
                    await actor.InvokeAsync(async context =>
                    {
                        try
                        {
                            var number = await Evaluate(
                                context,
                                new Integer(value),
                                Term.I(factor),
                                new Integer(extra),
                                order
                            );
                            Check(representable && number is Integer result && result.Value == value * factor + extra);
                        }
                        catch (ErlangException error)
                        {
                            Check(!representable && error.Reason.Equals(Term.A(Bounds.SystemLimit)));
                            // If the product itself overflows, the original arguments
                            // must survive unwinding, even for these maximum sizes.
                            if (Math.Abs(factor) == 2)
                            {
                                var frame = (TupleTerm)((Cons)error.StackTraceTerm).Head;
                                Check(frame.Items[0].Equals(Term.A(Guard.ErlangModule))
                                    && frame.Items[1].Equals(Term.A(Identity.Times))
                                    && frame.Items[2].Equals(Term.List(new Integer(value), Term.I(factor))));
                            }
                        }
                        finally
                        {
                            await context.Runtime.Modules.Call(context, Guard.ErlangModule, Collector.Function);
                        }

                        return true;
                    });
                }
            }
    }

    internal static async Task Fallback()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var large = new Integer(BigInteger.One << ListSequenceNames.Magnitude);
        await Limits(actor);
        await actor.InvokeAsync(async context =>
        {
            foreach (var order in new[] { First, Last })
            {
                var zero = await Evaluate(
                    context,
                    new FloatTerm(-0.0),
                    Term.I(2),
                    new FloatTerm(-0.0),
                    order
                );
                Check(zero is FloatTerm number && BitConverter.DoubleToInt64Bits(number.Value) == long.MinValue);
                foreach (var arguments in new Term[][]
                {
                    [Term.A(NonNumeric), large, Term.I(0)],
                    [large, Term.A(NonNumeric), Term.I(1)],
                    [large, large, Term.A(NonNumeric)]
                })
                {
                    try
                    {
                        _ = await Evaluate(
                            context,
                            arguments[0],
                            arguments[1],
                            arguments[2],
                            order
                        );
                        throw new InvalidOperationException(Failure);
                    }
                    catch (ErlangException error)
                    {
                        Check(error.Reason.Equals(Term.A(Bounds.BadArithmetic)));
                        bool product = arguments[2] is Atom;
                        var frame = (TupleTerm)((Cons)error.StackTraceTerm).Head;
                        Check(frame.Items[0].Equals(Term.A(Guard.ErlangModule))
                            && frame.Items[1].Equals(Term.A(product ? Identity.Plus : Identity.Times))
                            && frame.Items[2].Equals(product
                                ? Term.List(new Integer(large.Value * large.Value), arguments[2])
                                : Term.List(arguments[0], arguments[1])));
                    }
                }
            }

            return true;
        });

        var calls = new List<string>();
        runtime.Modules.Apply(registry =>
        {
            registry.DeleteModule(Guard.ErlangModule);
            foreach (var operation in new[] { Identity.Times, Identity.Plus })
                registry.Register(
                    Guard.ErlangModule,
                    operation,
                    2,
                    (_, arguments) =>
                    {
                        Check(arguments.All(item => item is Integer && Property(item, ListSequenceNames.OwnedInteger) is null));
                        calls.Add(operation);
                        var left = ((Integer)arguments[0]).Value;
                        var right = ((Integer)arguments[1]).Value;
                        var value = operation == Identity.Times ? left * right + 1 : left + right + 3;

                        return ValueTask.FromResult<Term>(new Integer(value));
                    }
                );
        });
        foreach (var order in new[] { First, Last })
        {
            calls.Clear();
            var answer = await actor.InvokeAsync(async context => await Evaluate(
                context,
                large,
                large,
                Term.I(1),
                order
            ));
            Check(answer.Equals(new Integer(large.Value * large.Value + 5)));
            Check(calls.SequenceEqual([Identity.Times, Identity.Plus]));
        }
    }

    internal static async Task Observed()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var control = new RuntimeNodeFoundationHostActor(runtime);
        var target = (await actor.Ready).Self;
        var large = new Integer(BigInteger.One << ListSequenceNames.Magnitude);
        var product = new Integer(large.Value * large.Value);
        var increment = Term.I(1);
        var sum = new Integer(product.Value + 1);

        Task<Term> FromControl(string name, params Term[] arguments)
            => control.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                Guard.ErlangModule,
                name,
                arguments
            ));

        Term Mfa(string operation) => Term.Tuple(Term.A(Guard.ErlangModule), Term.A(operation), Term.I(2));

        var enabled = Term.A(Trace.True);
        Check((await FromControl(
            Trace.Trace,
            target,
            enabled,
            Term.List(Term.A(Trace.Call))
        )).Equals(Term.I(1)));
        foreach (var operation in new[] { Identity.Times, Identity.Plus })
            Check((await FromControl(Trace.Pattern, Mfa(operation), enabled)).Equals(Term.I(1)));

        foreach (var order in new[] { First, Last, Repeat, Separate })
        {
            int checkpoints = 0;

            // A fused instruction publishes one fragment. The two control
            // expressions each publish two. Force every new fragment to move.
            ValueTask Observe(ProcessContext context, string opcode)
            {
                if (opcode == Operation)
                {
                    var heap = Property(context, Roots.Heap);
                    int words = checkpoints == 0 || order is Repeat or Separate ? ProductWords : 0;
                    Check((long)Property(heap, Bounds.Fragments) == words);
                    Call(heap, Roots.Collect);
                    Check((long)Property(heap, Bounds.Fragments) == 0);
                    checkpoints++;
                }

                return ValueTask.CompletedTask;
            }

            await actor.InvokeAsync(async context =>
            {
                ValueTask<Term> Invoke(string name, params Term[] args)
                    => runtime.Modules.Call(
                        context,
                        Guard.ErlangModule,
                        name,
                        args
                    );

                var flag = Term.A(ProcessSavedCallNames.Flag);
                var item = Term.A(ProcessInfoNames.LastCalls);
                Check((await Invoke(Guard.ProcessFlag, flag, Term.I(Slots))).Equals(Term.I(0)));
                Func<ProcessContext, string, ValueTask> callback = Observe;
                using var scope = (IDisposable)BeamTestTypes.Resolve(Roots.ProbeType)
                    .GetMethod(Roots.ProbeEnter, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [callback])!;
                var observed = await Evaluate(
                    context,
                    large,
                    large,
                    increment,
                    order
                );
                Check(observed.Equals(order == Repeat ? new Integer(product.Value * 2) : sum) && checkpoints == 2);

                var call = Term.Tuple(Term.A(Module), Term.A(Combine), Term.I(4));
                var info = Mfa(Guard.ProcessInfo);
                var history = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(history.Items[1].Equals(Term.List(call, info)));
                Check((await Invoke(Identity.Times, Term.I(7), Term.I(9))).Equals(Term.I(63)));
                Check((await Invoke(Identity.Plus, Term.I(63), Term.I(4))).Equals(Term.I(67)));
                var after = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(after.Items[1].Equals(Term.List(
                    call,
                    info,
                    Mfa(Identity.Times),
                    Mfa(Identity.Plus),
                    info
                )));
                Check((await Invoke(Guard.ProcessFlag, flag, Term.I(0))).Equals(Term.I(Slots)));

                return true;
            });

            foreach (var (name, left, right) in new[] { (Identity.Times, 7, 9), (Identity.Plus, 63, 4) })
            {
                var trace = await InternalTraceHostAccess.ReceiveTrace(control, EventTimeout);
                Check(trace is not null && trace.Equals(Term.Tuple(
                    Term.A(Trace.Message),
                    target,
                    Term.A(Trace.Call),
                    Term.Tuple(Term.A(Guard.ErlangModule), Term.A(name), Term.List(Term.I(left), Term.I(right)))
                )));
            }
            Check(await InternalTraceHostAccess.ReceiveTrace(control, TimeSpan.Zero) is null);
        }
    }
}
