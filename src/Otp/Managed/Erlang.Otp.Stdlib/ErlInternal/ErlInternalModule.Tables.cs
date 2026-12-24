// OTP 29.2.1 lib/stdlib/src/erl_internal.erl. Copyright Ericsson AB.
// See licenses/OTP-LICENSE.txt and the retained source.
using static Erlang.ErlInternalNames;

namespace Erlang;

internal static partial class ErlInternalModule
{
    private static bool Matches(string kind, string name, int arity) => kind switch
    {
        GuardBif => (name, arity) is
            ("abs", 1) or ("binary_part", 2) or ("binary_part", 3)
            or ("bit_size", 1) or ("byte_size", 1) or ("ceil", 1)
            or ("element", 2) or ("float", 1) or ("floor", 1)
            or ("hd", 1) or ("is_integer", 3) or ("is_map_key", 2)
            or ("length", 1) or ("map_size", 1) or ("map_get", 2)
            or ("max", 2) or ("min", 2) or ("node", 0)
            or ("node", 1) or ("round", 1) or ("self", 0)
            or ("size", 1) or ("tl", 1) or ("trunc", 1)
            or ("tuple_size", 1),
        NewTypeTest => (name, arity) is
            ("is_atom", 1) or ("is_binary", 1) or ("is_bitstring", 1)
            or ("is_boolean", 1) or ("is_float", 1) or ("is_function", 1)
            or ("is_function", 2) or ("is_integer", 1) or ("is_list", 1)
            or ("is_map", 1) or ("is_number", 1) or ("is_pid", 1)
            or ("is_port", 1) or ("is_record", 2) or ("is_record", 3)
            or ("is_reference", 1) or ("is_record", 1) or ("is_tuple", 1),
        OldTypeTest => (name, arity) is
            ("integer", 1) or ("float", 1) or ("number", 1)
            or ("atom", 1) or ("list", 1) or ("tuple", 1)
            or ("pid", 1) or ("reference", 1) or ("port", 1)
            or ("binary", 1) or ("record", 2) or ("function", 1),
        ArithOp => (name, arity) is
            ("+", 1) or ("-", 1) or ("*", 2)
            or ("/", 2) or ("+", 2) or ("-", 2)
            or ("bnot", 1) or ("div", 2) or ("rem", 2)
            or ("band", 2) or ("bor", 2) or ("bxor", 2)
            or ("bsl", 2) or ("bsr", 2),
        BoolOp => (name, arity) is
            ("not", 1) or ("and", 2) or ("or", 2)
            or ("xor", 2),
        CompOp => (name, arity) is
            ("==", 2) or ("/=", 2) or ("=<", 2)
            or ("<", 2) or (">=", 2) or (">", 2)
            or ("=:=", 2) or ("=/=", 2),
        ListOp => (name, arity) is
            ("++", 2) or ("--", 2),
        SendOp => (name, arity) is
            ("!", 2),
        Bif => (name, arity) is
            ("abs", 1) or ("alias", 0) or ("alias", 1)
            or ("apply", 2) or ("apply", 3) or ("atom_to_binary", 1)
            or ("atom_to_binary", 2) or ("atom_to_list", 1) or ("binary_part", 2)
            or ("binary_part", 3) or ("binary_to_atom", 1) or ("binary_to_atom", 2)
            or ("binary_to_existing_atom", 1) or ("binary_to_existing_atom", 2) or ("binary_to_integer", 1)
            or ("binary_to_integer", 2) or ("binary_to_float", 1) or ("binary_to_list", 1)
            or ("binary_to_list", 3) or ("binary_to_term", 1) or ("binary_to_term", 2)
            or ("bitsize", 1) or ("bit_size", 1) or ("bitstring_to_list", 1)
            or ("byte_size", 1) or ("ceil", 1) or ("check_old_code", 1)
            or ("check_process_code", 2) or ("check_process_code", 3) or ("date", 0)
            or ("delete_module", 1) or ("demonitor", 1) or ("demonitor", 2)
            or ("disconnect_node", 1) or ("element", 2) or ("erase", 0)
            or ("erase", 1) or ("error", 1) or ("error", 2)
            or ("error", 3) or ("exit", 1) or ("exit", 2)
            or ("exit", 3) or ("exit_signal", 2) or ("exit_signal", 3)
            or ("float", 1) or ("float_to_list", 1) or ("float_to_list", 2)
            or ("float_to_binary", 1) or ("float_to_binary", 2) or ("floor", 1)
            or ("garbage_collect", 0) or ("garbage_collect", 1) or ("garbage_collect", 2)
            or ("get", 0) or ("get", 1) or ("get_keys", 0)
            or ("get_keys", 1) or ("group_leader", 0) or ("group_leader", 2)
            or ("halt", 0) or ("halt", 1) or ("halt", 2)
            or ("hd", 1) or ("integer_to_binary", 1) or ("integer_to_binary", 2)
            or ("integer_to_list", 1) or ("integer_to_list", 2) or ("iolist_size", 1)
            or ("iolist_to_binary", 1) or ("is_alive", 0) or ("is_process_alive", 1)
            or ("is_atom", 1) or ("is_boolean", 1) or ("is_binary", 1)
            or ("is_bitstring", 1) or ("is_float", 1) or ("is_function", 1)
            or ("is_function", 2) or ("is_integer", 1) or ("is_integer", 3)
            or ("is_list", 1) or ("is_map", 1) or ("is_map_key", 2)
            or ("is_number", 1) or ("is_pid", 1) or ("is_port", 1)
            or ("is_reference", 1) or ("is_tuple", 1) or ("is_record", 2)
            or ("is_record", 3) or ("is_record", 1) or ("length", 1)
            or ("link", 1) or ("link", 2) or ("list_to_atom", 1)
            or ("list_to_binary", 1) or ("list_to_bitstring", 1) or ("list_to_existing_atom", 1)
            or ("list_to_float", 1) or ("list_to_integer", 1) or ("list_to_integer", 2)
            or ("list_to_pid", 1) or ("list_to_port", 1) or ("list_to_ref", 1)
            or ("list_to_tuple", 1) or ("load_module", 2) or ("make_ref", 0)
            or ("map_size", 1) or ("map_get", 2) or ("max", 2)
            or ("min", 2) or ("module_loaded", 1) or ("monitor", 2)
            or ("monitor", 3) or ("monitor_node", 2) or ("node", 0)
            or ("node", 1) or ("nodes", 0) or ("nodes", 1)
            or ("nodes", 2) or ("now", 0) or ("open_port", 2)
            or ("pid_to_list", 1) or ("port_to_list", 1) or ("port_close", 1)
            or ("port_command", 2) or ("port_command", 3) or ("port_connect", 2)
            or ("port_control", 3) or ("pre_loaded", 0) or ("process_flag", 2)
            or ("process_flag", 3) or ("process_info", 1) or ("process_info", 2)
            or ("processes", 0) or ("purge_module", 1) or ("put", 2)
            or ("ref_to_list", 1) or ("register", 2) or ("registered", 0)
            or ("round", 1) or ("self", 0) or ("setelement", 3)
            or ("size", 1) or ("spawn", 1) or ("spawn", 2)
            or ("spawn", 3) or ("spawn", 4) or ("spawn_link", 1)
            or ("spawn_link", 2) or ("spawn_link", 3) or ("spawn_link", 4)
            or ("spawn_request", 1) or ("spawn_request", 2) or ("spawn_request", 3)
            or ("spawn_request", 4) or ("spawn_request", 5) or ("spawn_request_abandon", 1)
            or ("spawn_monitor", 1) or ("spawn_monitor", 2) or ("spawn_monitor", 3)
            or ("spawn_monitor", 4) or ("spawn_opt", 2) or ("spawn_opt", 3)
            or ("spawn_opt", 4) or ("spawn_opt", 5) or ("split_binary", 2)
            or ("statistics", 1) or ("term_to_binary", 1) or ("term_to_binary", 2)
            or ("term_to_iovec", 1) or ("term_to_iovec", 2) or ("throw", 1)
            or ("time", 0) or ("tl", 1) or ("trunc", 1)
            or ("tuple_size", 1) or ("tuple_to_list", 1) or ("unalias", 1)
            or ("unlink", 1) or ("unregister", 1) or ("whereis", 1),
        IsType => (name, arity) is
            ("any", 0) or ("arity", 0) or ("atom", 0)
            or ("binary", 0) or ("bitstring", 0) or ("bool", 0)
            or ("boolean", 0) or ("byte", 0) or ("char", 0)
            or ("dynamic", 0) or ("float", 0) or ("function", 0)
            or ("identifier", 0) or ("integer", 0) or ("iodata", 0)
            or ("iolist", 0) or ("list", 0) or ("list", 1)
            or ("map", 0) or ("maybe_improper_list", 0) or ("maybe_improper_list", 2)
            or ("mfa", 0) or ("module", 0) or ("neg_integer", 0)
            or ("nil", 0) or ("no_return", 0) or ("node", 0)
            or ("non_neg_integer", 0) or ("none", 0) or ("nonempty_binary", 0)
            or ("nonempty_bitstring", 0) or ("nonempty_improper_list", 2) or ("nonempty_list", 0)
            or ("nonempty_list", 1) or ("nonempty_maybe_improper_list", 0) or ("nonempty_maybe_improper_list", 2)
            or ("nonempty_string", 0) or ("number", 0) or ("pid", 0)
            or ("port", 0) or ("pos_integer", 0) or ("record", 0)
            or ("reference", 0) or ("string", 0) or ("term", 0)
            or ("timeout", 0) or ("tuple", 0),
        _ => false
    };
}
