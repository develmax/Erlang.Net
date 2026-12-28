using Erlang;
using static Erlang.Term;
using static XmlExportCheckNames;

internal static class XmlExportReplay
{
    // Only the compatibility fixture provides these two synthetic modules.
    // The actual exporter still resolves and invokes every callback by MFA.
    internal static void Register(ModuleRegistry registry)
    {
        registry.Register(
            Fixture,
            Inherit,
            0,
            (_, _) => ValueTask.FromResult<Term>(List(A(MarkupCheckNames.Xml)))
        );
        registry.Register(
            Cycle,
            Inherit,
            0,
            (_, _) => ValueTask.FromResult<Term>(List(A(Cycle)))
        );
        registry.Register(
            Fixture,
            Forward,
            TagArity,
            (_, _) => ValueTask.FromResult<Term>(Tuple(A(Alias), A(Carry)))
        );
        registry.Register(
            Fixture,
            Chain,
            TagArity,
            (_, _) => ValueTask.FromResult<Term>(Tuple(A(Alias), A(Rewrite)))
        );
        registry.Register(
            Fixture,
            Rewrite,
            TagArity,
            (_, _) => ValueTask.FromResult<Term>(Tuple(A(Redefine), List(Tuple(A(Leaf), List(String(Replacement))))))
        );
        registry.Register(
            Fixture,
            Carry,
            TagArity,
            (_, args) => ValueTask.FromResult<Term>(Tuple(
                A(Seen),
                args[0],
                args[1],
                args[2],
                args[3]
            ))
        );
        registry.Register(
            Fixture,
            Resolve,
            ReaderArity,
            (_, args) =>
            {
                if (args[0] is not Atom { Name: Entity })
                    throw new InvalidDataException(DirectCheckNames.Invalid);

                return ValueTask.FromResult<Term>(args[1] is Atom { Name: Known }
                    ? Tuple(A(Known), A(External), Tuple(A(Local), Tuple(A(Ndata), A(Raw))))
                    : A(Undefined));
            }
        );
    }

    internal static async Task Configure(ProcessContext context)
    {
        var table = A(RuleTable);
        var result = await context.Runtime.Modules.Call(
            context,
            ControlCheckNames.Ets,
            ControlCheckNames.New,
            [table, List(A(ControlCheckNames.Named))]
        );
        if (!result.Equals(table))
            throw new InvalidDataException(DirectCheckNames.Invalid);
    }

    internal static async ValueTask<Term> Validate(ProcessContext context, LinkedCase test)
    {
        if (test.Name != Validator || test.Probe.Module != Validator || test.Probe.Function != Validation
            || test.Probe.Arguments.Length != 2 || test.Fixture is not (Nil or Cons))
            throw new InvalidDataException(DirectCheckNames.Invalid);
        foreach (var item in Cons.Items(test.Fixture))
        {
            if (item is not TupleTerm { Items: [TupleTerm { Items: [Atom { Name: ElementRule }, Atom] }, _] })
                throw new InvalidDataException(DirectCheckNames.Invalid);
        }
        var table = A(RuleTable);
        var cleared = await context.Runtime.Modules.Call(
            context,
            ControlCheckNames.Ets,
            Clear,
            [table]
        );
        var inserted = await context.Runtime.Modules.Call(
            context,
            ControlCheckNames.Ets,
            ControlCheckNames.Insert,
            [table, test.Fixture]
        );
        if (cleared is not Atom { Name: ErlangBooleanAtoms.True } || inserted is not Atom { Name: ErlangBooleanAtoms.True })
            throw new InvalidDataException(DirectCheckNames.Invalid);

        if (test.Kind != EntityCase)
            return await test.Invoke(context);
        if (test.Probe.Arguments[0] is not TupleTerm { Items.Count: ScannerSize } scanner
            || scanner.Items[0] is not Atom { Name: Scanner } || !scanner.Items[RulesField - 1].Equals(table)
            || scanner.Items[ReaderField - 1] is not Atom { Name: Undefined })
            throw new InvalidDataException(DirectCheckNames.Invalid);

        var fields = scanner.Items.ToArray();
        var identity = new ExternalFunctionIdentity(A(Fixture), A(Resolve), ReaderArity);
        fields[ReaderField - 1] = context.Runtime.Functions.External(context.Runtime, identity);

        return await test.Invoke(context, [Tuple(fields), test.Probe.Arguments[1]]);
    }
}
