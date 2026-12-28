internal static class DirectOtpCallTypeNames
{
    internal const string Module = "beam_call_types";
    internal const string Internal = "erl_internal";
    internal const int MaximumSpawnRequestArity = 5;
    internal const string TypesLambda = "-types/3-anonymous-4-";
    internal const string TypesFailure = "-types/3-inlined-2-";
    internal const string Zip = "lists_zip_types";
    internal const string Mixed = "mixed_arith_types";
    internal const string Lookup = "lut_list_types";
    internal const string Types = "types";
    internal const string ZipWith = "lists_zipwith_types";
    internal const string TupleSizes = "tuple_sizes";
    internal const string Any = "any";
    internal const string ProperList = "proper_list";
    internal const string ProperCons = "proper_cons";
    internal const string Meet = "meet";
    internal const string NumberType = "t_number";
    internal const string ListType = "t_list";
    internal const string Terminator = "nil";

    // The release inlines lists_zip_types/1 into types/3. Capture-free
    // comprehensions and lifted functions share its lexical counter.
    internal static string? Projection(string name, int arity, int index)
        => (name, arity, index) switch
        {
            (TupleSizes, 1, 0) => "-tuple_sizes/1-lc$^0/1-0-",
            (Zip, 1, 0) => "-types/3-lc$^0/1-3-",
            (Types, 3, 0) => "-types/3-lc$^1/1-1-",
            (Types, 3, 1) => "-types/3-lc$^2/1-0-",
            (Mixed, 1, 0) => "-mixed_arith_types/1-lc$^0/1-0-",
            (Mixed, 1, 1) => "-mixed_arith_types/1-lc$^2/1-1-",
            (Lookup, 2, 0) => "-lut_list_types/2-lc$^0/1-0-",
            (Lookup, 2, 1) => "-lut_list_types/2-lc$^1/1-1-",
            (ZipWith, 2, 0) => "-lists_zipwith_types/2-lc$^0/1-0-",
            _ => null
        };

    internal static bool Allowed(string key) => key is
        "beam_bounds:bounds/2" or "beam_bounds:bounds/3" or "beam_bounds:relop/3"
        or "beam_types:get_tuple_element/2" or "beam_types:is_boolean_type/1" or "beam_types:is_singleton_type/1"
        or "beam_types:join/2" or "beam_types:make_atom/1" or "beam_types:make_boolean/0"
        or "beam_types:meet/2" or "beam_types:normalize/1" or "beam_types:set_tuple_element/3"
        or "beam_types:subtract/2" or "beam_types:update_tuple/2" or "erl_bifs:is_exit_bif/3"
        or "erl_bifs:is_safe/3" or "erl_internal:arith_op/2" or "erl_internal:comp_op/2"
        or "erl_internal:new_type_test/2" or "lists:any/2" or "lists:duplicate/2";
}
