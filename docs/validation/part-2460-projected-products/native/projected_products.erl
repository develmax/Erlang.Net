-module(projected_products).
-export([run/3]).
run({leaf,_,V},_,_) -> {entry,[{key,atom_to_list(V)}],[]};
run({many,_,Vs},Env,Opts) -> {items,apply_many(fun wrap/3,Vs,Env,Opts)};
run({single,_,V},Env,Opts) -> {item,[wrap(V,Env,Opts)]};
run({both,A={nested,_,_},B},Env,Opts) -> {result,[run(A,Env,Opts),wrap(B,Env,Opts)]};
run({both,A,B},Env,Opts) -> {result,[{label,describe(A)}],[run(A,Env,Opts),wrap(B,Env,Opts)]};
run({nested,_,V},_,_) -> {number,[{value,integer_to_list(V)}],[]};
run({combined,A,L},Env,Opts) -> {combo,[wrap(A,Env,Opts)|apply_many(fun wrap/3,L,Env,Opts)]};
run({empty,_},_,_) -> empty.
describe(T) -> put(observed,T), T.
apply_many(F,Xs,Env,Opts) -> [F(X,Env,Opts) || X <- Xs].
wrap(V,Env,Opts) -> {V,Env,Opts}.
