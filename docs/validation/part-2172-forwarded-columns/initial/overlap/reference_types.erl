-module(reference_types).
-export([any/1,known/1,list/1,bif/1,unknown/1,mixed/1]).
any(L) -> lists:map(fun id/1,L).
known(L) -> lists:map(fun tagged/1,L).
list(L) -> lists:map(fun fmt/1,L).
bif(L) -> lists:map(fun num/1,L).
unknown(L) -> lists:map(fun opaque/1,L).
mixed(L) -> lists:map(fun partial/1,L).
id(X) -> X.
tagged(X) -> {ok,X}.
fmt(X) -> io_lib:format("~p",[X]).
num(X) -> abs(X).
opaque(X) -> string:reverse(X).
partial(yes) -> ok;
partial(X) -> io_lib:format("~p",[X]).
