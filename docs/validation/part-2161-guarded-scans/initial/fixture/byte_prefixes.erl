-module(byte_prefixes).
-export([prefix/1,pack/1]).
prefix(L) -> [<<(byte_size(B)):16,B/binary>> || B <- L].
pack(L) -> [<<(bit_size(B)):16,B/bitstring>> || B <- L].
