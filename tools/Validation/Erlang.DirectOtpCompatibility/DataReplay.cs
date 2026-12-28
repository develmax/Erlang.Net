using Erlang;

internal static class DataReplay
{
    internal static void AddHost(HashSet<string> declared, List<RuntimeModuleSelection> options)
    {
        if (declared.Remove(MarkupCheckNames.Strings))
        {
            declared.Add(MarkupCheckNames.CharacterUtility);
            options.Add(RuntimeModuleSelection.Managed(MarkupCheckNames.Characters, MarkupCheckNames.CharacterImports));
            options.Add(RuntimeModuleSelection.Managed(MarkupCheckNames.Strings, MarkupCheckNames.StringImports));
        }
        if (!declared.Contains(DataCheckNames.ErrorLogger))
            return;
        declared.Add(ServiceCheckNames.Logger);
        declared.UnionWith(ServiceCheckNames.ConfigLibrary);
        options.Add(RuntimeModuleSelection.Managed(ServiceCheckNames.ConfigModule, ServiceCheckNames.ConfigLibrary));
    }

    internal static async Task Configure(ProcessContext context, string name)
    {
        if (name is DataCheckNames.Unicode or MarkupCheckNames.Library or MarkupCheckNames.OtpSgml)
            await ServiceReplay.Configure(context);
        if (name == DataCheckNames.Unicode)
            await CapturedFunctionAdmission.Characters.Verify(context);
        if (name == MarkupCheckNames.Library)
            MarkupReplay.Verify();
    }
}
