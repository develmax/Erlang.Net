-module(row_callbacks).
-export([begin_batch/3, prepare/1, observe/2, complete/0, dispatch/2]).
begin_batch(X,A,B) ->
    Options = [{input,X}],
    {ready,_Unused} = ?MODULE:prepare(Options),
    ?MODULE:observe(A,B),
    revisit(A),
    ?MODULE:complete().
prepare([{input,V}]) -> put(prepared,V), V.
observe(K,V) -> put(K,V).
revisit(K) -> put(seen,get(K)).
complete() -> get(seen).

dispatch(A,B) ->
    Jobs = [
        {task,red,fun() -> throw(A) end,1,fun(X) -> {caught,X} end},
        {task,blue,fun() -> B end,2,fun(Y) -> Y end}
    ],
    walk_jobs(Jobs).
walk_jobs([]) -> finished;
walk_jobs([{task,Kind,Action,Seq,Inspect}|Rest]) ->
    ?MODULE:observe(enter,[Seq,Kind]),
    case Inspect((catch Action())) of
        {normal,V} -> ?MODULE:observe(result,[V]), ignored;
        {caught,Why} -> ?MODULE:observe(recovered,[Why])
    end,
    walk_jobs(Rest).
