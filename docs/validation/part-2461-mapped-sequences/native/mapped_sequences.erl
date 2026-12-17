-module(mapped_sequences).
-export([run/3]).
run({attr,_,A,X,Y},Env,Opts) ->
    {field,[{k,A}],[wrap(X,Env,Opts),wrap(Y,Env,Opts)]};
run({tree,N,As,undefined,Ds},Env,Opts) ->
    {root,[wrap(N,Env,Opts),{args,apply_many(fun pack/3,As,Env,Opts)}|apply_many(fun wrap/3,Ds,Env,Opts)]};
run({tree,N,As,T,Ds},Env,Opts) ->
    {root,[wrap(N,Env,Opts),{args,apply_many(fun pack/3,As,Env,Opts)},pack(T,Env,Opts)|apply_many(fun wrap/3,Ds,Env,Opts)]};
run({none,_},_,_) -> none.
apply_many(F,Xs,Env,Opts) -> [F(X,Env,Opts) || X <- Xs].
wrap(V,Env,Opts) -> put(last,V), {V,Env,Opts}.
pack(V,Env,Opts) -> put(last,V), {p,V,Env,Opts}.
