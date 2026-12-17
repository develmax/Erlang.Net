-module(fun_paths).
-record(r,{data,other}).
-export([start/4,initial/2,join/2]).
start(#r{}=R,X,Y,F) -> choose(R,X,Y,F).
choose(R,X,Y,F) ->
    A=fun() -> X == Y end,
    B=fun() ->
        fun_paths:initial(X,Y) andalso
            accepted(X) andalso
            fun_paths:join(R#r.data,
                           normalize(Y))
      end,
    C=fun() -> F(R) end,
    case lists:any(fun(E)->E() end,[A,B,C]) of
        true -> true;
        false -> no
    end.
initial({V,_},_) -> V;
initial(_,_) -> false.
accepted(X) -> lists:member(X,[{true,yes}]).
normalize(X) -> erlang:term_to_binary(X).
join(V,_) -> V.
