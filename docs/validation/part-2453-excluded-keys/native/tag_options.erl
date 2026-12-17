-module(tag_options).
-export([run/1,step/2]).
run(Items) ->
    lists:foldl(fun({alpha,_},A)->A;
                   ({beta,_},A)->A;
                   ({gamma,_},A)->A;
                   (P={K,_},A)->case lists:keymember(K,1,A) of true->A; false->[P|A] end;
                   (_,A)->A
                end,[],Items).
step({red,_},A)->A;
step({green,_},A)->A;
step({blue,_},A)->A;
step(P={K,_},A)->case lists:keymember(K,1,A) of true->A; false->[P|A] end;
step(_,A)->A.
