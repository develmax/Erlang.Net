const string checkOption = "--check";
const int requiredArguments = 5;
if (args.Length is not (requiredArguments or requiredArguments + 1)
    || args.Length > requiredArguments && args[^1] != checkOption)
{
    Console.Error.WriteLine(InventoryDiagnostics.Usage);

    return 2;
}

var inputs = await ReportInputs.Load(
    Path.GetFullPath(args[0]),
    Path.GetFullPath(args[1]),
    Path.GetFullPath(args[2]),
    Path.GetFullPath(args[3])
);
var inventory = new InventoryReport(inputs);
inventory.Write(Path.GetFullPath(args[4]), args.Length > requiredArguments);

return 0;
