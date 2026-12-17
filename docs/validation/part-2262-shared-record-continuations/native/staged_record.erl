-module(staged_record).
-export([push/4,next/3]).
-record(bucket,{jobs,backlog}).
push(Job,Pid,Ref,S) ->
    case dict:size(S#bucket.jobs) of
        0 -> go(Job,Pid,Ref,S);
        _ -> S#bucket{backlog=queue:in({Job,Pid,Ref},S#bucket.backlog)}
    end.
go(Job,Pid,Ref,S) -> Pid ! {Job,Ref}, S.
next(Pid,X,S) ->
    case queue:is_empty(S#bucket.backlog) of
        true -> start(Pid,X);
        false -> ok
    end,
    S#bucket{backlog=queue:in({Pid,X},S#bucket.backlog)}.
start(Pid,X) -> Pid ! X.
