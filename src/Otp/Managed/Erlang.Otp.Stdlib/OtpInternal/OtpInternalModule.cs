// OTP 29.2.1 lib/stdlib/src/otp_internal.erl. Copyright Ericsson AB.
// See licenses/OTP-LICENSE.txt and the retained source.
using static Erlang.OtpInternalNames;

namespace Erlang;

internal static partial class OtpInternalModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            foreach (var name in new[] { Obsolete, ObsoleteType, ObsoleteCallback })
                target.RegisterReviewedManagedLibrary789(
                    Module,
                    name,
                    3,
                    (_, arguments) => ValueTask.FromResult(Lookup(name, arguments))
                );
        });

    private static Term Lookup(string name, IReadOnlyList<Term> args)
    {
        // Wildcard clauses also match non-atoms and non-integer arities.
        int? arity = args[2] is Integer number && number.Value >= 0 && number.Value <= int.MaxValue
            ? (int)number.Value : null;

        return (name, (args[0] as Atom)?.Name, (args[1] as Atom)?.Name, arity) switch
        {
            (Obsolete, "auth", "cookie", 0) => Term.Tuple(Term.A("deprecated"), Term.String("use erlang:get_cookie/0 instead")),
            (Obsolete, "auth", "cookie", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use erlang:set_cookie/2 instead")),
            (Obsolete, "auth", "is_auth", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use net_adm:ping/1 instead")),
            (Obsolete, "calendar", "local_time_to_universal_time", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use calendar:local_time_to_universal_time_dst/1 instead")),
            (Obsolete, "code", "lib_dir", 2) => Term.Tuple(Term.A("deprecated"), Term.String("this functionality will be removed in a future release")),
            (Obsolete, "crypto", "enable_fips_mode", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use config parameter fips_mode")),
            (Obsolete, "crypto", "rand_uniform", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use strong_rand_range/1 instead")),
            (Obsolete, "crypto", "start", 0) => Term.Tuple(Term.A("deprecated"), Term.String("use application:start(crypto) instead")),
            (Obsolete, "crypto", "stop", 0) => Term.Tuple(Term.A("deprecated"), Term.String("use application:stop(crypto) instead")),
            (Obsolete, "dbg", "stop_clear", 0) => Term.Tuple(Term.A("deprecated"), Term.String("use dbg:stop/0 instead"), Term.String("OTP 27")),
            (Obsolete, "disk_log", "inc_wrap_file", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use disk_log:next_file/1 instead"), Term.String("OTP 28")),
            (Obsolete, "erlang", "now", 0) => Term.Tuple(
                Term.A("deprecated"),
                Term.String("see the \"Time and Time Correction in Erlang\" chapter of the ERTS User's Guide for more information")
            ),
            (Obsolete, "erlang", "phash", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use erlang:phash2/2 instead")),
            (Obsolete, "http_uri", "decode", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use uri_string:unquote function instead")),
            (Obsolete, "http_uri", "encode", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use uri_string:quote function instead")),
            (Obsolete, "httpd", "parse_query", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use uri_string:dissect_query/1 instead")),
            (Obsolete, "lists", "zf", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use filtermap/2 instead")),
            (Obsolete, "net", "broadcast", 3) => Term.Tuple(Term.A("deprecated"), Term.String("use rpc:eval_everywhere/3 instead")),
            (Obsolete, "net", "call", 4) => Term.Tuple(Term.A("deprecated"), Term.String("use rpc:call/4 instead")),
            (Obsolete, "net", "cast", 4) => Term.Tuple(Term.A("deprecated"), Term.String("use rpc:cast/4 instead")),
            (Obsolete, "net", "ping", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use net_adm:ping/1 instead")),
            (Obsolete, "net", "sleep", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use 'receive after T -> ok end' instead")),
            (Obsolete, "queue", "lait", 1) => Term.Tuple(Term.A("deprecated"), Term.String("use queue:liat/1 instead")),
            (Obsolete, "ssl", "prf", 5) => Term.Tuple(
                Term.A("deprecated"),
                Term.String("Use export_key_materials/4 instead. Note that in OTP 28 the 'testing' way of calling this function will no longer be supported.")
            ),
            (Obsolete, "sys", "get_debug", 3) => Term.Tuple(
                Term.A("deprecated"),
                Term.String("incorrectly documented and only for internal use. Can often be replaced with sys:get_log/1")
            ),
            (Obsolete, "wxCalendarCtrl", "enableYearChange", 1) => Term.Tuple(Term.A("deprecated"), Term.String("not available in wxWidgets-2.9 and later")),
            (Obsolete, "wxCalendarCtrl", "enableYearChange", 2) => Term.Tuple(Term.A("deprecated"), Term.String("not available in wxWidgets-2.9 and later")),
            (Obsolete, "code", "is_module_native", 1) => Term.Tuple(Term.A("removed"), Term.String("HiPE has been removed")),
            (Obsolete, "code", "rehash", 0) => Term.Tuple(Term.A("removed"), Term.String("the code path cache feature has been removed")),
            (Obsolete, "core_lib", "get_anno", 1) => Term.Tuple(Term.A("removed"), Term.String("use cerl:get_ann/1 instead")),
            (Obsolete, "core_lib", "is_literal", 1) => Term.Tuple(Term.A("removed"), Term.String("use cerl:is_literal/1 instead")),
            (Obsolete, "core_lib", "is_literal_list", 1) => Term.Tuple(Term.A("removed"), Term.String("use cerl:is_literal_list/1 instead")),
            (Obsolete, "core_lib", "literal_value", 1) => Term.Tuple(Term.A("removed"), Term.String("use cerl:concrete/1 instead")),
            (Obsolete, "core_lib", "set_anno", 2) => Term.Tuple(Term.A("removed"), Term.String("use cerl:set_ann/2 instead")),
            (Obsolete, "crypto", "block_decrypt", 3) => Term.Tuple(
                Term.A("removed"),
                Term.String("use crypto:crypto_one_time/4 or crypto:crypto_init/3 + crypto:crypto_update/2 + crypto:crypto_final/1 instead")
            ),
            (Obsolete, "crypto", "block_decrypt", 4) => Term.Tuple(
                Term.A("removed"),
                Term.String("use crypto:crypto_one_time/5, crypto:crypto_one_time_aead/6,7 or crypto:crypto_init + crypto:crypto_update + crypto:crypto_final instead")
            ),
            (Obsolete, "crypto", "block_encrypt", 3) => Term.Tuple(
                Term.A("removed"),
                Term.String("use crypto:crypto_one_time/4 or crypto:crypto_init/3 + crypto:crypto_update/2 + crypto:crypto_final/1 instead")
            ),
            (Obsolete, "crypto", "block_encrypt", 4) => Term.Tuple(
                Term.A("removed"),
                Term.String("use crypto:crypto_one_time/5, crypto:crypto_one_time_aead/6,7 or crypto:crypto_init + crypto:crypto_update + crypto:crypto_final instead")
            ),
            (Obsolete, "crypto", "cmac", 3) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac/4 instead")),
            (Obsolete, "crypto", "cmac", 4) => Term.Tuple(Term.A("removed"), Term.String("use crypto:macN/5 instead")),
            (Obsolete, "crypto", "crypto_dyn_iv_init", 3) => Term.Tuple(Term.A("removed"), Term.String("not supported, use crypto:crypto_init/4")),
            (Obsolete, "crypto", "crypto_dyn_iv_update", 3) => Term.Tuple(Term.A("removed"), Term.String("not supported, use crypto:crypto_update/2")),
            (Obsolete, "crypto", "hmac", 3) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac/4 instead")),
            (Obsolete, "crypto", "hmac", 4) => Term.Tuple(Term.A("removed"), Term.String("use crypto:macN/5 instead")),
            (Obsolete, "crypto", "hmac_final", 1) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac_final/1 instead")),
            (Obsolete, "crypto", "hmac_final_n", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac_finalN/2 instead")),
            (Obsolete, "crypto", "hmac_init", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac_init/3 instead")),
            (Obsolete, "crypto", "hmac_update", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac_update/2 instead")),
            (Obsolete, "crypto", "poly1305", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:mac/3 instead")),
            (Obsolete, "crypto", "stream_decrypt", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:crypto_update/2 instead")),
            (Obsolete, "crypto", "stream_encrypt", 2) => Term.Tuple(Term.A("removed"), Term.String("use crypto:crypto_update/2 instead")),
            (Obsolete, "disk_log", "accessible_logs", 0) => Term.Tuple(Term.A("removed"), Term.String("use disk_log:all/0 instead")),
            (Obsolete, "disk_log", "lclose", 1) => Term.Tuple(Term.A("removed"), Term.String("use disk_log:close/1 instead")),
            (Obsolete, "disk_log", "lclose", 2) => Term.Tuple(Term.A("removed"), Term.String("use disk_log:close/1 instead")),
            (Obsolete, "erl_lint", "modify_line", 2) => Term.Tuple(Term.A("removed"), Term.String("use erl_parse:map_anno/2 instead")),
            (Obsolete, "erl_parse", "get_attribute", 2) => Term.Tuple(Term.A("removed"), Term.String("erl_anno:{column,line,location,text}/1 instead")),
            (Obsolete, "erl_parse", "get_attributes", 1) => Term.Tuple(Term.A("removed"), Term.String("erl_anno:{column,line,location,text}/1 instead")),
            (Obsolete, "erl_parse", "set_line", 2) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:set_line/2")),
            (Obsolete, "erl_scan", "set_attribute", 3) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:set_line/2 instead")),
            (Obsolete, "erlang", "get_stacktrace", 0) => Term.Tuple(Term.A("removed"), Term.String("use the new try/catch syntax for retrieving the stack backtrace")),
            (Obsolete, "erlang", "hash", 2) => Term.Tuple(Term.A("removed"), Term.String("use erlang:phash2/2 instead")),
            (Obsolete, "file", "pid2name", 1) => Term.Tuple(Term.A("removed"), Term.String("this functionality is no longer supported")),
            (Obsolete, "filename", "safe_relative_path", 1) => Term.Tuple(Term.A("removed"), Term.String("use filelib:safe_relative_path/2 instead")),
            (Obsolete, "ftp", "start_service", 1) => Term.Tuple(Term.A("removed"), Term.String("use ftp:open/2 instead")),
            (Obsolete, "ftp", "stop_service", 1) => Term.Tuple(Term.A("removed"), Term.String("use ftp:close/1 instead")),
            (Obsolete, "http_uri", "parse", 1) => Term.Tuple(Term.A("removed"), Term.String("use uri_string functions instead")),
            (Obsolete, "http_uri", "parse", 2) => Term.Tuple(Term.A("removed"), Term.String("use uri_string functions instead")),
            (Obsolete, "http_uri", "scheme_defaults", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string functions instead")),
            (Obsolete, "httpd_conf", "check_enum", 2) => Term.Tuple(Term.A("removed"), Term.String("use lists:member/2 instead")),
            (Obsolete, "httpd_conf", "clean", 1) => Term.Tuple(Term.A("removed"), Term.String("use string:strip/1 instead or possibly the re module")),
            (Obsolete, "httpd_conf", "custom_clean", 3) => Term.Tuple(Term.A("removed"), Term.String("use string:strip/1 instead or possibly the re module")),
            (Obsolete, "httpd_conf", "is_directory", 1) => Term.Tuple(Term.A("removed"), Term.String("use filelib:is_dir/1 instead")),
            (Obsolete, "httpd_conf", "is_file", 1) => Term.Tuple(Term.A("removed"), Term.String("use filelib:is_file/1 instead")),
            (Obsolete, "httpd_conf", "make_integer", 1) => Term.Tuple(Term.A("removed"), Term.String("use erlang:list_to_integer/1 instead")),
            (Obsolete, "httpd_util", "decode_hex", 1) => Term.Tuple(Term.A("removed"), Term.String("use uri_string:unquote function instead")),
            (Obsolete, "httpd_util", "encode_hex", 1) => Term.Tuple(Term.A("removed"), Term.String("use uri_string:quote function instead")),
            (Obsolete, "httpd_util", "flatlength", 1) => Term.Tuple(Term.A("removed"), Term.String("use erlang:iolist_size/1 instead")),
            (Obsolete, "httpd_util", "hexlist_to_integer", 1) => Term.Tuple(Term.A("removed"), Term.String("use erlang:list_to_integer/2 with base 16 instead")),
            (Obsolete, "httpd_util", "integer_to_hexlist", 1) => Term.Tuple(Term.A("removed"), Term.String("use erlang:integer_to_list/2 with base 16 instead")),
            (Obsolete, "httpd_util", "strip", 1) => Term.Tuple(Term.A("removed"), Term.String("use string:trim/1 instead")),
            (Obsolete, "httpd_util", "suffix", 1) => Term.Tuple(Term.A("removed"), Term.String("use filename:extension/1 and string:trim/2 instead")),
            (Obsolete, "net", "relay", 1) => Term.Tuple(Term.A("removed"), Term.String("use fun Relay(Pid) -> receive X -> Pid ! X end, Relay(Pid) instead")),
            (Obsolete, "public_key", "ssh_decode", 2) => Term.Tuple(Term.A("removed"), Term.String("use ssh_file:decode/2 instead")),
            (Obsolete, "public_key", "ssh_encode", 2) => Term.Tuple(Term.A("removed"), Term.String("use ssh_file:encode/2 instead")),
            (Obsolete, "public_key", "ssh_hostkey_fingerprint", 1) => Term.Tuple(Term.A("removed"), Term.String("use ssh:hostkey_fingerprint/1 instead")),
            (Obsolete, "public_key", "ssh_hostkey_fingerprint", 2) => Term.Tuple(Term.A("removed"), Term.String("use ssh:hostkey_fingerprint/2 instead")),
            (Obsolete, "rpc", "safe_multi_server_call", 2) => Term.Tuple(Term.A("removed"), Term.String("use rpc:multi_server_call/2 instead")),
            (Obsolete, "rpc", "safe_multi_server_call", 3) => Term.Tuple(Term.A("removed"), Term.String("use rpc:multi_server_call/3 instead")),
            (Obsolete, "ssl", "cipher_suites", 0) => Term.Tuple(Term.A("removed"), Term.String("use ssl:cipher_suites/2,3 instead")),
            (Obsolete, "ssl", "cipher_suites", 1) => Term.Tuple(Term.A("removed"), Term.String("use ssl:cipher_suites/2,3 instead")),
            (Obsolete, "ssl", "connection_info", 1) => Term.Tuple(Term.A("removed"), Term.String("use ssl:connection_information/1,2 instead")),
            (Obsolete, "ssl", "negotiated_next_protocol", 1) => Term.Tuple(Term.A("removed"), Term.String("use ssl:negotiated_protocol/1 instead")),
            (Obsolete, "zlib", "adler32", 2) => Term.Tuple(Term.A("removed"), Term.String("use erlang:adler32/1 instead")),
            (Obsolete, "zlib", "adler32", 3) => Term.Tuple(Term.A("removed"), Term.String("use erlang:adler32/2 instead")),
            (Obsolete, "zlib", "adler32_combine", 4) => Term.Tuple(Term.A("removed"), Term.String("use erlang:adler_combine/3 instead")),
            (Obsolete, "zlib", "crc32", 1) => Term.Tuple(Term.A("removed"), Term.String("use erlang:crc32/1 on the uncompressed data instead")),
            (Obsolete, "zlib", "crc32", 2) => Term.Tuple(Term.A("removed"), Term.String("use erlang:crc32/1 instead")),
            (Obsolete, "zlib", "crc32", 3) => Term.Tuple(Term.A("removed"), Term.String("use erlang:crc32/2 instead")),
            (Obsolete, "zlib", "crc32_combine", 4) => Term.Tuple(Term.A("removed"), Term.String("use erlang:crc32_combine/3 instead")),
            (Obsolete, "zlib", "getBufSize", 1) => Term.Tuple(Term.A("removed"), Term.String("this function has been removed")),
            (Obsolete, "zlib", "inflateChunk", 1) => Term.Tuple(Term.A("removed"), Term.String("use zlib:safeInflate/2 instead")),
            (Obsolete, "zlib", "inflateChunk", 2) => Term.Tuple(Term.A("removed"), Term.String("use zlib:safeInflate/2 instead")),
            (Obsolete, "zlib", "setBufSize", 2) => Term.Tuple(Term.A("removed"), Term.String("this function has been removed")),
            (Obsolete, "crypto", "private_decrypt", 4) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "crypto", "private_encrypt", 4) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "crypto", "public_decrypt", 4) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "crypto", "public_encrypt", 4) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "erlang", "list_to_atom", 1) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "public_key", "decrypt_private", 2) => Term.Tuple(Term.A("unsafe"), Term.A("undefined")),
            (Obsolete, "public_key", "decrypt_private", 3) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "public_key", "decrypt_public", 2) => Term.Tuple(Term.A("unsafe"), Term.A("undefined")),
            (Obsolete, "public_key", "decrypt_public", 3) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "public_key", "encrypt_private", 2) => Term.Tuple(Term.A("unsafe"), Term.A("undefined")),
            (Obsolete, "public_key", "encrypt_private", 3) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "public_key", "encrypt_public", 2) => Term.Tuple(Term.A("unsafe"), Term.A("undefined")),
            (Obsolete, "public_key", "encrypt_public", 3) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "xmerl_sax_parser", "file", 2) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "xmerl_sax_parser", "stream", 2) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "auth", "node_cookie", _) => Term.Tuple(Term.A("deprecated"), Term.String("use erlang:set_cookie/2 and net_adm:ping/1 instead")),
            (Obsolete, "asn1ct", "decode", _) => Term.Tuple(Term.A("removed"), Term.String("use Mod:decode/2 instead")),
            (Obsolete, "asn1ct", "encode", _) => Term.Tuple(Term.A("removed"), Term.String("use Mod:encode/2 instead")),
            (Obsolete, "crypto", "next_iv", _) => Term.Tuple(Term.A("removed"), Term.String("see the 'New and Old API' chapter of the CRYPTO User's guide")),
            (Obsolete, "crypto", "stream_init", _) => Term.Tuple(
                Term.A("removed"),
                Term.String("use crypto:crypto_init/3 + crypto:crypto_update/2 + crypto:crypto_final/1 or crypto:crypto_one_time/4 instead")
            ),
            (Obsolete, "erl_scan", "attributes_info", _) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:{column,line,location,text}/1 instead")),
            (Obsolete, "erl_scan", "token_info", _) => Term.Tuple(Term.A("removed"), Term.String("use erl_scan:{category,column,line,location,symbol,text}/1 instead")),
            (Obsolete, "filename", "find_src", _) => Term.Tuple(Term.A("removed"), Term.String("use filelib:find_source/1,3 instead")),
            (Obsolete, "mnesia_registry", "create_table", _) => Term.Tuple(Term.A("removed"), Term.String("use mnesia:create_table/2 instead")),
            (Obsolete, "ssl", "ssl_accept", _) => Term.Tuple(Term.A("removed"), Term.String("use ssl:handshake/1,2,3 instead")),
            (Obsolete, "erlang", "binary_to_atom", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "erlang", "binary_to_term", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "file", "consult", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "file", "path_consult", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "os", "cmd", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "socket", "open", _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (Obsolete, "ct_ftp", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("Legacy protocol support will be dropped in OTP-30"), Term.String("OTP 30")),
            (Obsolete, "ct_slave", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use ?CT_PEER(), or the 'peer' module instead"), Term.String("OTP 31")),
            (Obsolete, "ftp", _, _) => Term.Tuple(
                Term.A("deprecated"),
                Term.String("Legacy protocol support will be dropped in OTP-30, use more modern approach for file transfer as for instance SFTP (SSH File Transfer Protocol)."),
                Term.String("OTP 30")
            ),
            (Obsolete, "gen_fsm", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use the 'gen_statem' module instead")),
            (Obsolete, "mod_actions", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use 'mod_esi' for dynamic page generation"), Term.String("OTP 30")),
            (Obsolete, "mod_cgi", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use 'mod_esi' for dynamic page generation"), Term.String("OTP 30")),
            (Obsolete, "odbc", _, _) => Term.Tuple(
                Term.A("deprecated"),
                Term.String("Legacy protocol support will be dropped in OTP-30, does not really provide backend transparency and known usage is low."),
                Term.String("OTP 30")
            ),
            (Obsolete, "random", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use the 'rand' module instead")),
            (Obsolete, "slave", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use the 'peer' module instead"), Term.String("OTP 31")),
            (Obsolete, "erts_alloc_config", _, _) => Term.Tuple(Term.A("removed"), Term.String("this module has as of OTP 26.0 been removed")),
            (Obsolete, "os_mon_mib", _, _) => Term.Tuple(Term.A("removed"), Term.String("this module was removed in OTP 22.0")),
            (Obsolete, "pg2", _, _) => Term.Tuple(Term.A("removed"), Term.String("this module was removed in OTP 24. Use 'pg' instead")),
            (Obsolete, "http_uri", _, _) => Term.Tuple(Term.A("unsafe"), Term.String("use uri_string instead")),
            (Obsolete, "xmerl_scan", _, _) => Term.Tuple(Term.A("unsafe"), Term.A("possibly")),
            (ObsoleteType, "ssl", "prf_random", 0) => Term.Tuple(Term.A("deprecated"), Term.String("Only used in deprecated function prf/5 and will no longer be needed.")),
            (ObsoleteType, "crypto", "hmac_state", 0) => Term.Tuple(Term.A("removed"), Term.String("see the 'New and Old API' chapter of the CRYPTO User's guide")),
            (ObsoleteType, "crypto", "retired_cbc_cipher_aliases", 0) => Term.Tuple(Term.A("removed"), Term.String("Use aes_*_cbc or des_ede3_cbc")),
            (ObsoleteType, "crypto", "retired_cfb_cipher_aliases", 0) => Term.Tuple(Term.A("removed"), Term.String("Use aes_*_cfb8, aes_*_cfb128 or des_ede3_cfb")),
            (ObsoleteType, "crypto", "retired_ctr_cipher_aliases", 0) => Term.Tuple(Term.A("removed"), Term.String("Use aes_*_ctr")),
            (ObsoleteType, "crypto", "retired_ecb_cipher_aliases", 0) => Term.Tuple(Term.A("removed"), Term.String("Use aes_*_ecb")),
            (ObsoleteType, "crypto", "stream_state", 0) => Term.Tuple(Term.A("removed"), Term.String("see the 'New and Old API' chapter of the CRYPTO User's guide")),
            (ObsoleteType, "erl_scan", "column", 0) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:column() instead")),
            (ObsoleteType, "erl_scan", "line", 0) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:line() instead")),
            (ObsoleteType, "erl_scan", "location", 0) => Term.Tuple(Term.A("removed"), Term.String("use erl_anno:location() instead")),
            (ObsoleteType, "http_uri", "default_scheme_port_number", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "fragment", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "host", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "path", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "query", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "scheme", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "uri", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteType, "http_uri", "user_info", 0) => Term.Tuple(Term.A("removed"), Term.String("use uri_string instead")),
            (ObsoleteCallback, "gen_event", "format_status", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use format_status/1 instead")),
            (ObsoleteCallback, "gen_server", "format_status", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use format_status/1 instead")),
            (ObsoleteCallback, "gen_statem", "format_status", 2) => Term.Tuple(Term.A("deprecated"), Term.String("use format_status/1 instead")),
            (ObsoleteCallback, "gen_fsm", _, _) => Term.Tuple(Term.A("deprecated"), Term.String("use the 'gen_statem' module instead")),
            _ => Term.A(No)
        };
    }
}
