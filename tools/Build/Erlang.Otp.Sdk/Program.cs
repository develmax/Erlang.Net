try
{
    switch (args)
    {
        case ["index", var repository, var output]:
            OtpCatalog.Index(repository, output);
            break;
        case ["pack", var root, var report, var feed, var otp]:
            OtpPackages.Pack(
                root,
                report,
                feed,
                otp
            );
            break;
        case ["declare", var declaration]:
            OtpResolution.Resolve(declaration);
            break;
        case ["projects", var graph, var target, var list]:
            OtpRequirements.WriteProjects(graph, target, list);
            break;
        case ["resolve", var input, var assets, var framework]:
            OtpResolution.Resolve(input, assets, framework);
            break;
        default:
            throw new ArgumentException(OtpDiagnostics.Usage);
    }

    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("Erlang.Otp.Sdk : error OTP0001: " + error.Message);

    return 1;
}
