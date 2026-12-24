using Erlang;

Console.WriteLine(Calculator.SumEvenSquares([1, 2, 3, 4, 5]));

internal static partial class Calculator
{
    [Erlang("lists:sum([X * X || X <- Numbers, X rem 2 =:= 0])")]
    public static partial int SumEvenSquares(IEnumerable<int> numbers);
}
