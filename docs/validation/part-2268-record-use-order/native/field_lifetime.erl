-module(field_lifetime).
-export([run/4,check/2,check_earlier/2]).
-record(task,{a,b,options}).
-record(store,{a,b,items,c,d}).
run(Job,Peer,Ref,St) ->
    Peer ! {started,Ref},
    Order = proplists:get_value(order,Job#task.options,default),
    effect(Job#task.a,Order,Job#task.b,Ref,Job#task.options),
    St#store{items=dict:store(Ref,Peer,St#store.items)}.
effect(A,O,B,R,L) -> put(saved,{A,O,B,R,L}).
check(K,S) when is_atom(K) ->
    lists:member(K,S#store.a) orelse
        check(atom_to_list(K),S);
check(K,S) ->
    lists:member(lists:reverse(K),S#store.b) orelse
        compare(lists:reverse(S#store.c),K).
compare(A,B) -> A =:= B.
check_earlier(K,S) -> lists:reverse(K),S#store.a.
