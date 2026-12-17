-module(prefix_columns).
-export([decode/2]).
decode(3,[]) -> done;
decode(3,D) -> {raw,D};
decode(5,L) when is_list(L) -> {name,list_to_atom(L)};
decode(9,[A,B,C]) -> {number,pack(A,B,C)};
decode(7,[A,B,C|D]) -> {pair,{pack(A,B,C),D}};
decode(Tag,Data) -> {miss,{unknown,Tag,Data}}.
pack(A,B,C) -> {A,B,C}.
