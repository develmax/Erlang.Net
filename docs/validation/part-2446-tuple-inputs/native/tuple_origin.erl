-module(tuple_origin).
-export([run/2,forward/2,mixed/1,public/1,emit/1,emit/2,later/1,exit_with/1,read/1,repeat/1]).
run(Key,Mode) when is_atom(Key) ->
    Request={Key,old,7},
    case Mode of a -> bare(Request); b -> with_extra(Request,Mode) end.
bare({K,_,N}) ->
    case K of special -> {ok,idle}; _ -> tuple_origin:emit({K,new,N}) end.
with_extra({K,_,N},Arg) ->
    case K of special -> {ok,idle}; _ -> tuple_origin:emit({K,other,N},Arg) end.
forward(Key,N) when is_atom(Key) ->
    Value={Key,old,N},
    varied(Value).
varied({K,_,N}) ->
    case K of special -> {ok,idle}; _ -> tuple_origin:emit({K,new,N}) end.
mixed(Value) -> varied(Value).
public({K,_,N}) ->
    case K of special -> {ok,idle}; _ -> tuple_origin:emit({K,new,N}) end.
emit(T) -> T.
emit(T,V) -> {T,V}.
later(Key) when is_atom(Key) ->
    Request={Key,new,7},
    _=bare(Request),
    done.
exit_with({bad,Why}) -> exit(Why);
exit_with({good,_}) -> ok.
read({missing,_,Why}) -> throw(Why);
read({found,_,_}) -> present.
repeat({error,X,X}) -> exit(X);
repeat({ok,_,_}) -> ok.
