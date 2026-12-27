-module(info_identity).
-export([run/1]).

run(local) ->
    put(key, {make_ref(),1}),
    probe(self());
run(remote) ->
    Parent = self(),
    {P, M} = spawn_monitor(fun() ->
        put(key, {make_ref(),1}),
        Parent ! ready,
        receive stop -> ok end
    end),
    receive ready -> ok after 2000 -> exit(timeout) end,
    X = probe(P),
    P ! stop,
    receive {'DOWN',M,process,P,normal} -> X after 2000 -> exit(timeout) end.

probe(P) ->
    [A,B,C,D,E,F,G,H,I,J,K,L] = process_info(P,
        [heap_size,registered_name,magic_ref,binary,dictionary,{dictionary,key},
         registered_name,heap_size,magic_ref,dictionary,binary,{dictionary,key}]),
    true = garbage_collect(),
    {erts_debug:same(A,H),erts_debug:same(B,G),erts_debug:same(C,I),
     erts_debug:same(D,K),erts_debug:same(E,J),erts_debug:same(F,L),
     erts_debug:same(element(2,E),element(2,J)),
     erts_debug:same(element(2,F),element(2,L))}.
