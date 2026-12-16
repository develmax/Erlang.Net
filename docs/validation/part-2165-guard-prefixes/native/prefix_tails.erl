-module(prefix_tails).
-export([send/3,strict/3,stage/2,apply/3]).
send(A,B,C) when is_integer(A),is_integer(B),is_integer(C) -> pack(A,B,C,nil);
send(A,B,C) when is_integer(A),is_integer(B) -> pack(A,B,nil,C);
send(A,B,C) when is_integer(A) -> pack(A,nil,B,C);
send(A,B,C) -> pack(nil,A,B,C).
strict(A,B,C) when is_integer(A),is_binary(C) -> pack(A,B,C,nil);
strict(A,B,C) when is_integer(A) -> pack(A,nil,B,C).
pack(A,B,C,D) -> {A,B,C,D}.
stage(X,Y) ->
    V=token(),
    try ?MODULE:apply(X,V,Y)
    catch error:closed -> ignored
    end.
token() -> ticket.
apply(closed,_,_) -> error(closed);
apply(no,_,_) -> error(no);
apply(A,B,C) -> {A,B,C}.
