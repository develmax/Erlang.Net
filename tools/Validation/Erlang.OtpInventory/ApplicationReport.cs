using static InventoryModel;

internal sealed class ApplicationReport
{
    public Application Original { get; }
    public string Name => Original.Name;
    public string? VendorDescriptor { get; }
    public int Modules { get; }
    public int ApiCount { get; }
    public int Registered { get; }
    public int VerifiedMfa { get; }
    public int DivergentMfa { get; }
    public int FullyManaged { get; }
    public int PartialManaged { get; }
    public int GeneratedCSharp { get; }
    public int BeamOnly { get; }
    public int MissingModules { get; }
    public string[] Undeclared { get; }
    public string[] DeclaredWithoutImage { get; }

    internal ApplicationReport(Application app, ModuleReport[] rows, DistributionFiles files)
    {
        Original = app;
        VendorDescriptor = files.VendorDescriptors.GetValueOrDefault(Name);
        Modules = rows.Length;
        ApiCount = rows.Sum(row => row.ApiCount);
        Registered = rows.Sum(row => row.DirectRegistrations);
        VerifiedMfa = rows.Sum(row => row.VerifiedMfa.Length);
        DivergentMfa = rows.Sum(row => row.DivergentMfa.Length);
        FullyManaged = rows.Count(row => row.Implementation == Managed);
        PartialManaged = rows.Count(row => row.Implementation == Partial);
        GeneratedCSharp = rows.Count(row => row.Implementation == Generated);
        BeamOnly = rows.Count(row => row.Implementation == Beam);
        MissingModules = rows.Count(row => row.Implementation == Missing);
        Undeclared = Sorted(rows.Where(row => !row.Declared).Select(row => row.Name));
        DeclaredWithoutImage = Sorted(app.Declared.Except(rows.Select(m => m.Name)));
    }
}
