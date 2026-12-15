-module(column_cases).
-export([route/5,show/1,begin_call/1,open/1]).
-record(pair,{name,location}).
route(_,raw,short,T,_) ->
    io_lib:format("~p",[wrap(id(T))]);
route(C,raw,_,T,A) ->
    io_lib:format("~p~p~p",[id(T),C,A]);
route(C,_,_,T,A) ->
    H = wrapper(id(T),C,A),
    io_lib:format("~p",[H]).
wrap(X) -> {wrapped,X}.
id(X) -> erlang:phash2(X).
wrapper(T,C,A) -> {T,C,A}.
begin_call(#pair{}=P) -> show_inner(P).
show_inner(#pair{name=none,location={none,_}}) -> io_lib:format("empty",[]);
show_inner(#pair{name=none,location=Y}) -> io_lib:format("~p",[Y]);
show_inner(#pair{name=X,location={none,_}}) -> io_lib:format("~p",[X]);
show_inner(#pair{name=X,location=Y}) -> io_lib:format("~p~p",[X,Y]).
show(#pair{name=none,location={none,_}}) -> io_lib:format("empty",[]);
show(#pair{name=none,location=Y}) -> io_lib:format("~p",[Y]);
show(#pair{name=X,location={none,_}}) -> io_lib:format("~p",[X]);
show(#pair{name=X,location=Y}) -> io_lib:format("~p~p",[X,Y]).
open(#pair{name=none,location={none,_}}) -> empty;
open(#pair{name=none,location=Y}) -> Y;
open(#pair{name=X,location={none,_}}) -> X;
open(_) -> other.
