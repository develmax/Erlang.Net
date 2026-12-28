namespace Erlang;

internal static class MapNativeBridge
{
    private static bool HasComparisonFlags => NativeBuiltinCatalog.Contains(
        ErtsInternalContract.Module,
        ErtsInternalFunctions.CmpTerm,
        4
    );

    internal static void Register(ModuleRegistry registry)
    {
        static ValueTask<Term> Compare(ProcessContext _, IReadOnlyList<Term> arguments)
            => ValueTask.FromResult<Term>(Term.I(Math.Sign(TermOrder.Compare(arguments[0], arguments[1], true))));

        if (HasComparisonFlags)
            registry.RegisterIntrinsic(
                MapNativeBridgeNames.Module,
                MapNativeBridgeNames.Compare,
                2,
                Compare
            );
        else
            registry.Register(
                MapNativeBridgeNames.Module,
                MapNativeBridgeNames.Compare,
                2,
                Compare
            );
        if (HasComparisonFlags)
        {
            registry.Register(
                MapNativeBridgeNames.Module,
                MapNativeBridgeNames.Compare,
                4,
                (_, arguments) => ValueTask.FromResult<Term>(Term.I(TermOrder.CompareInternal(
                    arguments[0],
                    arguments[1],
                    ComparisonFlag(arguments[2]),
                    ComparisonFlag(arguments[3])
                )))
            );
        }

        registry.RegisterReviewedManagedLibrary789(
            MapNativeBridgeNames.Module,
            MapNativeBridgeNames.Next,
            3,
            (context, arguments) => ValueTask.FromResult(Next(context, arguments))
        );
        registry.RegisterIntrinsic(
            MapNativeBridgeNames.Module,
            MapNativeBridgeNames.ComprehensionIterator,
            1,
            (context, arguments) => ValueTask.FromResult(ComprehensionIterator(context, arguments[0]))
        );
        registry.RegisterIntrinsic(
            MapNativeBridgeNames.Module,
            MapNativeBridgeNames.ComprehensionRefill,
            1,
            (context, arguments) => ValueTask.FromResult(arguments[0] is Cons cursor
                ? Next(context, [cursor.Head, cursor.Tail, Term.A(MapNativeBridgeNames.Iterator)])
                : throw new ErlangException(ErlangErrorReasons.FunctionClause))
        );
    }

    private static bool ComparisonFlag(Term value) => value switch
    {
        Atom { Name: ErlangBooleanAtoms.True } => true,
        Atom { Name: ErlangBooleanAtoms.False } => false,
        _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
    };

    // OTP 29.2 wraps the four-argument BIF. A strict maps image still imports /2.
    internal static bool IsComparisonWrapper(string module, string function, int arity)
        => module == MapNativeBridgeNames.Module && function == MapNativeBridgeNames.Compare
            && arity == 2 && HasComparisonFlags;

    internal static bool IsCompilerHelper(string module, string function, int arity)
        => module == MapNativeBridgeNames.Module && arity == 1
            && function is MapNativeBridgeNames.ComprehensionIterator or MapNativeBridgeNames.ComprehensionRefill;

    private static Term ComprehensionIterator(ProcessContext context, Term source)
    {
        if (source is MapTerm map)
            return Next(context, [Term.I(0), map, Term.A(MapNativeBridgeNames.Iterator)]);
        Term remaining = source;
        while (remaining is TupleTerm { Items.Count: MapIteratorLayout.TupleArity } entry)
            remaining = entry.Items[MapIteratorLayout.ContinuationIndex];
        if (remaining is Atom { Name: MapIteratorAtoms.None })
            return source;
        if (remaining is not Cons cursor)
            return Nil.Value;
        try
        {
            Term next = Next(context, [cursor.Head, cursor.Tail, Term.A(MapNativeBridgeNames.Iterator)]);

            return ReferenceEquals(source, remaining) ? next : source;
        }
        catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            return Nil.Value;
        }
    }

    private static Term Next(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (arguments[1] is not MapTerm map)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        Term path = arguments[0];
        if (arguments[2] is Atom { Name: MapNativeBridgeNames.Iterator })
        {
            if (path is not (Integer or Nil or Cons))
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            if (path is Integer integer && map.Entries.Count > MapIteratorLayout.FlatMapMaximumEntries)
            {
                using var index = context.Runtime.AcquireHamtIndex429(map);

                return HamtIteratorCursor.Read(
                    map,
                    integer.Value,
                    null!,
                    index.Index.Root
                );
            }

            return MapIteration.Next(new Cons(path, map), context.Runtime);
        }
        if (path is not Integer offset || arguments[2] is not (Nil or Cons))
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        using var identities = context.Runtime.MapHashIdentityProvider(OtpMapHashLayoutProtocol.Append);
        using var owned = map.Entries.Count > MapIteratorLayout.FlatMapMaximumEntries
            ? context.Runtime.AcquireHamtIndex429(map) : null;

        return HamtCursorView.ReadIntegerListCursor(
            map,
            offset.Value,
            arguments[2],
            identities.Hash,
            ownedRoot429: owned?.Index.Root,
            runtime505: context.Runtime
        );
    }
}
