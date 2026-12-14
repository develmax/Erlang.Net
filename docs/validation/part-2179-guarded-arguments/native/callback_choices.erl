-module(callback_choices).
-export([notify/2, inform/2, adjust/3, choose/3, relay/0, varying/1, dispatch/2, cleanup/0, output/2, dynamic_note/2]).
notify(halt,S) ->
    (catch ?MODULE:cleanup()),
    {done,normal,S};
notify(M,S) ->
    note("unknown",[M]),
    {again,S}.

inform({event,X,Y},S) ->
    capture(X,Y),
    {again,S};
inform(M,S) ->
    note("other",[M]),
    {again,S}.

cleanup() -> put(saved_event,cleanup),throw(ignored).
capture(X,Y) -> put(saved_event,{X,Y}).
note(F,A) -> catch ?MODULE:output("Prefix: " ++ F ++ "!",A).
output(F,A) -> put(saved_event,{F,A}),throw(caught).
dynamic_note(F,A) -> catch ?MODULE:output("Prefix: " ++ F ++ "!",A).

adjust({old,_},S,_) -> {ok,S};
adjust(_,S,_) -> {ok,S}.
choose({old,_},S,_) -> {ok,S};
choose(_,_,Extra) -> {ok,Extra}.

relay() -> send_one(fixed).
send_one(Arg) -> ?MODULE:dispatch(single,Arg).
varying(true) -> send_mixed(left);
varying(false) -> send_mixed(right).
send_mixed(Arg) -> ?MODULE:dispatch(mixed,Arg).
dispatch(K,V) -> {K,V}.
