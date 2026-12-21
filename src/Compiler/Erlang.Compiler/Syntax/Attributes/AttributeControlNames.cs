namespace Erlang.Compiler;

internal static class AttributeControlNames
{
    public static IReadOnlyList<string> Reserved { get; } = Array.AsReadOnly(new[]
    {
        ModuleAttributeNames.Import,
        ModuleAttributeNames.ImportRecord,
        ModuleAttributeNames.OnLoad,
        ModuleAttributeNames.Nifs,
        ModuleAttributeNames.NativeRecord,
        ModuleAttributeNames.ExportRecord,
        ModuleAttributeNames.File,
        ModuleAttributeNames.Type,
        ModuleAttributeNames.Opaque,
        ModuleAttributeNames.Nominal,
        ModuleAttributeNames.ExportType,
        ModuleAttributeNames.Spec,
        ModuleAttributeNames.Callback,
        ModuleAttributeNames.OptionalCallbacks,
        ModuleAttributeNames.Doc,
        ModuleAttributeNames.ModuleDoc,
        ModuleAttributeNames.Compile
    });
}
