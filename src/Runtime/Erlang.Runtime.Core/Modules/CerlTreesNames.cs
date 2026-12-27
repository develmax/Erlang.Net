namespace Erlang;

internal static class CerlTreesNames
{
    internal const string Module = "cerl_trees";
    internal static readonly string[] Dependencies =
    [
        CerlNames.Module,
        ErlangModuleNames.Module,
        ListModuleNames.Module,
        OrdsetCoreNames.Module
    ];

    internal const string Depth = "depth";
    internal const string Size = "size";
    internal const string Map = "map";
    internal const string Fold = "fold";
    internal const string Mapfold = "mapfold";
    internal const string FreeVariables = "free_variables";
    internal const string Variables = "variables";
    internal const string NextFreeVariableName = "next_free_variable_name";
    internal const string Label = "label";
    internal const string GetLabel = "get_label";
    internal const string Map1 = "map_1";
    internal const string MapList = "map_list";
    internal const string MapPairs = "map_pairs";
    internal const string Fold1 = "fold_1";
    internal const string FoldList = "fold_list";
    internal const string FoldPairs = "fold_pairs";
    internal const string MapfoldList = "mapfold_list";
    internal const string MapfoldPairs = "mapfold_pairs";
    internal const string VarsInList = "vars_in_list";
    internal const string VarsInDefs = "vars_in_defs";
    internal const string VarListNames = "var_list_names";
    internal const string NextFree = "next_free";
    internal const string NextFreeInList = "next_free_in_list";
    internal const string NextFreeInDefs = "next_free_in_defs";
    internal const string LabelVars = "label_vars";
    internal const string LabelList = "label_list";
    internal const string LabelDefs = "label_defs";
    internal const string LabelAnn = "label_ann";
    internal const string FilterLabels = "filter_labels";
    internal const string MissingLabel = "missing_label";
    internal const string Skip = "skip";
    internal const string DepthNode = "-depth/1-anonymous-0-";
    internal const string DepthGroup = "-depth/1-anonymous-1-";
}
