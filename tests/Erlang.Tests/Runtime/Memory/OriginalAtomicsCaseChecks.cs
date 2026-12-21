namespace Erlang.Tests;

// Synthetic coverage-predicate controls only; no expected runtime values or
// original golden is manufactured here.
internal static class OriginalAtomicsCaseChecks
{
    internal static Task HiddenFailureAndMissingCoverage()
    {
        Term success = Build(false, false, false);
        Require(OriginalAtomicsCases.HasSuccessfulCases(success));
        Require(!OriginalAtomicsCases.HasSuccessfulCases(Build(true, false, false)));
        Require(!OriginalAtomicsCases.HasSuccessfulCases(Build(false, true, false)));
        Require(!OriginalAtomicsCases.HasSuccessfulCases(Build(false, false, true)));

        return Task.CompletedTask;
    }

    private static Term Build(bool failedExercise, bool missingStack, bool duplicateCounter)
    {
        Term returned = Term.Tuple(Term.A(OriginalAtomicsCaseNames.Returned), Nil.Value);
        Term raised = Term.Tuple(
            Term.A(OriginalAtomicsCaseNames.Raised),
            Term.A(ErlangExceptionClasses.Error),
            Term.A(ErlangErrorReasons.BadArgument),
            Term.List(Term.A(OriginalAtomicsCaseNames.SyntheticStack))
        );

        Term Errors(string[] names) => Cons.From(names.Select((name, index) => Term.Tuple(
            Term.A(name),
            missingStack && index == 0 ? Term.Tuple(
                Term.A(OriginalAtomicsCaseNames.Raised),
                Term.A(ErlangExceptionClasses.Error),
                Term.A(ErlangErrorReasons.BadArgument),
                Nil.Value
            ) : raised
        )));
        var rows = from count in OriginalAtomicsCaseNames.ValidLengths
                   from signed in new[] { ErlangBooleanAtoms.True, ErlangBooleanAtoms.False }
                   select Term.Tuple(
                       Term.I(count),
                       Term.A(signed),
                       failedExercise && count == OriginalAtomicsCaseNames.FailedFixtureLength && signed == ErlangBooleanAtoms.True ? raised : returned
                   );
        Term fields = Term.List(
            Term.Tuple(Term.A(OriginalAtomicsCaseNames.WordSize), Term.I(OriginalAtomicsCaseNames.FixtureWordBytes)),
            Term.Tuple(Term.A(OriginalAtomicsCaseNames.AtomicsAllSeven), Cons.From(rows)),
            Term.Tuple(
                Term.A(OriginalAtomicsCaseNames.ConstructorErrors),
                Errors([OriginalAtomicsCaseNames.Zero, OriginalAtomicsCaseNames.Negative, OriginalAtomicsCaseNames.WrongSize, OriginalAtomicsCaseNames.WrongOptions, OriginalAtomicsCaseNames.ImproperOptions, OriginalAtomicsCaseNames.WrongSigned, OriginalAtomicsCaseNames.UnknownOption])
            ),
            Term.Tuple(
                Term.A(OriginalAtomicsCaseNames.NativeErrors),
                Errors([OriginalAtomicsCaseNames.GetIndexZero, OriginalAtomicsCaseNames.PutIndexPastEnd, OriginalAtomicsCaseNames.AddWrongIncrement, OriginalAtomicsCaseNames.AddGetWrongIndex, OriginalAtomicsCaseNames.ExchangeWrongValue, OriginalAtomicsCaseNames.CompareWrongValue, OriginalAtomicsCaseNames.InfoWrongReference])
            ),
            Term.Tuple(
                Term.A(OriginalAtomicsCaseNames.CountersDefaultAndAtomics),
                Term.List(
                    Term.Tuple(Nil.Value, returned),
                    Term.Tuple(duplicateCounter ? Nil.Value : Term.List(Term.A(OriginalAtomicsCaseNames.AtomicsOption)), returned)
                )
            )
        );

        return Term.Tuple(Term.Tuple(Term.A(OriginalAtomicsCaseNames.Returned), fields), Term.A(OriginalAtomicsCaseNames.Normal));
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(OriginalAtomicsChildNames.Failure);
    }
}
