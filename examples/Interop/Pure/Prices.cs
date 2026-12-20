using Rows = System.Collections.Generic.List<(string, int, int)>;

public static partial class Prices
{
    public static partial List<int> Triple(Rows left, Rows right);

    public static partial List<(int, int)> Single(Rows left, Rows right);

    public static partial List<(int, int)> Composite(Rows left, Rows right);

    public static partial List<(int, int)> Separate(Rows left, Rows right);

    public static partial List<(int, int)> Conjunction(Rows left, Rows right);

    public static partial List<(int, int)> Residual(Rows left, Rows right);

    public static partial int Reverse(Rows left, Rows right);
}
