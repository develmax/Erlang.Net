internal static class DeliveryTests
{
    internal static void Run()
    {
        foreach (string tag in new[] { "1.0.0", "v01.2.3", "v1.0.0-beta", "v65535.0.0", "v1.0.0/extra" })
            Reject<ArgumentException>(() => ReleasePlan.VersionOf(tag));
        Assert(ReleasePlan.VersionOf("v1.2.3") == "1.2.3");
        const string sdk = "src/Integration/Erlang.Net.Sdk/Sdk/Sdk.targets";
        var original = File.ReadAllBytes(sdk);
        Reject<OperationCanceledException>(() => Distribution.Stamp("3.2.1", () =>
        {
            Assert(File.ReadAllText(sdk).Contains("[3.2.1]"));
            throw new OperationCanceledException();
        }));
        Assert(original.SequenceEqual(File.ReadAllBytes(sdk)));
        var graph = new Dictionary<string, Dictionary<string, string>>
        {
            ["Erlang.A"] = new() { ["Erlang.B"] = "1.0.0" },
            ["Erlang.B"] = new()
        };
        string[] order = ReleasePlan.Order(graph);
        Assert(order.SequenceEqual(["Erlang.B", "Erlang.A"]));
        Assert(ReleasePlan.Select(order, "erlang.a").Single() == "Erlang.A");
        Reject<InvalidDataException>(() => ReleasePlan.Select(order, "Erlang.*"));
        graph["Erlang.B"]["Erlang.A"] = "1.0.0";
        Reject<InvalidDataException>(() => ReleasePlan.Order(graph));
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            ReleasePlan.WriteChecksums(temp.FullName);
            File.WriteAllText(Path.Combine(temp.FullName, "unexpected"), "extra");
            Reject<InvalidDataException>(() => ReleasePlan.Verify(temp.FullName, "1.2.3"));
            string vsix = Path.Combine(temp.FullName, "bad.vsix");
            using (var zip = System.IO.Compression.ZipFile.Open(vsix, System.IO.Compression.ZipArchiveMode.Create))
            {
                using var writer = new StreamWriter(zip.CreateEntry("extension.vsixmanifest").Open());
                writer.Write("<PackageManifest><Identity Version='0.0.1' Publisher='test'/></PackageManifest>");
            }
            Reject<InvalidDataException>(() => ReleasePlan.CheckExtension(vsix, "1.2.3", true));
        }
        finally
        {
            temp.Delete(true);
        }
        Console.WriteLine("PASS release versions, restoration, dependency order, selection, integrity and VSIX");
    }

    private static void Assert(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(DeliveryErrors.Test);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException(DeliveryErrors.Test);
    }
}
