-module(call_placements).
-export([report/1,run/2,emit/4,single/1,forward/3,wrapped/1,scan/1,mark/1,read/2,unpack/3]).
report(X) -> ?MODULE:emit(X,job,complete,[]), ok.
run({cell,one,V},T) when is_list(T) -> ?MODULE:emit(V,T,0,[]).
single({rec,_,V}) -> ?MODULE:forward(kind,V,default).
forward(A,B,C) -> {A,B,C}.
emit(A,B,C,D) -> put(held,{A,B,C,D}).
wrapped(X) -> case ?MODULE:read(?MODULE:mark(X), "term") of
                   none -> true;
                   _ -> false
               end.
mark(X) -> put(seen,X),X.
read(X,_) -> X.
scan(L) -> lists:filter(fun(K) ->
                               case ?MODULE:mark(K) of
                                   keep -> true;
                                   _ -> false
                               end
                        end,L).
unpack(Head,none,Owner) ->
    ?MODULE:emit(Owner,owner,notify,[Head]), Head;
unpack(_,_,_) -> ignored.
