using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.DataOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class DataOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Predicates, () => Run(VerifyPredicates));
        test(Wide, () => Run(VerifyWide));
        test(Narrow, () => Run(VerifyNarrow));
        test(Surrogates, () => Run(VerifySurrogates));
        test(Malformed, () => Run(VerifyTruncated));
        test(MissingConfig, () => Run(VerifyMissingConfig, false));
        test(Utf8, () => Run(VerifyUtf8));
        test(Legacy, () => Run(VerifyLatin));
        test(Delegation, () => Run(VerifyAliases));
        test(Nested, () => Run(VerifyNested));
        test(Deep, () => Run(VerifyDepth));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(bool configured = true)
    {
        var modules = new List<string> { M.Name_xmerl_ucs };
        if (configured)
            modules.Add(M.Name_logger_config);
        var options = modules.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = options.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        dependencies.Add(S.Logger);
        dependencies.ExceptWith(modules);
        foreach (string name in dependencies.Order(StringComparer.Ordinal))
            options.Add(RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(options),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test, bool configured = true)
    {
        await using var runtime = await Create(configured);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            M.Name_xmerl_ucs,
            function,
            arguments
        );

    private static Term Codes(params int[] values) => Cons.From(values.Select(value => I(value)));

    private static async Task<ErlangException> Fails(
        ProcessContext context,
        string function,
        Term argument,
        string kind,
        Term reason
    )
    {
        try
        {
            await Call(context, function, argument);
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == kind && error.Reason.Equals(reason));
            Require(error.StackTraceTerm is Cons);

            return error;
        }
    }

    private static async Task VerifyOwners()
    {
        Require(M.Data.Contains(M.Name_xmerl_ucs, StringComparer.Ordinal));
        var names = M.Required(M.Name_xmerl_ucs);
        int refused = 0;
        foreach (string missing in names)
        {
            try
            {
                RuntimeModuleSelection.Managed(M.Name_xmerl_ucs, names.Where(name => name != missing));
                throw new InvalidOperationException(Failure);
            }
            catch (ArgumentException)
            {
                refused++;
            }
        }
        Require(refused == Dependencies && Private.Length == Helpers);
        await using var runtime = await Create();
        var row = runtime.LibrarySelection.Modules.Single(entry => entry.Module == M.Name_xmerl_ucs);
        Require(row.Exports.Count == Exports && row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0);
        foreach (var (function, arity) in Private)
            Require(!runtime.Modules.HasExport(M.Name_xmerl_ucs, function, arity));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyPredicates(ProcessContext context)
    {
        Require((await Call(context, IsIso, I(OutsideUnicode))).Equals(A(True)));
        Require((await Call(context, IsUnicode, I(OutsideUnicode))).Equals(A(False)));
        Require((await Call(context, IsUnicode, I(FirstSurrogate))).Equals(A(False)));
        Require((await Call(context, IsBmp, I(GrinningFace))).Equals(A(False)));
        await Fails(
            context,
            LatinVisible,
            I(160),
            ErlangExceptionClasses.Error,
            A(ErlangErrorReasons.IfClause)
        );
    }

    private static async Task VerifyWide(ProcessContext context)
    {
        var encoded = await Call(context, ToUcs4Le, I(GrinningFace));
        Require(encoded.Equals(Codes(
            0,
            0xF6,
            1,
            0
        )));
        Require((await Call(context, FromUcs4Le, encoded)).Equals(Codes(GrinningFace)));
        await Fails(
            context,
            FromUcs4Be,
            new BitString([0x80, 0, 0, 0]),
            ErlangExceptionClasses.Exit,
            Tuple(A(BadCode), I(int.MinValue))
        );
    }

    private static async Task VerifyNarrow(ProcessContext context)
    {
        Require((await Call(context, ToUcs2Be, I(GrinningFace))).Equals(Codes(0xF6, 0)));
        var slice = new BitString([0, 32, 128], 17).SliceBits(1, 16);
        var decoded = await Call(
            context,
            FromUcs2Be,
            slice,
            A(Marker)
        );
        Require(decoded.Equals(new Cons(I(65), A(Marker))));
        await Fails(
            context,
            FromUcs2Le,
            new BitString([0, 0x80]),
            ErlangExceptionClasses.Exit,
            Tuple(A(BadCode), I(short.MinValue))
        );
    }

    private static async Task VerifyDepth(ProcessContext context)
    {
        byte[] data = new byte[Length * 2];
        for (int index = 0; index < Length; index++)
            data[2 * index + 1] = (byte)index;
        Term current = await Call(
            context,
            FromUcs2Be,
            new BitString(data),
            A(Marker)
        );
        for (int index = 0; index < Length; index++)
        {
            if (current is not Cons cell || !cell.Head.Equals(I((byte)index)))
                throw new InvalidOperationException(Failure);
            current = cell.Tail;
        }
        Require(current.Equals(A(Marker)));
    }
}
