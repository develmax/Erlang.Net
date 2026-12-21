using Erlang;

namespace Erlang.Tests;

internal static class OwnedFunctionOriginalComparison
{
    internal static int Rows(
        Term expected,
        Term actual,
        object scope,
        int requiredRows,
        List<object> differences,
        ref int examined
    )
    {
        Term[] left = IoPrintableOriginalTerms.List(expected, out bool properLeft);
        Term[] right = IoPrintableOriginalTerms.List(actual, out bool properRight);
        if (!properLeft || !properRight || left.Length != requiredRows || right.Length != requiredRows)
            differences.Add(new
            {
                Scope = scope,
                ProperOriginal = properLeft,
                ProperActual = properRight,
                OriginalRows = left.Length,
                ActualRows = right.Length,
                OriginalComplete = OwnedFunctionOriginalTerms.Typed(expected),
                ActualComplete = OwnedFunctionOriginalTerms.Typed(actual)
            });
        int equal = 0;
        for (int index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            examined++;
            Term? originalRow = index < left.Length ? left[index] : null;
            Term? actualRow = index < right.Length ? right[index] : null;
            bool shape = originalRow is TupleTerm { Items.Count: 2 } && actualRow is TupleTerm { Items.Count: 2 };
            bool match = shape && originalRow!.Equals(actualRow);
            if (match)
                equal++;
            else
                differences.Add(new
                {
                    Scope = scope,
                    Index = index,
                    RowShapeValid = shape,
                    Original = originalRow is null ? null : OwnedFunctionOriginalTerms.Typed(originalRow),
                    Actual = actualRow is null ? null : OwnedFunctionOriginalTerms.Typed(actualRow),
                    CompleteRawFilesRetained = true,
                    ProjectedFields = false
                });
        }

        return equal;
    }

    internal static int Profiles(
        Term expected,
        Term actual,
        int requiredRows,
        List<object> differences,
        ref int examined
    )
    {
        Term[] left = IoPrintableOriginalTerms.List(expected, out bool properLeft);
        Term[] right = IoPrintableOriginalTerms.List(actual, out bool properRight);
        if (!properLeft || !properRight || left.Length != OwnedFunctionOriginalNames.ProfileCount || right.Length != OwnedFunctionOriginalNames.ProfileCount)
            differences.Add(new
            {
                Scope = OwnedFunctionOriginalNames.StacksScope,
                ProperOriginal = properLeft,
                ProperActual = properRight,
                OriginalProfiles = left.Length,
                ActualProfiles = right.Length
            });
        int equal = 0;
        for (int index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            Term? originalProfile = index < left.Length ? left[index] : null;
            Term? actualProfile = index < right.Length ? right[index] : null;
            if (originalProfile is not TupleTerm { Items.Count: 2 } original || actualProfile is not TupleTerm { Items.Count: 2 } observed)
            {
                differences.Add(new
                {
                    ProfileIndex = index,
                    ProfileShapeValid = false,
                    Original = originalProfile is null ? null : OwnedFunctionOriginalTerms.Typed(originalProfile),
                    Actual = actualProfile is null ? null : OwnedFunctionOriginalTerms.Typed(actualProfile)
                });
                continue;
            }
            if (!original.Items[0].Equals(observed.Items[0]))
                differences.Add(new
                {
                    ProfileIndex = index,
                    HeaderEqual = false,
                    Original = OwnedFunctionOriginalTerms.Typed(originalProfile),
                    Actual = OwnedFunctionOriginalTerms.Typed(actualProfile)
                });
            equal += Rows(
                original.Items[1],
                observed.Items[1],
                new
                {
                    ProfileIndex = index,
                    Requested = OwnedFunctionOriginalTerms.Typed(original.Items[0])
                },
                requiredRows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
