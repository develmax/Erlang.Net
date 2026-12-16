-module(byte_prefixes).
-export([prefix/1,pack/1]).
prefix(L) -> iolist_to_binary([[<<(byte_size(B)):16,B/binary>> || B <- binary:split(list_to_binary(L), <<",">>, [global])], <<0>>]).
pack(L) -> [<<(bit_size(B)):16,B/bitstring>> || B <- L].
