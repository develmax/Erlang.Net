public sealed class Order
{
    public required string Region { get; init; }
    public required bool Paid { get; init; }
    public required int Quantity { get; init; }
    public required long Price { get; init; }
}
