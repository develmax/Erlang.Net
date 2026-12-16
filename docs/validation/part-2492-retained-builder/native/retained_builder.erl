-module(retained_builder).
-export([run/2,tail/2,keep/2,owner/1,create/3,record/1,send/3]).
run(A,B) ->
    Ref = ?MODULE:owner(A),
    Value = ?MODULE:create(A,0,B),
    ?MODULE:record(Value),
    ?MODULE:send(Ref,Value,[silent]),
    Value.
tail(A,B) ->
    Ref = ?MODULE:owner(A),
    Value = ?MODULE:create(A,0,[{input,B}]),
    ?MODULE:record(Value),
    ?MODULE:send(Ref,Value,[silent]).
keep(A,B) ->
    Ref = ?MODULE:owner(A),
    Value = ?MODULE:create(A,0,B),
    ?MODULE:record(Value),
    ?MODULE:send(Ref,Value,[silent]),
    B.
owner(A) -> {owner,A}.
create(A,N,B) -> {A,N,B}.
record(V) -> put(last,V).
send(R,V,O) -> {R,V,O}.
