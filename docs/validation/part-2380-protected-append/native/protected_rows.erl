-module(protected_rows).
-export([run/1]).
-record(result,{n,values}).
run(Groups) ->
    Append = fun(Group,Acc) ->
                 try
                     {ok,Rows} = read(Group),
                     [#result{n=N,values=lists:duplicate(N,item)}
                      || {row,N,ready} <- lists:reverse(Rows)] ++ Acc
                 catch _:_ -> Acc
                 end
             end,
    Result = lists:foldl(Append,[],Groups),
    finish(Result).
read(Group) -> Group.
finish(Values) -> {done,Values}.
