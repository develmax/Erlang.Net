using System.Numerics;
using BindingFlags = System.Reflection.BindingFlags;
using static Erlang.Tests.IntegerDivisionPairNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Bounds = Erlang.Tests.ListIntegerFragmentNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Pair = Erlang.Tests.IntegerPairNames;
using Roots = Erlang.Tests.BeamOwnedRootsNames;
using Trace = Erlang.Tests.InternalTraceHostNames;

namespace Erlang.Tests;

internal static class IntegerDivisionPairChecks
{
    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
        => IntegerArithmeticChecks.Create(Module, (Source, SourceDigest), (Image, ImageDigest));

    private static bool RemainderFirst(string mode)
        => mode is Remainder or LinesR or UsesR;

    private static ValueTask<Term> Evaluate(
        ProcessContext context,
        Term left,
        Term right,
        string mode
    ) => context.Runtime.Modules.Call(
        context,
        Module,
        Pair.Combine,
        left,
        right,
        Term.A(mode)
    );

    internal static async Task Fallback()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var large = new Integer(BigInteger.One << ListSequenceNames.Magnitude);
        var invalid = Term.A(Pair.NonNumeric);
        await actor.InvokeAsync(async context =>
        {
            foreach (var (mode, _) in Profiles)
                foreach (var (left, right) in new (Term, Term)[]
                {
                (large, Term.I(0)), (invalid, large), (large, invalid),
                (new FloatTerm(1.0), large), (large, new FloatTerm(0.5))
                })
                {
                    try
                    {
                        _ = await Evaluate(
                            context,
                            left,
                            right,
                            mode
                        );
                        throw new InvalidOperationException(Failure);
                    }
                    catch (ErlangException error)
                    {
                        Check(error.Reason.Equals(Term.A(Bounds.BadArithmetic)));
                        var frame = (TupleTerm)((Cons)error.StackTraceTerm).Head;
                        Check(frame.Items[0].Equals(Term.A(Guard.ErlangModule))
                            && frame.Items[1].Equals(Term.A(RemainderFirst(mode) ? Modulo : Divide))
                            && frame.Items[2].Equals(Term.List(left, right)));
                    }
                }

            return true;
        });

