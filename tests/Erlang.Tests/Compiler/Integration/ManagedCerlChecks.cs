using static Erlang.CerlNames;
using static Erlang.Tests.ManagedCerlTestNames;

namespace Erlang.Tests;

internal static class ManagedCerlChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Owners);
        test(Nodes, LiteralAndTree);
        test(Patterns, MapAndPattern);
        test(Spelling, Quoting);
        test(Errors, FailureFrames);
        test(Concurrent, SharedInputs);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Module, Dependencies),
            RuntimeModuleSelection.Managed(ErlangModuleNames.Module),
            RuntimeModuleSelection.Managed(ListModuleNames.Module)
        ]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static ValueTask<Term> Call(ProcessContext context, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Module,
            name,
            args
        );

    private static async Task Owners()
    {
        await using var original = new ProcessRuntime();
        Require(!original.Modules.IsModuleLoaded(Module));
        try
        {
            RuntimeModuleSelection.Managed(Module);

            throw new InvalidOperationException(Failure);
        }
        catch (ArgumentException error)
        {
            Require(error.Message.Contains(LibrarySelectionNames.Dependency, StringComparison.Ordinal));
        }
        await using var runtime = await Create();
        var target = runtime.LibrarySelection.Modules.Single(row => row.Module == Module);
        Require(target.ManagedAssemblies.Count > 0 && target.Exports.Count == Exports);
        Require(runtime.LibrarySelection.Modules.All(row => row.Backend == RuntimeModuleBackend.Managed));
        foreach (var export in target.Exports)
        {
            Require(runtime.Modules.HasExport(Module, export.Name, export.Arity));
            Require(runtime.Modules.SourceOwner(Module, export.Name, export.Arity) is not PreparedBeamImage);
        }

        runtime.AssertManagedOnly();
    }


    private static async Task LiteralAndTree()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term annotations = Term.List(Term.A(CompilerGenerated));
            Term value = Term.Tuple(new Cons(Term.I(1), Term.A(Tail)), new FloatTerm(-0.0));
            Term literal = await Call(
                context,
                AnnAbstract,
                annotations,
                value
            );
            Term raw = await Call(context, UnfoldLiteral, literal);
            Require((await Call(context, NodeType, raw)).Equals(Term.A(TupleType)));
            Require((await Call(context, GetAnn, raw)).Equals(annotations));
            var elements = Cons.Items(await Call(context, TupleEs, raw)).ToArray();
            Require(elements.Length == 2);
            Require((await Call(context, NodeType, elements[0])).Equals(Term.A(Pair)));
            Require((await Call(context, GetAnn, elements[0])) is Nil);
            Require((await Call(context, FoldLiteral, raw)).Equals(literal));

            Term variable = await Call(context, CVar, Term.I(1));
            Term binding = await Call(
                context,
                CLet,
                Term.List(variable),
                literal,
                variable
            );
            Term body = await Call(
                context,
                AnnCFun,
                annotations,
                Term.List(variable),
                binding
            );
            Term groups = await Call(context, Subtrees, body);
            Require(groups.Equals(Term.List(Term.List(variable), Term.List(binding))));
            Require((await Call(
                context,
                UpdateTree,
                body,
                groups
            )).Equals(body));

            Term special = await Call(
                context,
                AnnCVar,
                Term.List(Term.A(MetaMarker), Term.I(2), Term.A(MetaMarker)),
                Term.I(3)
            );
            Term quoted = await Call(context, Meta, special);
            Require((await Call(context, GetAnn, quoted)).Equals(Term.List(Term.I(2), Term.A(MetaMarker))));
            Require((await Call(context, GetAnn, special)).Equals(Term.List(Term.A(MetaMarker), Term.I(2), Term.A(MetaMarker))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task MapAndPattern()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term key = await Call(context, CInt, Term.I(1));
            Term floatKey = await Call(context, CFloat, new FloatTerm(1.0));
            Term assoc = await Call(
                context,
                CMapPair,
                key,
                floatKey
            );
            Term missing = await Call(
                context,
                CMapPairExact,
                floatKey,
                key
            );
            Term entries = Term.List(assoc, missing);
            Term skeleton = await Call(context, CMap, entries);
            Require((await Call(context, NodeType, skeleton)).Equals(Term.A(Map)));
            Require((await Call(context, MapEs, skeleton)).Equals(entries));

            Term putFloat = await Call(
                context,
                CMapPair,
                floatKey,
                floatKey
            );
            Term literal = await Call(context, CMap, Term.List(assoc, putFloat, missing));
            var value = (MapTerm)await Call(context, Concrete, literal);
            Require(value.Entries.Count == 2);
            Require(value.Get(Term.I(1)).Equals(new FloatTerm(1.0)));
            Require(value.Get(new FloatTerm(1.0)).Equals(Term.I(1)));

            Term k = await Call(context, CVar, Term.I(9));
            Term v = await Call(context, CVar, Term.I(8));
            Term pattern = await Call(context, CMapPattern, Term.List(await Call(
                context,
                CMapPairExact,
                k,
                v
            )));
            Require((await Call(context, PatVars, pattern)).Equals(Term.List(v)));
            Term alias = await Call(
                context,
                CAlias,
                k,
                pattern
            );
            Require((await Call(context, PatListVars, Term.List(v, alias))).Equals(Term.List(v, k, v)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Quoting()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term atom = await Call(context, CAtom, Term.String(AtomText));
            Require((await Call(context, AtomLit, atom)).Equals(Term.String(EscapedAtom)));
            Term text = await Call(context, CString, Term.String(SourceText));
            Require((await Call(context, StringLit, text)).Equals(Term.String(EscapedText)));
            Term space = await Call(context, CChar, Term.I(' '));
            Require((await Call(context, CharLit, space)).Equals(Term.String(EscapedSpace)));
            Term unicode = await Call(context, CChar, Term.I(UnicodeRune));
            Require((await Call(context, IsCChar, unicode)).Equals(Term.A(ErlangBooleanAtoms.False)));
            Require((await Call(context, CharLit, unicode)).Equals(Term.List(Term.I('$'), Term.I(UnicodeRune))));
            Term bits = await Call(
                context,
                CBitstr,
                space,
                await Call(context, CAtom, Term.A(BinaryType)),
                text
            );
            Require((await Call(context, BitstrBitsize, bits)).Equals(Term.A(AllSize)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static Term Frame(string function, Term arity, int line)
        => Term.Tuple(
            Term.A(Module),
            Term.A(function),
            arity,
            Term.List(Term.Tuple(Term.A(FileKey), Term.String(Source)), Term.Tuple(Term.A(LineKey), Term.I(line)))
        );

    private static async Task FailureFrames()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term invalid = Term.A(Invalid);
            Term inner = await Call(context, CValues, Term.List(invalid));
            Term outer = await Call(context, CTupleSkel, Term.List(inner));
            try
            {
                await Call(context, Meta, outer);

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(ErlangErrorReasons.FunctionClause)));
                Term listFrame = Frame(Meta1, Term.I(2), 4217);
                var frames = Cons.Items(error.StackTraceTerm).Take(4).ToArray();
                Require(frames.SequenceEqual([Frame(NodeType, Term.List(invalid), 262), Frame(Meta, Term.I(1), 4082), listFrame, listFrame]));
            }
            try
            {
                await Call(context, CaseArity, invalid);

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.Tuple(Term.A(InvalidRecord), invalid)));
                Require(Cons.Items(error.StackTraceTerm).First().Equals(Frame(CaseArity, Term.I(1), 2796)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task SharedInputs()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term source = Cons.From(Enumerable.Range(1, ListSize).Select(i => Term.I(i)));
        Term literal = await owner.InvokeAsync(async context => await Call(context, Abstract, source));
        var answers = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async i =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                Term list = await Call(context, UnfoldLiteral, literal);
                Require((await Call(context, ListLength, list)).Equals(Term.I(ListSize)));
                Term updated = await Call(
                    context,
                    SetAnn,
                    list,
                    Term.List(Term.I(i))
                );
                Term result = await Call(context, FoldLiteral, updated);
                Require((await Call(context, GetAnn, result)).Equals(Term.List(Term.I(i))));

                return await Call(context, Concrete, result);
            });
        }));
        Require(answers.All(value => value.Equals(source)));
        Require((await owner.InvokeAsync(async context => await Call(context, GetAnn, literal))) is Nil);
        runtime.AssertManagedOnly();
    }
}
