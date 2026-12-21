namespace Erlang;

internal static partial class NativeMapMaterialization
{
    internal static MapTerm PublishLogicalEscape517(MapTerm copiedRaw, MapTerm logical)
    {
        if (!layouts.TryGetValue(copiedRaw, out var layout))
            throw new InvalidOperationException(MapRoutingNames.MissingPlan);
        layouts.Add(logical, layout);

        return logical;
    }
}
