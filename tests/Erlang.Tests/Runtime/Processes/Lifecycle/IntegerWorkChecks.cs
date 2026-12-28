using System.Numerics;
using System.Security.Cryptography;
using static Erlang.Tests.IntegerWorkNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using BindingFlags = System.Reflection.BindingFlags;
using Division = Erlang.Tests.IntegerDivisionPairNames;
using Roots = Erlang.Tests.BeamOwnedRootsNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Pair = Erlang.Tests.IntegerPairNames;
using Trace = Erlang.Tests.InternalTraceHostNames;

namespace Erlang.Tests;

internal static class IntegerWorkChecks
{
    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(string module)
    {
        _ = IntegerArithmeticChecks.Resource(module == Module
            ? (Source, SourceDigest) : (EdgeSource, EdgeSourceDigest));
        var image = IntegerArithmeticChecks.Resource(module == Module
            ? (Image, ImageDigest) : (EdgeImage, EdgeImageDigest));
        var selected = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.BeamWithRegistryImports(module, image, [Guard.ErlangModule])
        ]);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(selected, options, CancellationToken.None);
    }

    internal static Task Operators((string Profile, string Digest) sample) => Compare(Module, [sample]);

    internal static Task Guards() => Compare(Edges, EdgeProfiles);

    private static async Task Compare(string module, (string Profile, string Digest)[] cases)
    {
        await using var runtime = await Create(module);
        var providers = runtime.LibrarySelection.Modules;
        Check(providers.Count == 2 && providers.Any(item => item.Module == Guard.ErlangModule &&
            item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 is null)
            && providers.Any(item => item.Module == module && item.Backend == RuntimeModuleBackend.Beam
                && StringComparer.OrdinalIgnoreCase.Equals(item.InputSha256, module == Module ? ImageDigest : EdgeImageDigest)));

        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var (profile, expected) in cases)
        {
            var observed = await actor.InvokeAsync(async context =>
            {
                Term value = await runtime.Modules.Call(
                    context,
                    module,
                    ListSequenceNames.Run,
                    Term.A(profile)
                );

                return Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(value)));
            });
            if (observed != expected)
                throw new InvalidOperationException($"{Failure} {module} {profile} {observed}");
        }
    }

    private static ValueTask<Term> Evaluate(
        ProcessContext context,
        Term value,
        Term count,
        string direction
    ) => context.Runtime.Modules.Call(
        context,
        Edges,
        Shift,
        value,
        count,
        Term.A(direction)
    );

    internal static async Task Observed()
    {
        await using var runtime = await Create(Edges);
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
        foreach (var operation in new[] { Bsl, Bsr })
            Check((await FromControl(Trace.Pattern, Mfa(operation), enabled)).Equals(Term.I(1)));

        foreach (var direction in new[] { Left, Right })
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
                var number = BigInteger.One << HighBit;
                var observed = await Evaluate(
                    context,
                    new Integer(number),
                    Term.I(65),
                    direction
                );
                Check(observed.Equals(new Integer(direction == Left ? number << 65 : number >> 65)));

                var call = Term.Tuple(Term.A(Edges), Term.A(Shift), Term.I(3));
                var info = Mfa(Guard.ProcessInfo);
                var history = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(history.Items[1].Equals(Term.List(call, info)));
                Check((await Invoke(Bsl, Term.I(7), Term.I(9))).Equals(Term.I(3584)));
                Check((await Invoke(Bsr, Term.I(3584), Term.I(4))).Equals(Term.I(224)));
                var after = (TupleTerm)await Invoke(Guard.ProcessInfo, target, item);
                Check(after.Items[1].Equals(Term.List(
                    call,
                    info,
                    Mfa(Bsl),
                    Mfa(Bsr),
                    info
                )));
                Check((await Invoke(Guard.ProcessFlag, flag, Term.I(0))).Equals(Term.I(Pair.Slots)));

                return true;
            });

            foreach (var (name, left, right) in new[] { (Bsl, 7, 9), (Bsr, 3584, 4) })
            {
                var trace = await InternalTraceHostAccess.ReceiveTrace(control, Pair.EventTimeout);
                Check(trace is not null && trace.Equals(Term.Tuple(
                    Term.A(Trace.Message),
                    target,
                    Term.A(Trace.Call),
                    Term.Tuple(Term.A(Guard.ErlangModule), Term.A(name), Term.List(Term.I(left), Term.I(right)))
                )));
            }
            Check(await InternalTraceHostAccess.ReceiveTrace(control, TimeSpan.Zero) is null);
        }
        await Overrides();
        await Strict();
        await MovingSignedResults();
    }

    private static async Task Strict()
    {
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = true,
            DirtyCpuSchedulerCount = 1,
            DirtyIoSchedulerCount = 1
        };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Guard.ErlangModule)]),
            options,
            CancellationToken.None
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Expect(
                string operation,
                long charge,
                BigInteger expected,
                params Term[] args
            )
            {
                long before = (long)Property(context, Counter)!;
                var answer = await runtime.Modules.Call(
                    context,
                    Guard.ErlangModule,
                    operation,
                    args
                );
                long used = (long)Property(context, Counter)! - before;

                if (charge != used || !answer.Equals(new Integer(expected)))
                    throw new InvalidOperationException($"{Failure} {operation} {charge} {used}");
            }

            // The negative power needs sixteen magnitude words. The signed
            // bit length of the same number excludes the leading bit.
            BigInteger a = -(BigInteger.One << Power);
            BigInteger b = (BigInteger.One << FactorBit) - 3;
            var left = new Integer(a);
            var right = new Integer(b);
            await Expect(
                ErlangOperators.Minus,
                2,
                -a,
                left
            );
            await Expect(
                ErlangOperators.BitwiseNot,
                2,
                ~a,
                left
            );
            await Expect(
                ErlangOperators.Plus,
                2,
                a + b,
                left,
                right
            );
            await Expect(
                ErlangOperators.Minus,
                2,
                a - b,
                left,
                right
            );
            await Expect(
                ErlangOperators.Multiply,
                8,
                a * b,
                left,
                right
            );
            await Expect(
                ErlangOperators.IntegerDivide,
                5,
                a / b,
                left,
                right
            );
            await Expect(
                ErlangOperators.Remainder,
                5,
                a % b,
                left,
                right
            );
            await Expect(
                ErlangOperators.Remainder,
                0,
                b,
                right,
                left
            );
            await Expect(
                ErlangOperators.Multiply,
                0,
                a,
                Term.I(1),
                left
            );
            await Expect(
                ErlangOperators.Multiply,
                0,
                0,
                left,
                Term.I(0)
            );
            await Expect(
                Bsl,
                1,
                -(BigInteger.One << SignBits),
                Term.I(-1),
                Term.I(SignBits)
            );
            await Expect(
                Bsr,
                2,
                a >> 65,
                left,
                Term.I(65)
            );

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task MovingSignedResults()
    {
        await using var runtime = await IntegerArithmeticChecks.Create(
            Division.Module,
            (Division.Source, Division.SourceDigest),
            (Division.Image, Division.ImageDigest)
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        BigInteger power = BigInteger.One << Power;
        BigInteger factor = (BigInteger.One << FactorBit) - 3;
        foreach (var dividend in new[] { -power, -power - 1, 1 - power, -factor })
            foreach (var divisor in new[] { factor, -factor, power + 1 })
                foreach (var mode in new[] { Division.Quotient, Division.Remainder, Division.Separate })
                {
                    int moved = 0;

                    ValueTask Observe(ProcessContext context, string opcode)
                    {
                        if (opcode == Pair.Operation)
                        {
                            Call(Property(context, Roots.Heap), Roots.Collect);
                            moved++;
                        }

                        return ValueTask.CompletedTask;
                    }

                    var answer = await actor.InvokeAsync(async context =>
                    {
                        Func<ProcessContext, string, ValueTask> callback = Observe;
                        using var scope = (IDisposable)BeamTestTypes.Resolve(Roots.ProbeType)
                            .GetMethod(Roots.ProbeEnter, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [callback])!;

                        return await runtime.Modules.Call(
                            context,
                            Division.Module,
                            Pair.Combine,
                            new Integer(dividend),
                            new Integer(divisor),
                            Term.A(mode)
                        );
                    });
                    var q = new Integer(BigInteger.DivRem(dividend, divisor, out var rest));
                    var r = new Integer(rest);
                    Check(moved == 2 && answer.Equals(mode == Division.Remainder ? Term.Tuple(r, q) : Term.Tuple(q, r)));
                }
    }

    private static async Task Overrides()
    {
        await using var runtime = await Create(Edges);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var calls = new List<string>();
        runtime.Modules.Apply(registry =>
        {
            registry.DeleteModule(Guard.ErlangModule);
            foreach (var operation in new[] { Bsl, Bsr })
                registry.Register(
                    Guard.ErlangModule,
                    operation,
                    2,
                    (_, arguments) =>
                    {
                        Check(arguments.All(item => item is Integer && Property(item, ListSequenceNames.OwnedInteger) is null));
                        calls.Add(operation);

                        return ValueTask.FromResult<Term>(Term.A(operation));
                    }
                );
        });

        await actor.InvokeAsync(async context =>
        {
            foreach (var (direction, operation) in new[] { (Left, Bsl), (Right, Bsr) })
            {
                long Work() => (long)Property(context, Counter)!;
                long before = Work();
                Check((await Evaluate(
                    context,
                    Term.I(1),
                    Term.I(1),
                    direction
                )).Equals(Term.A(operation)));
                long small = Work() - before;
                before = Work();
                Check((await Evaluate(
                    context,
                    new Integer(BigInteger.One << HighBit),
                    Term.I(1),
                    direction
                )).Equals(Term.A(operation)));
                Check(Work() - before == small);
            }

            return true;
        });
        Check(calls.SequenceEqual([Bsl, Bsl, Bsr, Bsr]));
    }
}