        // A public body selected under either signature is opaque. Each
        // instruction must call its own body with detached arguments.
        var calls = new List<string>();
        runtime.Modules.Apply(registry =>
        {
            registry.DeleteModule(Guard.ErlangModule);
            foreach (var operation in new[] { Divide, Modulo })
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
                        var value = operation == Divide ? left / right + 1 : left % right + 2;

                        return ValueTask.FromResult<Term>(new Integer(value));
                    }
                );
        });
        foreach (var (mode, _) in Profiles)
        {
            calls.Clear();
            var answer = await actor.InvokeAsync(async context => await Evaluate(
                context,
                large,
                Term.I(3),
                mode
            ));
            bool reversed = RemainderFirst(mode);
            var quotient = large.Value / 3 + 1;
            var remainder = large.Value % 3 + 2;
            if (mode == UsesQ) remainder = quotient % 3 + 2;
            if (mode == UsesR) quotient = remainder / 3 + 1;
            Check(answer.Equals(Term.Tuple(new Integer(reversed ? remainder : quotient), new Integer(reversed ? quotient : remainder))));
            Check(calls.SequenceEqual(reversed ? [Modulo, Divide] : new[] { Divide, Modulo }));
        }
    }

    internal static async Task Observed()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var control = new RuntimeNodeFoundationHostActor(runtime);
        var target = (await actor.Ready).Self;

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
        foreach (var operation in new[] { Divide, Modulo })
            Check((await FromControl(Trace.Pattern, Mfa(operation), enabled)).Equals(Term.I(1)));

        foreach (var (mode, _) in Profiles)
        {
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
                Check((await Invoke(Guard.ProcessFlag, flag, Term.I(Pair.Slots))).Equals(Term.I(0)));
                var observed = await Evaluate(
                    context,
                    Term.I(17),
                    Term.I(3),
                    mode
                );
                Check(observed.Equals(mode switch
                {
                    Remainder or LinesR => Term.Tuple(Term.I(2), Term.I(5)),
                    UsesR => Term.Tuple(Term.I(2), Term.I(0)),
                    _ => Term.Tuple(Term.I(5), Term.I(2))
                }));

                var call = Term.Tuple(Term.A(Module), Term.A(Pair.Combine), Term.I(3));
                var info = Mfa(Guard.ProcessInfo);
                var history = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(history.Items[1].Equals(Term.List(call, info)));
                Check((await Invoke(Divide, Term.I(63), Term.I(9))).Equals(Term.I(7)));
                Check((await Invoke(Modulo, Term.I(63), Term.I(4))).Equals(Term.I(3)));
                var after = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(after.Items[1].Equals(Term.List(
                    call,
                    info,
                    Mfa(Divide),
                    Mfa(Modulo),
                    info
                )));
                Check((await Invoke(Guard.ProcessFlag, flag, Term.I(0))).Equals(Term.I(Pair.Slots)));

                return true;
            });

            foreach (var (name, right) in new[] { (Divide, 9), (Modulo, 4) })
            {
                var trace = await InternalTraceHostAccess.ReceiveTrace(control, Pair.EventTimeout);
                Check(trace is not null && trace.Equals(Term.Tuple(
                    Term.A(Trace.Message),
                    target,
                    Term.A(Trace.Call),
                    Term.Tuple(Term.A(Guard.ErlangModule), Term.A(name), Term.List(Term.I(63), Term.I(right)))
                )));
            }
            Check(await InternalTraceHostAccess.ReceiveTrace(control, TimeSpan.Zero) is null);
        }

        await MovingResults(actor);
    }

    private static async Task MovingResults(RuntimeNodeFoundationHostActor actor)
    {
        BigInteger b = BigInteger.One << ListSequenceNames.Magnitude;
        // 2^190 mod (2^84 + 3) = 9 * 2^22. Adding (b + 7)
        // leaves a small remainder. Adding b/2 instead produces two
        // boxed outputs. Also cover a padded prefix and input alias.
        foreach (var (left, right, words) in new (BigInteger, BigInteger, int)[]
        {
            ((BigInteger.One << 190) + b + 7, b + 3, 3),
            ((BigInteger.One << 190) + b / 2 + 7, b + 3, 6),
            (b + b / 4 + 13, b + 7, 5),
            (b, b + 3, 0)
        })
            foreach (var mode in new[] { Quotient, Remainder, LinesQ, LinesR, Separate })
            {
                int checkpoints = 0;
                int lines = 0;

                ValueTask Observe(ProcessContext context, string opcode)
                {
                    if (opcode == Line && checkpoints == 1)
                        lines++;
                    if (opcode == Pair.Operation)
                    {
                        var heap = Property(context, Roots.Heap);
                        int expected = checkpoints == 0 || mode == Separate ? words : 0;
                        Check((long)Property(heap, Bounds.Fragments) == expected);
                        Call(heap, Roots.Collect);
                        Check((long)Property(heap, Bounds.Fragments) == 0);
                        checkpoints++;
                    }

                    return ValueTask.CompletedTask;
                }

                var observed = await actor.InvokeAsync(async context =>
                {
                    Func<ProcessContext, string, ValueTask> callback = Observe;
                    using var scope = (IDisposable)BeamTestTypes.Resolve(Roots.ProbeType)
                        .GetMethod(Roots.ProbeEnter, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [callback])!;

                    return await Evaluate(
                        context,
                        new Integer(left),
                        new Integer(right),
                        mode
                    );
                });
                var quotient = new Integer(BigInteger.DivRem(left, right, out var rest));
                Check(words switch
                {
                    3 => rest == (9 << 22) + 4,
                    6 => rest == b / 2 + (9 << 22) + 7,
                    5 => rest == b / 4 + 6,
                    0 => rest == left,
                    _ => false
                });
                var remainder = new Integer(rest);
                Check(observed.Equals(RemainderFirst(mode) ? Term.Tuple(remainder, quotient) : Term.Tuple(quotient, remainder)));
                Check(checkpoints == 2);
                if (mode != Separate) Check(lines == (mode is LinesQ or LinesR ? 1 : 0));
            }
    }
}
