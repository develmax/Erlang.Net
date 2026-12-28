using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;
using static Erlang.Term;
using L = Erlang.Tests.IoTextNames;

namespace Erlang.Tests;

internal static partial class IoTextContract
{
    internal static async Task<byte[]> Comparators(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == L.ComparatorDigest);
        using var folder = image is null ? null : new BootFileSet();
        var selection = image is null ? ManagedSelection() : Originals(folder!, image);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image is null, StartLocalFileServer = image is not null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selection), options, default);
        Verify(vm, image is null);
        var expected = Cons.Items(ExternalTermFormat.Decode(fixture)).ToArray();
        Require(expected.Length == L.ComparatorRows);
        var actual = new List<Term>();
        var diagnostics = new List<string>();

        Task Capture() => OsContract.Exercise(
            vm,
            async caller =>
        {
            (string Module, string Function)[] methods =
            [
                (Library, L.Format), (Library, L.Fwrite), (Library, L.BuildText),
                (Formatter, L.Fwrite), (Formatter, L.Build)
            ];
            string[] outcomes =
            [
                Ok, L.Repeated, L.Hidden, ErlangExceptionClasses.Throw, ErlangExceptionClasses.Exit,
                ErlangExceptionClasses.Error, L.Undef, L.Limit, L.Alternate, L.LateFailure, L.Nested
            ];
            foreach (var (module, function) in methods)
                foreach (var control in new[] { L.OrderedPretty, L.OrderedWrite })
                    foreach (var kind in outcomes)
                        foreach (bool extended in new[] { false, true })
                        {
                            var row = await ObserveComparator(
                                caller,
                                module,
                                function,
                                control,
                                kind,
                                extended
                            );
                            var reference = expected[actual.Count];
                            if (!row.Equals(reference))
                                diagnostics.Add($"{module} {function} {control} {kind} {extended} {Brief(row)} {Brief(reference)}");
                            actual.Add(row);
                        }
        }
        );

        if (folder is null)
            await Capture();
        else
        {
            await BootFileServer.WithOwner(vm, folder, Capture);
            folder.Verify();
        }
        Verify(vm, image is null);
        if (diagnostics.Count > 0)
            throw new InvalidDataException($"{L.Failure} {diagnostics.Count}/{actual.Count}{Environment.NewLine}" +
                string.Join(Environment.NewLine, diagnostics.Take(L.MaxDiagnostics)));
        Require(actual.Count == expected.Length);
        var output = ExternalTermFormat.Encode(Cons.From(actual));
        Require(output.AsSpan().SequenceEqual(fixture));

        return output;
    }

    private static async ValueTask<Term> ObserveComparator(
        ProcessContext caller,
        string module,
        string function,
        string control,
        string kind,
        bool extended
    )
    {
        var visited = new List<Term>();
        var map = new MapTerm([new(I(1), A(L.FirstValue)), new(I(2), A(L.SecondValue))]);
        var comparator = new FunctionTerm(
            2,
            async (_, keys) =>
        {
            await Task.Yield();
            visited.Add(Term.Tuple(keys[0], keys[1]));
            if (kind is ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit or ErlangExceptionClasses.Error)
                throw new ErlangException(A(L.Compare), kind);
            if (kind is L.Undef or L.Limit)
                throw new ErlangException(A(kind));
            if (kind == L.LateFailure && visited.Count == 2)
                throw new ErlangException(A(L.Compare), ErlangExceptionClasses.Throw);
            if (kind == L.Nested)
                await CheckNested(caller, map);
            bool descending = kind != L.Alternate || visited.Count % 2 != 0;
            var left = ((Integer)keys[0]).Value;
            var right = ((Integer)keys[1]).Value;

            return A((descending ? left >= right : left <= right) ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False);
        }
        );
        Term value = kind switch
        {
            L.Repeated or L.Alternate or L.LateFailure => Term.Tuple(map, map),
            L.Hidden => Nil.Value,
            _ => map
        };
        Term[] args = [Term.String(control), Term.List(comparator, value)];
        var modules = caller.Runtime.Modules;
        if (function is L.BuildText or L.Build)
            args = [await modules.Call(
                caller,
                Library,
                L.ScanFormat,
                args
            )];
        if (extended)
            args = [.. args, Nil.Value];
        Term observed;
        try
        {
            observed = Term.Tuple(A(Ok), await modules.Call(
                caller,
                module,
                function,
                args
            ));
        }
        catch (ErlangException error)
        {
            observed = Term.Tuple(A(error.ExceptionClass), error.Reason);
            if (module == Library && error.StackTraceTerm is Cons
                { Head: TupleTerm { Items: [var entered, var name, var arguments, var info] } })
            {
                var line = Cons.Items(info).OfType<TupleTerm>().SingleOrDefault(p => p.Items[0] is Atom { Name: L.FirstFrameLine });
                observed = Term.Tuple(
                    A(error.ExceptionClass),
                    error.Reason,
                    entered,
                    name,
                    arguments is Integer ? arguments : I(Cons.Items(arguments).Count()),
                    line?.Items[1] ?? Nil.Value
                );
            }
        }

        return Term.Tuple(observed, Cons.From(visited));
    }

    private static async ValueTask CheckNested(ProcessContext caller, MapTerm map)
    {
        var inner = new FunctionTerm(2, (_, _) => throw new ErlangException(A(L.Undef)));
        try
        {
            await caller.Runtime.Modules.Call(
                caller,
                Formatter,
                L.Fwrite,
                Term.String(L.OrderedWrite),
                Term.List(inner, map)
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(L.Undef)))
        {
            return;
        }

        throw new InvalidDataException(L.Failure);
    }
}
