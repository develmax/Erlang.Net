namespace Erlang.Tests;

internal static class EtsCompiledChecks
{
    internal static async Task Basic()
    {
        await using var runtime = new ProcessRuntime(1);
        EtsCompiledAccess.Require(!runtime.Modules.HasExport(EtsCompiledTestNames.Module, EtsCompiledTestNames.Compile, 1));
        await EtsCompiledAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term first = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, EtsCompiledAccess.IdentitySpec);
            Term second = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, EtsCompiledAccess.IdentitySpec);
            EtsCompiledAccess.Require(first is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.CompiledMatchSpecification419 }
                && !first.Equals(second)
                && (await EtsCompiledAccess.Call(context, EtsCompiledTestNames.IsCompiled, first)).Equals(Term.A(EtsCompiledTestNames.True)));
            var identity = (ReferenceTerm)first;
            var plain = new ReferenceTerm(identity.Node, identity.Words, identity.Creation);
            var wrong = runtime.ReferenceResources.CreateBinary(new byte[] { 1 });
            foreach (Term invalid in new Term[] { plain, wrong, Term.I(1), Nil.Value, new BitString([1]) })
                EtsCompiledAccess.Require((await EtsCompiledAccess.Call(context, EtsCompiledTestNames.IsCompiled, invalid)).Equals(Term.A(EtsCompiledTestNames.False)));
            Term tail = Term.A(EtsCompiledTestNames.Tail);
            EtsCompiledAccess.Require(ReferenceEquals(await EtsCompiledAccess.Call(
                context,
                EtsCompiledTestNames.Run,
                Nil.Value,
                first,
                tail
            ), tail));
            Term reversed = await EtsCompiledAccess.Call(
                context,
                EtsCompiledTestNames.Run,
                Term.List(Term.I(1), Term.I(2)),
                first,
                tail
            );
            EtsCompiledAccess.Require(reversed.Equals(new Cons(Term.I(2), new Cons(Term.I(1), tail))));
            int before = runtime.ReferenceResources.LiveResources;
            bool failed = false;
            try
            {
                _ = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, Nil.Value);
            }
            catch (ErlangException error)
            {
                TupleTerm frame = EtsCompiledAccess.First(error);
                failed = frame.Items[1].Equals(Term.A(EtsCompiledTestNames.Compile)) && frame.Items[2].Equals(Term.List(Nil.Value));
            }
            EtsCompiledAccess.Require(failed && runtime.ReferenceResources.LiveResources == before);

            return true;
        });
        await using var rollback = new ProcessRuntime(1);
        bool refused = false;
        ErlangFunction previous = (_, _) => ValueTask.FromResult<Term>(Nil.Value);
        await rollback.InitializeModulesAsync(registry =>
        {
            registry.Register(
                EtsCompiledTestNames.Module,
                EtsCompiledTestNames.IsCompiled,
                1,
                previous
            );
            try
            {
                RuntimeBootstrapEtsCompiled419.Register(rollback, registry);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            EtsCompiledAccess.Require(refused
                && !registry.HasExport(EtsCompiledTestNames.Module, EtsCompiledTestNames.Compile, 1)
                && ReferenceEquals(EtsCompiledAccess.Body(rollback, EtsCompiledTestNames.IsCompiled, 1), previous));
        });
    }

    internal static async Task Canonical()
    {
        await using var runtime = new ProcessRuntime(1);
        await EtsCompiledAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term spec = Term.List(Term.Tuple(
            Term.A(EtsCompiledTestNames.Variable),
            Term.List(Term.Tuple(Term.A(EtsCompiledTestNames.IntegerPredicate), Term.A(EtsCompiledTestNames.Variable))),
            Term.List(Term.A(EtsCompiledTestNames.Whole))
        ));
        _ = runtime.Modules.DeleteModule(EtsCompiledTestNames.Runtime);
        runtime.Modules.Register(
            EtsCompiledTestNames.Runtime,
            EtsCompiledTestNames.IntegerPredicate,
            1,
            (_, _) => ValueTask.FromResult<Term>(Term.A(EtsCompiledTestNames.False))
        );
        await actor.InvokeAsync(async context =>
        {
            EtsCompiledAccess.Require((await runtime.Modules.Call(
                context,
                EtsCompiledTestNames.Runtime,
                EtsCompiledTestNames.IntegerPredicate,
                Term.I(1)
            ))
                .Equals(Term.A(EtsCompiledTestNames.False)));
            var old = MatchSpecCompiler.Compile(spec, MatchSpecDialect.Table).Program!;
            EtsCompiledAccess.Require(!old.Run(context, Term.I(1)).Matched);
            Term program = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, spec);
            Term actual = await EtsCompiledAccess.Call(
                context,
                EtsCompiledTestNames.Run,
                Term.List(Term.I(1), Term.A(EtsCompiledTestNames.Tail)),
                program,
                Nil.Value
            );
            EtsCompiledAccess.Require(actual.Equals(Term.List(Term.I(1))));

            return true;
        });
    }

    internal static async Task Trap()
    {
        await using var runtime = new ProcessRuntime(1);
        await EtsCompiledAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term program = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, EtsCompiledAccess.TupleSpec);
            Term tail = Term.A(EtsCompiledTestNames.Tail);
            foreach (int count in new[] { EtsCompiledTestNames.TrapRows, EtsCompiledTestNames.TrapRows + 1 })
            {
                Term input = tail;
                for (int index = 1; index <= count; index++) input = new Cons(Term.I(index), input);
                bool failed = false;
                try
                {
                    _ = await EtsCompiledAccess.Call(
                        context,
                        EtsCompiledTestNames.Run,
                        input,
                        program,
                        Nil.Value
                    );
                }
                catch (ErlangException error)
                {
                    TupleTerm frame = EtsCompiledAccess.First(error);
                    Term[] args = Cons.Items(frame.Items[2]).ToArray();
                    Term expected = count == EtsCompiledTestNames.TrapRows ? input : new Cons(Term.I(1), tail);
                    failed = frame.Items[1].Equals(Term.A(EtsCompiledTestNames.Run)) && args.Length == 3
                        && args[0].Equals(expected) && args[1].Equals(program) && args[2] is Nil;
                }
                EtsCompiledAccess.Require(failed);
            }

            return true;
        });
    }
}
