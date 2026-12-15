-module(counted_queue).
-export([init/4,notify/2,limit/1]).
-record(conf,{active,name,tag,owner,setting}).
-record(q,{refs=[],count=0,max=4,waiting=[],seen=false}).
init(Items,Name,Active,Owner) ->
    Ref = erlang:make_ref(),
    Value = ?MODULE:limit(setting),
    C = #conf{active=Active,name=Name,tag=Ref,owner=Owner,setting=Value},
    Max = if 4 < Value -> 4; true -> Value end,
    Q = #q{max=Max},
    process_items(C,start(C,Q,0,Items),Q,[]).
limit(setting) -> get(limit).
start(_,_,_,Items) -> Items.
process_items(_,[],Q,_) -> Q;
process_items(C,[Pid|Rest],Q,Acc) ->
    Next = add(Pid,Q),
    process_items(C,Rest,Next,Acc);
process_items(C,{advance,Rest},Q,Acc) ->
    Temp = Q#q{seen=false},
    New = advance(Temp),
    process_items(C,Rest,New,Acc).
add(Pid,#q{count=N,max=Limit,waiting=L}=Q) when N >= Limit ->
    Q#q{waiting=[Pid|L]};
add(Pid,#q{refs=Rs,count=N}=Q) ->
    R = erlang:monitor(process,Pid),
    ?MODULE:notify(Pid,started),
    Q#q{refs=[R|Rs],count=N+1,seen=true}.
advance(#q{waiting=[]}=Q) -> Q;
advance(#q{refs=Rs,count=N,waiting=[P|Ps]}=Q) ->
    R = erlang:monitor(process,P),
    ?MODULE:notify(P,started),
    Q#q{refs=[R|Rs],count=N+1,waiting=Ps,seen=true}.
notify(Pid,Event) -> put(Event,Pid).
