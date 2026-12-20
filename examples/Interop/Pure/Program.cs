if (args is ["equality"])
    return Query.Run([-2, 2, 0, -2]).SequenceEqual([6, 6]) ? 0 : 3;

OrderChecks.Verify();
InvoiceChecks.Verify();
KeyCases.Verify();
PriceChecks.Verify();
if (args is ["calibrate" or "validate"])
    PriceChecks.Compare(args[0] == "validate");
if (args is ["invoices" or "joins", var invoiceSeed])
{
    var extended = args[0] == "joins";
    InvoiceChecks.Compare(int.Parse(invoiceSeed), 1024, extended: extended);
    InvoiceChecks.Compare(int.Parse(invoiceSeed), 32768, extended: extended);
    InvoiceChecks.Compare(
        int.Parse(invoiceSeed),
        32768,
        123,
        extended
    );
}
if (args is ["bench", var seed])
{
    OrderChecks.Compare(int.Parse(seed), 1024);
    OrderChecks.Compare(int.Parse(seed), 32768);
}

List<int> input = [-1, 3, 0, 2, 3];
var actual = Query.Run(input);
if (!actual.SequenceEqual([6, 4, 6]) || Query.Run([]).Count != 0)
    return 1;

try
{
    Query.Run([int.MaxValue]);

    return 2;
}
catch (OverflowException)
{
    Console.WriteLine(string.Join(", ", actual));

    return 0;
}
