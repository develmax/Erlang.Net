-module(branch_products).
-export([run/3]).
-record(key,{group=[],kind=[],value}).
run({request,_,N,As}, Env, Opts) ->
    Enabled = case N of
        #key{kind=[],value=T} ->
            Count = length(As),
            enabled(T,Count);
        _ -> false
    end,
    Parts = case {Enabled, proplists:get_value(allow,Opts,false)} of
        {true,false} -> [];
        {true,true} ->
            {K,V}=info(N#key{kind=forced},Env),
            [{tag,K},{text,V},{path,path(N#key{kind=forced},Env)}];
        {false,_} ->
            {K,V}=info(N,Env),
            [{tag,K},{text,V},{path,path(N,Env)}]
    end,
    {entry,Parts,[wrap(N,Env,Opts)|apply_many(fun wrap/3,As,Env,Opts)]};
run(#key{kind=[],value=N},_,_) -> {a,[{v,atom_to_list(N)}],[]};
run(#key{group=[],kind=M,value=N},_,_) -> {a,[{k,atom_to_list(M)},{v,atom_to_list(N)}],[]};
run(#key{group=A,kind=M,value=N},_,_) -> {a,[{g,atom_to_list(A)},{k,atom_to_list(M)},{v,atom_to_list(N)}],[]};
run({range,_,A,B},_,_) -> {r,[{v,integer_to_list(A)++".."++integer_to_list(B)}],[]};
run({bits,_,0,0},_,_) -> {bin,[{v,"empty"}],[]};
run({bits,_,A,0},_,_) -> {bin,[{v,io_lib:fwrite("~w",[A])}],[]};
run({bits,_,0,B},_,_) -> {bin,[{v,io_lib:fwrite("~w",[B])}],[]};
run({bits,_,A,B},_,_) -> {bin,[{v,io_lib:fwrite("~w:~w",[A,B])}],[]};
run({pair,_,X=#key{},Y},Env,Opts) -> {pair,[wrap(X,Env,Opts),wrap(Y,Env,Opts)]};
run({many,_,Xs,Y},Env,Opts) -> {many,[{body,apply_many(fun wrap/3,Xs,Env,Opts)},wrap(Y,Env,Opts)]};
run({full,X,Y,Z},Env,Opts) -> {all,[wrap(X,Env,Opts),wrap(Y,Env,Opts)|apply_many(fun wrap/3,Z,Env,Opts)]};
run({none,_},_,_) -> none.
enabled(T,Count) -> get({T,Count}).
info(_,bad) -> get(failure);
info(N,E) -> {N,E}.
path(N,E) -> put(last,N),E.
apply_many(F,Xs,Env,Opts) -> [F(X,Env,Opts) || X <- Xs].
wrap(V,_,_) -> {wrapped,V}.
