-module(column_inputs).
-export([copy_rows/2, attach/3, checked_rows/2, checked_id/2, bounded_id/1, nonempty/1, id_or_token/2, tagged_row/2, plain_row/2]).
copy_rows(Rows,_Options) when is_list(Rows) ->
    [[Item || Item <- Row] || Row <- Rows].
attach(Rows,Env,Key) -> [add_key(Item,Key,Env) || Item <- Rows].
add_key(Item,Key,Env) -> {Item,Key,Env}.
checked_rows(Rows,Env) when is_list(Rows) andalso length(Rows) > 0 ->
    [add_env(Item,Env) || Item <- Rows];
checked_rows(skip,_) -> [].
add_env(Item,Env) -> {Item,Env}.
checked_id(Value,Limit) -> check_external(Value,none,Limit,8).
check_external(Value,_,Low,High) -> external_bounds(Value,Low,High), Value.
external_bounds(X,Low,High) when X >= Low, X =< High -> true.
bounded_id(Value) -> check_number(Value,none,0,7).
check_number(Value,_,Low,High) -> bounds(Value,Low,High), Value.
nonempty(Rows) -> check_rows(Rows,none).
check_rows(Rows,_) when is_list(Rows) -> bounds(length(Rows),1,any), Rows.
bounds(X,A,B) ->
    if is_integer(X) ->
        if is_integer(A) andalso X >= A ->
            if is_integer(B) andalso X =< B -> X;
               B =:= any -> X;
               true -> erlang:error({limit,{above,X,B}})
            end;
           true -> erlang:error({limit,{below,X,A}})
        end;
       true -> erlang:error({limit,{invalid,X}})
    end.
id_or_token(X,_) ->
    case X of
        first -> first;
        second -> second;
        Y when is_integer(Y) -> Y
    end.
tagged_row(X,Env) ->
    Action = fun({row,Y}) -> add_key(Y,Env,fixed) end,
    relay(tag,{row,X},Env,Action).
plain_row(X,Env) ->
    Action = fun(Y) -> add_env(Y,Env) end,
    relay(plain,X,Env,Action).
relay(_,X,skip,_) -> invoke(X,unchanged);
relay(_,X,_,F) -> invoke(X,F).
invoke(X,unchanged) -> X;
invoke(X,F) when is_function(F) -> F(X).