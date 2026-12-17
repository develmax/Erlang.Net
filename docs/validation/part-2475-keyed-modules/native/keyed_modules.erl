-module(keyed_modules).
-export([run/1,open/2]).
run(L) -> walk(mode,L).
walk(K,[{K,M,V}|R]) when is_atom(M) ->
    case erlang:module_loaded(M) of
        false -> M:accept(selected,self(),V);
        true -> walk(K,R)
    end;
walk(K,[_|R]) -> walk(K,R);
walk(_,_) -> done.
open(K,[{K,M,V}|R]) when is_atom(M) ->
    case erlang:module_loaded(M) of
        false -> M:accept(selected,self(),V);
        true -> open(K,R)
    end;
open(K,[_|R]) -> open(K,R);
open(_,_) -> done.
