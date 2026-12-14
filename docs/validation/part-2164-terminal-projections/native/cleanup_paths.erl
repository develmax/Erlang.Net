-module(cleanup_paths).
-export([make/1,copy/1,check_args/2,apply_step/1,report/2,release/1]).
make(X) ->
    A=?MODULE:copy(X),
    B=?MODULE:copy(b),
    try
        C=?MODULE:copy(X),
        ?MODULE:check_args(A,[{value,C}]),
        ?MODULE:apply_step(A),
        {B,{state,A,B,C,X}}
    catch
        Kind:Reason:Trace ->
            ?MODULE:report(caught,[Reason,Trace]),
            ?MODULE:release(B),
            ?MODULE:release(A),
            erlang:raise(Kind,Reason,Trace)
    end.
copy(X) -> X.
check_args(X,[{value,X}]) -> ok.
apply_step(fail) -> error(broken);
apply_step(_) -> ok.
report(Tag,[Reason,Trace]) -> put(log,[Tag,Reason,is_list(Trace)]).
release(Item) -> put(log,[Item|get(log)]).
