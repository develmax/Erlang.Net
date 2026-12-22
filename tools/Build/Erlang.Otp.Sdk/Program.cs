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
        case ["resolve", var input]:
            OtpResolution.Resolve(input);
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
