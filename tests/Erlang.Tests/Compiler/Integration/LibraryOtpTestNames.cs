using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class LibraryOtpTestNames
{
    internal const string Owners = "runtime/library-otp/strict-owner-selection-and-private-functions";
    internal const string Narrow = "runtime/library-otp/standalone-asn1-map-projection";
    internal const string Wide = "runtime/library-otp/guard-width-and-invalid-mask";
    internal const string Arithmetic = "runtime/library-otp/interval-arithmetic-and-zero-divisor";
    internal const string Recurse = "runtime/library-otp/core-nested-cons";
    internal const string Shadow = "runtime/library-otp/variable-shadow-and-short-circuit";
    internal const string Prefix = "runtime/library-otp/deep-transform-prefix";
    internal const string Filter = "runtime/library-otp/strip-exports-and-wrapper";
    internal const string Graph = "runtime/library-otp/graph-key-identity-and-erase";
    internal const string Fold = "runtime/library-otp/core-letrec-expansion";
    internal const string Listener = "runtime/library-otp/released-handler-and-port-identity";
    internal const string Document = "runtime/library-otp/nested-elements-and-content-order";
    internal const string Failure = "Generated library compatibility failed.";
    internal const int Count = 11;
    internal const int Required = 27;
    internal const int Exports = 38;
    internal const int Helpers = 92;
    internal const int Depth = 4096;
    internal const int Bits = 270;
    internal const int MapKeys = 140;
    internal const int ListenerPort = 8443;
    internal const string ConvertMap = "transform_to_EXTERNAL1994_maps";
    internal const string NoValue = "asn1_NOVALUE";
    internal const string Direct = "direct-reference";
    internal const string Indirect = "indirect-reference";
    internal const string Mask = "is_masking_redundant";
    internal const string RangeFunction = "bounds";
    internal const string Divide = "div";
    internal const string AnyRange = "any";
    internal const string AddRanges = "+";
    internal const string IsUsed = "is_var_used";
    internal const string CoreVariable = "c_var";
    internal const string CoreLiteral = "c_literal";
    internal const string CoreCons = "c_cons";
    internal const string CoreFunction = "c_fun";
    internal const string CoreTuple = "c_tuple";
    internal const string CoreCall = "c_call";
    internal const string CoreLet = "c_let";
    internal const string CoreValues = "c_values";
    internal const string CoreLetRec = "c_letrec";
    internal const string Variable = "x";
    internal const string Other = "y";
    internal const string Transform = "parse_transform";
    internal const string AttributeTag = "attribute";
    internal const string Function = "function";
    internal const string TestFunction = "alpha_test";
    internal const string PrivateTest = "beta_test_";
    internal const string Wrapper = "eunit_wrapper_";
    internal const string Export = "export";
    internal const string GraphAdd = "add";
    internal const string GraphGet = "get";
    internal const string GraphDelete = "del";
    internal const string GraphIncludes = "is_defined";
    internal const string Expand = "call";
    internal const string Lists = "lists";
    internal const string MapList = "map";
    internal const string Lookup = "lookup_listener";
    internal const string RegisterListener = "register_listener";
    internal const string Initial = "initial_state";
    internal const string Event = "event";
    internal const string Dom = "get_dom";
    internal const string StartDocument = "startDocument";
    internal const string EndDocument = "endDocument";
    internal const string StartElement = "startElement";
    internal const string EndElement = "endElement";
    internal const string Characters = "characters";
    internal const string Outer = "root";
    internal const string Inner = "leaf";
    internal const string First = "first";
    internal const string Last = "last";
    internal static readonly (string Module, string Function, int Arity)[] Private =
    [
        (M.Name_beam_bounds, "div_bounds", 2),
        (M.Name_beam_bounds, "rem_bounds", 2),
        (M.Name_beam_bounds, "min_band", 4),
        (M.Name_beam_bounds, "min_band", 5),
        (M.Name_beam_bounds, "max_band", 4),
        (M.Name_beam_bounds, "max_band", 5),
        (M.Name_beam_bounds, "min_bor", 4),
        (M.Name_beam_bounds, "min_bor", 5),
        (M.Name_beam_bounds, "max_bor", 4),
        (M.Name_beam_bounds, "max_bor", 6),
        (M.Name_beam_bounds, "max_bxor", 4),
        (M.Name_beam_bounds, "max_bxor", 5),
        (M.Name_beam_bounds, "upper_bit", 1),
        (M.Name_beam_bounds, "upper_bit_1", 2),
        (M.Name_beam_bounds, "infer_relop_types_1", 3),
        (M.Name_beam_bounds, "expand", 1),
        (M.Name_beam_bounds, "normalize", 1),
        (M.Name_beam_bounds, "clamp", 3),
        (M.Name_beam_bounds, "inf_min", 2),
        (M.Name_beam_bounds, "inf_max", 2),
        (M.Name_beam_bounds, "inf_neg", 1),
        (M.Name_beam_bounds, "inf_add", 2),
        (M.Name_beam_bounds, "inf_bsr", 2),
        (M.Name_beam_bounds, "inf_bsl", 2),
        (M.Name_beam_bounds, "inf_lt", 2),
        (M.Name_beam_bounds, "inf_ge", 2),
        (M.Name_beam_bounds, "inf_le", 2),
        (M.Name_beam_bounds, "inf_gt", 2),
        (M.Name_core_lib, "vu_expr", 2),
        (M.Name_core_lib, "vu_seg_list", 2),
        (M.Name_core_lib, "vu_clause", 2),
        (M.Name_core_lib, "vu_pattern", 2),
        (M.Name_core_lib, "vu_pattern_list", 2),
        (M.Name_core_lib, "vu_pat_seg_list", 2),
        (M.Name_core_lib, "vu_map_pairs", 2),
        (M.Name_core_lib, "vu_record_pairs", 2),
        (M.Name_core_lib, "vu_var_list", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-11-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-10-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-4-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-3-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-2-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-9-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-8-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-7-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-6-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-1-", 2),
        (M.Name_core_lib, "-vu_expr/2-anonymous-5-", 2),
        (M.Name_core_lib, "-vu_seg_list/2-anonymous-1-", 2),
        (M.Name_core_lib, "-vu_clause/2-anonymous-0-", 2),
        (M.Name_core_lib, "-vu_pattern_list/2-anonymous-0-", 2),
        (M.Name_core_lib, "-vu_pat_seg_list/2-anonymous-1-", 2),
        (M.Name_core_lib, "-vu_var_list/2-anonymous-1-", 2),
        (M.Name_eunit_autoexport, "form", 5),
        (M.Name_eunit_autoexport, "rewrite", 2),
        (M.Name_eunit_autoexport, "rewrite", 4),
        (M.Name_eunit_autoexport, "module_decl", 4),
        (M.Name_eunit_autoexport, "-parse_transform/2-fun-0-", 5),
        (M.Name_eunit_striptests, "form", 6),
        (M.Name_eunit_striptests, "-parse_transform/2-fun-0-", 2),
        (M.Name_eunit_striptests, "-parse_transform/2-fun-1-", 6),
        (M.Name_inets_sup, "get_services", 0),
        (M.Name_inets_sup, "children", 0),
        (M.Name_inets_sup, "httpc_child_spec", 1),
        (M.Name_inets_sup, "httpd_child_spec", 1),
        (M.Name_inets_sup, "is_httpd", 1),
        (M.Name_inets_sup, "is_httpc", 1),
        (M.Name_inets_sup, "default_profile", 2),
        (M.Name_reltool_fgraph, "point_attraction", 4),
        (M.Name_reltool_fgraph, "coulomb_repulsion", 4),
        (M.Name_reltool_fgraph, "hooke_attraction", 5),
        (M.Name_reltool_fgraph, "composition", 2),
        (M.Name_reltool_fgraph, "-foreach/2-anonymous-0-", 2),
        (M.Name_reltool_fgraph, "-map/2-anonymous-0-", 2),
        (M.Name_reltool_fgraph, "-foldl/3-anonymous-0-", 3),
        (M.Name_reltool_fgraph, "-mapfoldl/3-anonymous-0-", 3),
        (M.Name_reltool_fgraph, "-step/3-anonymous-0-", 4),
        (M.Name_reltool_fgraph, "-coulomb_repulsion/4-anonymous-0-", 5),
        (M.Name_reltool_fgraph, "-hooke_attraction/5-anonymous-0-", 5),
        (M.Name_sys_core_fold_lists, "match_fail", 2),
        (M.Name_sys_core_fold_lists, "function_clause", 2),
        (M.Name_xmerl_sax_old_dom, "build_dom", 2),
        (M.Name_xmerl_sax_old_dom, "parse_attributes", 4),
        (M.Name_xmerl_sax_old_dom, "parse_attributes", 6),
        (M.Name_xmerl_sax_old_dom, "convert_qname_to_atom", 1),
        (M.Name_xmerl_sax_old_dom, "convert_to_expanded_name", 2),
        (M.Name_xmerl_sax_old_dom, "find_and_remove_attribute", 3),
        (M.Name_xmerl_sax_old_dom, "-build_dom/2-fun-0-", 1),
        (M.Name_xmerl_sax_simple_dom, "build_dom", 2),
        (M.Name_xmerl_sax_simple_dom, "parse_attributes", 2),
        (M.Name_xmerl_sax_simple_dom, "parse_attributes", 4),
        (M.Name_xmerl_sax_simple_dom, "find_and_remove_attribute", 3)
    ];
}
