-module(bounded_events).
-export([run/1]).
run(Items) -> scan(Items,#{space=>2,missing=>0,values=>[]}).
scan([A|Rest],S) -> scan(Rest,insert(S,A));
scan([],S) -> finish(S).
insert(#{space:=0,missing:=N}=State,_Event) ->
    State#{missing=>N+1};
insert(#{space:=Slots,values:=Items}=State,Event) ->
    State#{space=>Slots-1,values=>[Event|Items]}.
finish(#{missing:=N,values:=Items}) -> lists:reverse(Items, lost(N)).
lost(0) -> [];
lost(N) -> [#{kind=>overflow,payload=>{dropped,[N]},extra=>#{ref=>os:type()}}].
