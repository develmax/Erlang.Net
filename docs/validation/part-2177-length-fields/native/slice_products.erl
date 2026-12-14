-module(slice_products).
-export([unpack/1, by_name/2, any_name/2]).
unpack(<<19>>) -> empty;
unpack(<<4>>) -> {none};
unpack(<<23,N:16,B/binary>>) -> {rows, rows(B, [], N)};
unpack(<<7,N:8,B:N/binary>>) -> {values, split(B)}.

rows(<<>>, Acc, 0) -> lists:reverse(Acc);
rows(<<N:8,X:N/binary,M:16,Y:M/binary,Rest/binary>>, Acc, K) ->
    R = {row,Y,X},
    rows(Rest, [R | Acc], K - 1).

split(<<M:8,A:M/binary,Rest/binary>>) ->
    <<N:16,B:N/binary>> = Rest,
    {value,A,B}.

by_name(Name, Entries) ->
    Str = atom_to_list(Name),
    lists:filter(fun(X) -> named(X,Str) end, Entries).
named({item,_,Bin}, Target) ->
    <<N:8,Key:N/binary,_/binary>> = Bin,
    binary_to_list(Key) == Target.
any_name({item,_,Bin}, Target) ->
    <<N:8,Key:N/binary,_/binary>> = Bin,
    binary_to_list(Key) == Target.
