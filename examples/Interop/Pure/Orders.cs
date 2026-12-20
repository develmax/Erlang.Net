public static partial class Orders
{
    public static partial List<int> Safe(List<int> input);

    public static partial int Right(List<int> input, int seed);

    public static partial List<int> Rank(List<Order> input);

    public static partial List<int> Diagonal(List<(int, int)> input);

    public static partial long Balance(List<int> input, long seed);

    public static partial List<Order> Paid(List<Order> input);

    public static partial List<long> Amounts(List<Order> input, int minimum);

    public static partial List<long> Prices(List<Order> input);

    public static partial long Revenue(List<Order> input, int minimum, long seed);

    public static partial List<T> Identity<T>(List<T> input);

    public static partial List<T> Without<T>(List<T> input, T excluded);

    public static partial List<(int, int)> Pairs(List<(int, int)> input);
}
