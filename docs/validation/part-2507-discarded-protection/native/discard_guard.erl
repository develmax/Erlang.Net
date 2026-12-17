-module(discard_guard).
-export([run/2,used/1,plain/1,fresh/2,unknown/2]).
-record(box,{saved,other,source}).
run(_Reason, Box=#box{saved=Keep}) ->
    catch lists:nth(Box#box.source, [a,b]),
    save(Keep),
    finish().
save(X) -> put(saved,X).
finish() -> [].
used(X) -> catch lists:last(X).
plain(X) -> catch lists:last(X), done.
fresh(A,B) ->
    X=#box{saved=A,other={A,B}},
    save(X),
    V=save(B),
    save(A),
    {A,X#box{source=V}}.
unknown(A,X) ->
    save(A),
    {A,X#box{source=A}}.
