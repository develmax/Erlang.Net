namespace Erlang;

internal interface ITermMapOrderingLayout : ITermMapComparisonLayout
{
    int CompareHashKeys(Term left, Term right);

    NativeMapEqualityPlan? ReadExactEqualityPlan(MapTerm left, MapTerm right);
}
