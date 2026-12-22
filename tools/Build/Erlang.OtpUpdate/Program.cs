using System.Text.RegularExpressions;

try
{
    if (args.Length > 0 && args[0] is not ("analyze" or "stage"))
    {
        return OtpUpdate.Automate(args);
    }

    if (args.Length < 4 || args[0] is not ("analyze" or "stage") ||
        !Regex.IsMatch(args[1], @"\A[0-9]+(?:\.[0-9]+){1,4}\z") ||
        (args[0] == "analyze" ? args.Length != 4 : args.Length is not (4 or 6)))
    {
        Console.Error.WriteLine(UpdateMessages.Usage);

        return 2;
    }

    var update = new OtpUpdate(args[1], args[2], args[3]);
    update.Analyze();
    if (args[0] == "stage")
    {
        await update.Stage(args.Length == 6 ? args[4] : null, args.Length == 6 ? args[5] : null);
    }

    update.Finish();

    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);

    return 1;
}
