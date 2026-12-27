-module(spawn_cost).
-export([spawn0/0,spawn1/1,spawn2/2,spawn3/3,spawn4/4,loop/0,run/1]).

run(Case) ->
    register(spawn_cost,self()),
    Me = self(),
    P=case Case of
          zero -> spawn(?MODULE,spawn0,[]);
          lit -> spawn(?MODULE,spawn1,[constant]);
          one -> spawn(?MODULE,spawn1,[Me]);
          two -> spawn(?MODULE,spawn2,[Me,Me]);
          tail -> spawn(?MODULE,spawn2,[Me,constant]);
          three -> spawn(?MODULE,spawn3,[Me,Me,Me]);
          four -> spawn(?MODULE,spawn4,[Me,Me,Me,Me]);
          shared -> T={Me,a}, spawn(?MODULE,spawn2,[T,T]);
          tuple -> T={Me,a}, spawn(?MODULE,spawn1,[T]);
          list -> spawn(?MODULE,spawn1,[[Me,Me]]);
          same -> spawn(?MODULE,spawn2,[Me,same]);
          distinct -> spawn(?MODULE,spawn2,[Me,distinct]);
          tags -> spawn(?MODULE,spawn2,[Me,tags])
      end,
    M=monitor(process,P),
    try
        receive ready -> ok after 3000 -> exit(no_worker) end,
        A=take(P),
        P ! gc,
        receive ready -> ok after 3000 -> exit(no_collector) end,
        B=take(P), {A,B}
    after P ! stop, receive {'DOWN',M,process,P,_} -> unregister(spawn_cost) after 3000 -> exit(not_down) end end.

take(P) ->
    {garbage_collection_info,[_,_,_,{recent_size,R},{stack_size,S},{old_heap_size,O},{heap_size,H}|_]} = process_info(P,garbage_collection_info),
    {H,S,R,O}.

spawn0() -> loop().
spawn1(_) -> loop().
spawn2(_,tags) -> put(key,value),put('$process_label',observer), loop();
spawn2(_,same) -> put(1,value),put(9,observer), loop();
spawn2(_,distinct) -> put(1,value),put(2,observer), loop();
spawn2(_,_) -> loop().
spawn3(_,_,_) -> loop().
spawn4(_,_,_,_) -> loop().
loop() ->
    spawn_cost ! ready,
    receive stop -> ok; gc -> garbage_collect(), loop() end.
