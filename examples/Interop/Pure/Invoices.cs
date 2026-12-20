public static partial class Invoices
{
    public static partial (int, int) Swap(int n, int x, int y);

    public static partial bool Even(int n);

    private static partial bool Odd(int n);

    public static partial List<int> DoubleAll(List<int> input);

    public static partial List<int> Doubled(List<int> input);

    private static partial int Twice(int value);

    public static partial List<InvoiceLine> Lines(List<Order> orders, List<(string, int)> rates);

    public static partial long Total(List<InvoiceLine> lines);

    public static partial long Factorial(int n);

    public static partial List<(int, int, int)> Cartesian(List<int> xs, List<int> ys, List<int> zs);

    public static partial List<int> Flatten(List<List<int>> groups);

    private static partial InvoiceLine Line(
        string region,
        int quantity,
        long price,
        int rate
    );

    private static partial long Amount(int quantity, long price);

    private static partial long Sum(List<InvoiceLine> lines, long accumulator);
}
