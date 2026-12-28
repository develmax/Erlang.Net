#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).
-define(G, '$graph').
-define(S, '$subgraph').
-define(C, '$condensation').

main([Output]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    ok = logger:set_primary_config(level, emergency),
    Scenarios = [automatic(),paths(),acyclic(),labels(),typed(),vertices(),tree(),traversals(),empty()]
        ++ [matrix(N) || N <- lists:seq(1,6)],
    Cases = [scenario(S) || S <- Scenarios],
    Exports = [{M,lists:sort([{F,A} || {F,A} <- M:module_info(exports),F=/=module_info])}
        || M <- [digraph,digraph_utils]],
    All = lists:sort([{M,F,A} || {M,Es} <- Exports, {F,A} <- Es]),
    All = lists:usort([{M,F,length(Args)} || {_,Rows} <- Cases, {M,F,Args,_,_} <- Rows]),
    Errors = [direct(M,F,A) || {M,F,A} <- invalid() ++ missing_tables()],
    io:format("~p signatures, ~p scenarios, ~p operations, ~p exceptions~n",
       [length(All),length(Cases),lists:sum([length(Rows) || {_,Rows} <- Cases]),length(Errors)]),
    file:write_file(Output,term_to_binary({Exports,Cases,Errors}),[exclusive]).

scenario({Name,Ops}) ->
    {Observed,_} = lists:mapfoldl(fun observe/2,#{},Ops),
    {Name,Observed}.

observe({M,F,Args,Mode},Graphs) ->
    Inputs = [maps:get(A,Graphs,A) || A <- Args],
    Value = apply(M,F,Inputs),
    {Result,Next} = case Mode of
        {store,Key} ->
            {digraph,V,E,N,Cyclic} = Value,
            3 = length(lists:usort([V,E,N])),
            { {Cyclic,[table(T) || T <- [V,E,N]]}, Graphs#{Key=>Value}};
        info ->
            [{cyclicity,Cycle},{memory,Words},{protection,Access}] = Value,
            [{digraph,V,E,N,_}] = Inputs,
            true = is_integer(Words) andalso Words > 0,
            Words = ets:info(V,memory) + ets:info(E,memory) + ets:info(N,memory),
            {{Cycle,Access,same_table_sum},Graphs};
        sort -> {lists:sort(Value),Graphs};
        raw -> {Value,Graphs}
    end,
    {{M,F,Args,Mode,Result},Next}.

table(T) ->
    true = is_reference(T),
    true = ets:info(T,owner) =:= self(),
    {ets:info(T,name),ets:info(T,type),ets:info(T,protection),ets:info(T,size)}.

%% Spawn the MFA directly. The DOWN reason contains the complete source stack
%% without an escript observer frame. Inputs here contain no session identities.
direct(M,F,Args) ->
    {Pid,Ref} = spawn_monitor(M,F,Args),
    receive
        {'DOWN',Ref,process,Pid,{Reason,[_|_]=Stack}} -> {M,F,Args,{error,Reason,Stack}};
        {'DOWN',Ref,process,Pid,Other} -> error({expected_exception,M,F,Args,Other})
    after 5000 -> error({timeout,M,F})
    end.

d(F,A) -> {digraph,F,[?G|A],raw}.
u(F,A) -> {digraph_utils,F,A,raw}.
new() -> {digraph,new,[],{store,?G}}.
new(Opts) -> {digraph,new,[Opts],{store,?G}}.
info(Key) -> {digraph,info,[Key],info}.
sort(F,Args) -> {digraph,F,Args,sort}.
del(Key) -> {digraph,delete,[Key],raw}.
add(Vs) -> [d(add_vertex,[V]) || V <- Vs].
edges(Pairs) -> [d(add_edge,[A,B]) || {A,B} <- Pairs].
algorithms() ->
    [u(F,[?G]) || F <- [components,strong_components,cyclic_strong_components,topsort,
        is_acyclic,arborescence_root,is_arborescence,is_tree,loop_vertices,preorder,postorder]].
adjacent(V) ->
    [d(F,[V]) || F <- [vertex,in_degree,out_degree,in_edges,out_edges,in_neighbours,out_neighbours]]
        ++ [case V of '_' -> sort(edges,[?G,V]); _ -> d(edges,[V]) end].
links(Vs) ->
    [u(F,[Vs,?G]) || F <- [reachable,reachable_neighbours,reaching,reaching_neighbours]].

automatic() ->
    {automatic,[new(),info(?G),d(add_vertex,[]),d(add_vertex,[]),
        d(add_edge,[absent,other]),d(add_edge,[['$v'|0],['$v'|1]]),
        d(edge,[['$e'|1]]),d(edge,[['$e'|0]]),d(no_vertices,[]),d(no_edges,[]),
        d(del_edge,[['$e'|1]]),d(del_vertices,[[['$v'|0],absent]]),d(no_vertices,[]),del(?G)]}.

paths() ->
    {paths,[new([cyclic])] ++ add([a,b,c,d]) ++ edges([{a,a},{a,b},{b,c},{c,a},{a,c},{a,b},{c,d}])
        ++ adjacent(a) ++ adjacent(absent)
        ++ [d(get_cycle,[a]),d(get_short_cycle,[a]),d(get_path,[a,d]),d(get_short_path,[a,d]),
            d(get_path,[d,a]),d(get_short_path,[d,a]),d(get_path,[a,a]),d(get_short_path,[a,a]),
            d(del_path,[a,d]),d(get_path,[a,d]),d(no_edges,[]),d(del_path,[a,d]),del(?G)]}.

acyclic() ->
    {acyclic,[new([acyclic,cyclic,protected,private]),info(?G)] ++ add([a,b,c])
        ++ [d(add_edge,[a,z]),d(add_edge,[a,a]),d(add_edge,[a,b,label]),d(add_edge,[b,c]),
            d(add_edge,[c,a]),d(add_edge,[c,b]),d(add_edge,[key,a,c,first]),
            d(add_edge,[key,a,c,second]),d(add_edge,[key,c,a,last]),d(edge,[key]),d(no_edges,[]),
            d(del_edges,[[key,unknown,key]]),d(del_vertex,[b]),d(no_edges,[]),d(no_vertices,[]),del(?G)]}.

labels() ->
    {labels,[new([private]),d(add_vertex,[a,{n,1}]),d(add_vertex,[a,#{label=>ok}]),
        d(add_vertex,[b,<<"b">>]),d(add_vertex,[c]),
        d(add_edge,[e,a,b,{label,true}]),d(add_edge,[f,b,c,x]),
        {digraph_utils,subgraph,[?G,[b,a,a,unknown]],{store,?S}},info(?S),
        {digraph,vertex,[?S,a],raw},{digraph,edge,[?S,e],raw},{digraph,edge,[?S,f],raw},del(?S),
        {digraph_utils,subgraph,[?G,[c,b,a],[{keep_labels,true},{keep_labels,false},
            {type,inherit},{type,[acyclic,protected]}]],{store,?S}},
        info(?S),{digraph,vertex,[?S,a],raw},{digraph,edge,[?S,e],raw},del(?S),
        {digraph_utils,condensation,[?G],{store,?C}},info(?C),
        sort(vertices,[?C]),{digraph,no_edges,[?C],raw},del(?C),del(?G)]}.

typed() ->
    {typed,[new()] ++ add([1,1.0,{a,1},[v],<<"v">>,#{v=>1}])
        ++ edges([{1,1.0},{1.0,{a,1}},{{a,1},[v]},{[v],<<"v">>},{<<"v">>,#{v=>1}}])
        ++ [d(no_vertices,[]),d(get_path,[1,#{v=>1}]),d(get_short_path,[1,#{v=>1}]),
            d(get_path,[1.0,1]),d(vertex,[1]),d(vertex,[1.0]),d(del_vertex,[1]),d(no_edges,[]),del(?G)]}.

vertices() ->
    {vertices,[new([private,protected,cyclic,acyclic]),info(?G)] ++ add(['_','$1',a,b,c])
        ++ edges([{'_',a},{b,'_'},{'$1',c},{b,a}])
        ++ [d(vertices,[]),sort(edges,[?G]),d(source_vertices,[]),d(sink_vertices,[])]
        ++ adjacent('_') ++ [d(del_vertex,['_']),d(no_edges,[]),del(?G)]}.

tree() ->
    {tree,[new()] ++ add([root,a,b,c]) ++ edges([{root,a},{root,b},{a,c}])
        ++ algorithms() ++ links([root,root,unknown]) ++ links([c,b]) ++ links([])
        ++ [d(del_edge,[['$e'|0]]),d(add_edge,[c,a])] ++ algorithms() ++ [del(?G)]}.

traversals() ->
    {traversals,[new()] ++ add([a,b,c,d,e]) ++ edges([{a,b},{b,c},{c,d},{d,e}])
        ++ algorithms() ++ add([0,1,2]) ++ edges([{0,1},{1,2},{2,0}]) ++ algorithms()
        ++ [{digraph_utils,condensation,[?G],{store,?C}},sort(vertices,[?C]),
            {digraph,no_edges,[?C],raw},del(?C)]
        ++ add([x,y,z]) ++ edges([{x,0},{y,1},{z,2}]) ++ algorithms() ++ links([0,1]) ++ [del(?G)]}.

empty() ->
    {empty,[new()] ++ algorithms() ++ links([unknown]) ++ [d(del_edges,[[]]),d(del_vertices,[[]]),del(?G)]}.

matrix(N) ->
    Vertices = lists:seq(1,N),
    Pairs = [{A,B} || A <- Vertices, B <- Vertices, (N+A*3+B*7) rem 4 < 2],
    {{matrix,N},[new()] ++ add(Vertices) ++ edges(Pairs) ++ algorithms() ++ links([1,N])
        ++ lists:append([adjacent(V) ++ [d(get_cycle,[V]),d(get_short_cycle,[V])] || V <- Vertices])
        ++ [d(F,[V,W]) || V <- Vertices, W <- Vertices, F <- [get_path,get_short_path]]
        ++ [d(del_vertices,[lists:seq(1,N div 2)]),d(no_edges,[]),d(no_vertices,[]),del(?G)]}.

invalid() ->
    D = digraph, U = digraph_utils,
    [{D,new,[X]} || X <- [bad,[public],[bad],[private|tail],{}]]
    ++ [{D,F,[bad]} || F <- [delete,info,add_vertex,no_vertices,vertices,source_vertices,sink_vertices,no_edges,edges]]
    ++ [{D,F,[bad,a]} || F <- [add_vertex,vertex,del_vertex,edge,del_edge,in_degree,out_degree,
        in_edges,out_edges,in_neighbours,out_neighbours,edges,get_cycle,get_short_cycle]]
    ++ [{D,F,[bad,a,b]} || F <- [add_vertex,add_edge,get_path,get_short_path,del_path]]
    ++ [{D,add_edge,[bad,a,b,label]},{D,add_edge,[bad,k,a,b,label]},
        {D,del_edges,[bad,[]]},{D,del_vertices,[bad,[]]},
        {D,info,[{digraph,v,e,n,bad}]},{D,edge,[{digraph,v,e,n,true},missing]}]
    ++ [{U,F,[bad]} || F <- [components,strong_components,cyclic_strong_components,topsort,
        is_acyclic,arborescence_root,is_arborescence,is_tree,loop_vertices,preorder,postorder,condensation]]
    ++ [{U,F,[bad,bad]} || F <- [reachable,reachable_neighbours,reaching,reaching_neighbours]]
    ++ [{U,subgraph,[bad,[],Options]} || Options <- [bad,[bad],[{keep_labels,bad}],[{type,bad}],[{type,[public]}]]].

missing_tables() ->
    G = {digraph,graph_vertices_not_present,graph_edges_not_present,graph_neighbours_not_present,true},
    D = digraph, U = digraph_utils,
    [{D,F,[G]} || F <- [delete,info,add_vertex,vertices,source_vertices,sink_vertices,edges]]
    ++ [{D,F,[G,a]} || F <- [add_vertex,vertex,del_vertex,edge,del_edge,in_degree,out_degree,
        in_edges,out_edges,in_neighbours,out_neighbours,edges,get_cycle,get_short_cycle]]
    ++ [{D,F,[G,a,b]} || F <- [add_vertex,add_edge,get_path,get_short_path,del_path]]
    ++ [{D,add_edge,[G,a,b,label]},{D,add_edge,[G,k,a,b,label]},
        {D,del_edges,[G,[e]]},{D,del_vertices,[G,[a]]}]
    ++ [{U,F,[G]} || F <- [components,strong_components,cyclic_strong_components,topsort,
        is_acyclic,arborescence_root,is_arborescence,is_tree,loop_vertices,preorder,postorder,condensation]]
    ++ [{U,subgraph,[G,[]]},{U,subgraph,[G,[a],[]]}].
