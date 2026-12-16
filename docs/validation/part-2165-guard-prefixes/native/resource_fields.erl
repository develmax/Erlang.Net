-module(resource_fields).
-export([run/3,create/1,consume/2,close/1,name/1,dispatch/0,accept/2]).
-record(state,{unused,input,extra,second}).
run({message,_,{paint,_}},_,#state{input=I,second=J}) ->
    R=?MODULE:create(I),
    ?MODULE:consume(R,J),
    ?MODULE:close(R),
    done.
create(I) -> {resource,I}.
consume(R,J) -> put(seen,{R,J}).
close(R) -> put(closed,R).
name(main) -> base;
name(secondary) -> list_to_atom(atom_to_list(base)++"_copy").
dispatch() ->
    V=name(secondary),
    ?MODULE:accept({target,V},[V]).
accept(K,List) -> {K,List}.
