if (args is ["equality"])
    return Query.Run([-2, 2, 0, -2]).SequenceEqual([6, 6]) ? 0 : 3;

OrderChecks.Verify();
InvoiceChecks.Verify();
if (args is ["invoices", var invoiceSeed])
{
    InvoiceChecks.Compare(int.Parse(invoiceSeed), 1024);
    InvoiceChecks.Compare(int.Parse(invoiceSeed), 32768);
    InvoiceChecks.Compare(int.Parse(invoiceSeed), 32768, 123);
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
