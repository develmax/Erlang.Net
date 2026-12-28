%% Pure persistent graph operations. Inputs and expected values are the
%% original OTP terms, including edge order and shared label shapes.
graph_cases(M) ->
    %% Flat atom maps use atom-table ordinals. Check the oracle's
    %% registration order independently before capturing graph results.
    [c,b,a,d,e] = maps:keys(#{a => 0,b => 0,c => 0,d => 0,e => 0}),
    graph_inputs(M).

graph_inputs(M) ->
    Build = fun(Options,Vertices,Edges) ->
        G0 = lists:foldl(fun(V,Acc) -> M:add_vertex(Acc,V,{vertex,V}) end,M:new(Options),Vertices),
        lists:foldl(fun({A,B,L},Acc) -> M:add_edge(Acc,A,B,L) end,G0,Edges)
    end,
    Nodes = [a,b,c,d,e],
    Diamond = [{a,b,left},{a,c,right},{b,d,merge},{c,d,merge}],
    Tree = Build([acyclic],Nodes,[{a,b,left},{a,c,right},{b,d,left},{b,e,right}]),
    Dag = Build([acyclic],Nodes,Diamond),
    Cycle = Build([],Nodes,Diamond ++ [{d,a,back},{e,e,loop}]),
    Parallel = Build([],Nodes,[{a,b,x},{a,b,y},{a,b,x},{b,a,back},{c,d,forward}]),
    Mixed = Build([],[1,1.0,{a,1},<<2>>,a],[{1,{a,1},3},{1.0,a,-1},{a,<<2>>,[]}]),
    Graphs = [M:new(),Build([],Nodes,[]),Tree,Dag,Cycle,Parallel,Mixed],
    Starts = [[],[a],[c,a,b],[e,e],[absent]],
    Vertices = [a,d,absent,1,1.0],
    Pairs = [{a,b},{b,d},{a,d},{d,a},{e,e},{a,absent},{absent,e}],
    Labels = [{a,b,x},{a,b,left},{e,e,loop},{absent,e,[]}],
    Constructors = [{new,[]}] ++ [{new,[Opts]} || Opts <- [[],[cyclic],[acyclic],[cyclic,acyclic],
        [acyclic,cyclic],[unknown],[acyclic|bad],bad,{},<<>>,1]],
    Unary = [info,vertices,vertices_with_labels,no_vertices,no_edges,edges,add_vertex,components,
             strong_components,cyclic_strong_components,condensation,is_acyclic,is_arborescence,
             arborescence_root,is_tree,loop_vertices,roots,source_vertices,sink_vertices,topsort,
             preorder,postorder,reverse_postorder],
    Read = [vertex,has_vertex,in_degree,in_edges,in_neighbours,out_degree,out_edges,out_neighbours,
            edges,get_cycle,get_short_cycle,add_vertex,del_vertex],
    Traverse = [preorder,postorder,reverse_postorder,reachable,reachable_via_neighbours,
                reaching,reaching_via_neighbours,subgraph,del_vertices],
    Between = [edges,has_path,has_edge,get_path,get_short_path,del_edges,del_path,add_edge],
    Cases = Constructors ++ [{F,[G]} || G <- Graphs,F <- Unary] ++
        [{F,[G,V]} || G <- Graphs,F <- Read,V <- Vertices] ++
        [{vertex,[G,V,default]} || G <- Graphs,V <- Vertices] ++
        [{add_vertex,[G,V,#{label => V}]} || G <- Graphs,V <- Vertices] ++
        [{F,[G,Xs]} || G <- Graphs,F <- Traverse,Xs <- Starts] ++
        [{F,[G,A,B]} || G <- Graphs,F <- Between,{A,B} <- Pairs] ++
        [{add_edge,[G,A,B,{colour,red}]} || G <- Graphs,{A,B} <- Pairs] ++
        [{F,[G,E]} || G <- Graphs,F <- [del_edge,has_edge],E <- Labels] ++
        [{del_edges,[G,Es]} || G <- Graphs,Es <- [[],Labels]] ++
        [{subgraph,[G,Xs,Opts]} || G <- [Dag,Parallel],Xs <- Starts,
            Opts <- [[],[{type,inherit}],[{keep_labels,false}],[{type,[cyclic]},{keep_labels,true}],
                     [{type,[unexpected]}],[{type,invalid}],[{keep_labels,2}],[bad],bad]] ++
        [{F,[bad]} || F <- [info,vertices,vertices_with_labels,no_vertices,no_edges,edges,add_vertex]] ++
        [{F,[bad,a]} || F <- Read] ++
        [{F,[Dag,bad]} || F <- [has_edge,del_edge,del_edges,reachable,reaching]] ++
        [{F,[Dag,a]} || F <- [del_vertices]] ++
        [{fold_vertices,[Dag,bad,#{}]}],
    %% Use an explicit public map operation. No callable fun is decoded
    %% from the capture or accepted by the runtime's ordinary ETF surface.
    Folds = [{graph_fold,M,fold_vertices,[G,{maps,put,3},Initial],
              call(M,fold_vertices,[G,fun maps:put/3,Initial])}
             || G <- Graphs,Initial <- [#{},#{preserved => true}]],
    library_calls(M,Cases) ++ Folds.
