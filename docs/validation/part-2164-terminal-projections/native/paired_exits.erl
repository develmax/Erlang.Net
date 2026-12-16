-module(paired_exits).
-export([route/4,lookup/2,deliver/2]).
-record(state,{id,token,other}).
route(internal,{read,_,_,_,_,_}=Input,active,#state{token=T}=S) ->
    case ?MODULE:lookup(Input,T) of
        {ok,{Reply,New}} ->
            Result=?MODULE:deliver(Reply,S#state{token=New}),
            {next,ready,Result};
        stop -> {next,waiting,S,[again]}
    end;
route(internal,{other,X,_},_,_) ->
    case X of
        {ok,V} -> V;
        no -> none
    end;
route(internal,{get},_,S) -> S#state.token;
route(internal,{check,X},_,_) ->
    {ok,V}=?MODULE:lookup(X,X),
    V;
route(_,_,_,_) -> fallback.
lookup(_,X) -> X.
deliver(R,S) -> {R,S}.
