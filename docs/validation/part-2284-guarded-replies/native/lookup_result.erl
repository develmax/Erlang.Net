-module(lookup_result).
-export([check/4,find/3]).
-record(ctx,{key,name,address,data,enabled=true}).
check(Address,Data,Key,Options) ->
    #ctx{name=Name} = C = make(Options,#ctx{key=Key,address=Address,data=Data}),
    case ?MODULE:find(Name,Address,Key) of
        {found,_}=Hit when C#ctx.enabled ->
            note(kept,match,[]),
            Hit;
        {found,V} when not C#ctx.enabled ->
            {error,{duplicate,V}};
        false ->
            next(C)
    end.
make({Name,Enabled},C) -> C#ctx{name=Name,enabled=Enabled}.
note(A,B,C) -> put(log,{A,B,C}).
next(C) -> {new,C}.
find(Name,Address,Key) -> get({Name,Address,Key}).
