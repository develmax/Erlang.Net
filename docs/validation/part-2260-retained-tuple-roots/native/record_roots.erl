-module(record_roots).
-export([build/1,again/1]).
-record(session,{name,active=false,sessions,queue,pending,modules,paths,patterns}).
build(Name) ->
    finish(#session{name=Name,
                    sessions=dict:new(),
                    queue=queue:new(),
                    pending=queue:new(),
                    modules=sets:new(),
                    paths=sets:new(),
                    patterns=sets:new()}).
again(Name) ->
    finish(#session{name=Name,sessions=dict:new(),queue=queue:new(),patterns=sets:new()}).
finish(S) -> S.
