namespace Erlang.Compiler;

internal static class CompilerOptionNames
{
    internal const string NoModuleOpt = "no_module_opt";
    internal const string NoNative = "no_native";
    internal const string R26 = "r26";
    internal const string R27 = "r27";
    internal const string Verbose = "verbose";
    internal const string NoBoolOpt = "no_bool_opt";
    internal const string NoBsmOpt = "no_bsm_opt";
    internal const string NoDocs = "no_docs";
    internal const string NoErrorModuleMismatch = "no_error_module_mismatch";
    internal const string NoJopt = "no_jopt";
    internal const string NoPostopt = "no_postopt";
    internal const string NoShareOpt = "no_share_opt";
    internal const string NoStackTrimming = "no_stack_trimming";
    internal const string NoThrowOpt = "no_throw_opt";
    internal const string Slim = "slim";
    internal const string StripTypes = "strip_types";

    internal const string DebugInfo = "debug_info";
    internal const string IncludeDirectory = "i";
    internal const string WorkingDirectory = "cwd";
    internal const string DebugInfoVersion = "debug_info_v1";
    internal const string AbstractCode = "erl_abstract_code";
    internal const string FromAssembly = "from_asm";
    internal const string Attribute = "attribute";
    internal const string Insert = "insert";
    internal const string Definition = "d";
    internal const string PreAttributes = "sys_pre_attributes";
    internal const string Version = "version";
    internal const string Options = "options";
    internal const string Source = "source";
    internal const string None = "none";
    internal const string Deterministic = "deterministic";
    internal const string EnabledFeatures = "enabled_features";
    internal const string Binary = "binary";
    internal const string NoSpawnCompilerProcess = "no_spawn_compiler_process";
    internal const string ReturnErrors = "return_errors";
    internal const string ReturnWarnings = "return_warnings";

    internal const string NoAutoImportTypes = "no_auto_import_types";
    internal const string SuppressUnsafeFunctionWarning = "nowarn_possibly_unsafe_function";
    public const string DisableSsaOptimization = "no_ssa_opt";
    internal const string DisableReceiveOptimization = "no_recv_opt";
    internal const string Inline = "inline";
    internal const string NoInline = "no_inline";
    internal const string InlineListFunctions = "inline_list_funcs";
    internal const string InlineSize = "inline_size";
    internal const string InlineEffort = "inline_effort";
    internal const string DisableCoreOptimization = "no_copt";
    internal const string DisableCoreFolding = "no_fold";
    internal const string DisableCoreAliases = "no_alias";
    internal const string ParseTransform = "parse_transform";
    internal const string ParseTransformInfo = "parse_transform_info";
    internal const string ErrorLocation = "error_location";
    internal const string CoreTransform = "core_transform";
    internal const string MaybeExpressionFeature = "maybe_expr";
    internal const string BeamDebugInfo = "beam_debug_info";
}
