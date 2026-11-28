-module(ct_util).
-export([get_connection/2,is_silenced/2]).
get_connection(registered, _Module) -> {ok,{get(probe_connection),probe_address}};
get_connection(missing, ct_netconfc) -> {error,no_registered_connection};
get_connection(rejected, _Module) -> {error,probe_rejection}.
is_silenced(ssh, _) -> true.
