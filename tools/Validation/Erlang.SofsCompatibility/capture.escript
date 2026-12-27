#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    erlang:system_flag(backtrace_depth,32),
    Exports = lists:sort([{F,A} || {F,A} <- sofs:module_info(exports), F =/= module_info]),
    Cases = constructors() ++ basics() ++ relations() ++ products() ++ projections() ++
            families() ++ callbacks() ++ graphs() ++ histories() ++ malformed_external() ++
            [{F,lists:duplicate(A,bad)} || {F,A} <- Exports, A > 0],
    Exports = lists:usort([{F,length(Args)} || {F,Args} <- Cases]),
    {ok,{sofs,[{imports,Imports}]}} = beam_lib:chunks(code:which(sofs),[imports]),
    {ok,Image} = file:read_file(code:which(sofs)),
    Digest = binary_to_list(binary:encode_hex(crypto:hash(sha256,Image))),
    Observations = [observe(F,Args) || {F,Args} <- Cases],
    Path = filename:join(Directory,"sofs.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({sofs,Exports,Imports,Observations,Digest},[{minor_version,2}])),
    Failures = [ok || {_,_,{exception,_,_,_},_} <- Observations],
    Effects = [ok || {_,_,_,[_|_]} <- Observations],
    io:format("sofs ~p MFAs ~p imports ~p cases ~p exceptions ~p with callbacks~n",
              [length(Exports),length(Imports),length(Cases),length(Failures),length(Effects)]).

observe(F,Args) ->
    put(events,[]),
    put(graphs,[]),
    IsGraph = F =:= family_to_digraph orelse F =:= digraph_to_family,
    Before = IsGraph andalso lists:sort(ets:all()),
    Actual = [argument(A) || A <- Args],
    Result = try apply(sofs,F,Actual) of
        G when F =:= family_to_digraph ->
            own(G),
            {value,graph_view(G)};
        Value ->
            {value,Value}
    catch Class:Reason:Trace ->
        {exception,Class,view(Reason),frames(Trace)}
    after
        [true = digraph:delete(H) || H <- erase(graphs)]
    end,
    Before = IsGraph andalso lists:sort(ets:all()),
    {F,Args,Result,lists:reverse(erase(events))}.

graph_view(G) ->
    Rows = [{V,lists:sort(digraph:out_neighbours(G,V))} || V <- lists:sort(digraph:vertices(G))],
    Edges = lists:sort([digraph:edge(G,E) || E <- digraph:edges(G)]),
    Info = lists:keydelete(memory,1,digraph:info(G)),
    {Rows,Edges,lists:sort(Info)}.

own(G) -> put(graphs,[G|get(graphs)]), G.

argument({graph,Vs,Edges}) ->
    G = own(digraph:new()),
    [digraph:add_vertex(G,V) || V <- Vs],
    [digraph:add_edge(G,X,Y) || {X,Y} <- Edges],
    G;
argument({external,Op}) -> {external,argument(Op)};
argument({callback,binary}) -> fun(A,B) -> {A,B} end;
argument({callback,Op}) -> fun(A) -> event(Op,A) end;
argument(Term) -> Term.

event(Op,Value) ->
    Events = get(events),
    put(events,[Value|Events]),
    case Op of
        identity -> Value;
        keep -> true;
        drop -> false;
        invalid -> unexpected;
        fail -> erlang:error(marker);
        late when length(Events) =:= 1 -> erlang:error(second);
        late -> Value;
        fourth when length(Events) =:= 3 -> erlang:error(fourth);
        fourth -> Value;
        split when Events =:= [] -> sofs:from_term(alpha);
        split -> sofs:set([beta]);
        singleton -> sofs:from_external([sofs:to_external(Value)],[atom]);
        first -> element(1,Value);
        second -> element(2,Value);
        reverse_pair -> {element(2,Value),element(1,Value)};
        duplicate -> {element(1,Value),element(1,Value)};
        type_error -> {};
        constant -> const
    end.

%% Preserve function names, locations, arity vs arguments and metadata.
%% A local fun identity cannot cross the two VMs. Record its arity.
view(F) when is_function(F) -> {function,element(2,erlang:fun_info(F,arity))};
view(T) when is_tuple(T) -> list_to_tuple([view(X) || X <- tuple_to_list(T)]);
view([H | T]) -> [view(H) | view(T)];
view(T) -> T.

frames(Trace) ->
    [{M,F,view(A),Location} || {M,F,A,Location} <- Trace,
         lists:member(M,[sofs,digraph,lists,queue,ets,erlang])].

constructors() ->
    Types = [atom,custom,'_',[],[atom],[n],['_'],[['_']],[[atom]],[a,b],
             {},{a},[{}],{a,b},[{a,b}],[{atom,'_'}],[{a,[b]}],
             [{a,['_']}],{[a],{b,[c]}},[1],1],
    Terms = [x,1,{},[],[3,2,2,1.0,1],[1,1.0,1],[[],[1,2,1]],[1,[]],
             [{a,1},{b,2}],[{b,[3,2,2]},{a,[]}],{[a,a],{b,[c,c]}},[{}],[a|bad]],
    Rows = [[],[a],[{a}],[{a,b}],[{a,b},{a,c}],[{a,b},{a,b}],
            [{1.0,b},{1,b}],[{1,[a,b]},{1.0,[b,a]}],[{a,[b]},{a,[c]}],
            [{a,[]},{b,[c,c]}],[{a,b,c}],[{a,b},{c}],[{a,b}|bad]],
    Empty = sofs:empty_set(), One = sofs:from_term(1), Two = sofs:from_term(2),
    A = sofs:set([1,2]), B = sofs:set([1,2],[custom]),
    [{empty_set,[]}] ++
    [{is_type,[T]} || T <- Types] ++
    [{F,[X]} || F <- [from_term,set], X <- Terms] ++
    [{F,[X,T]} || F <- [from_term,set], X <- Terms, T <- Types] ++
    [{from_external,[X,T]} || X <- [[b,a,b],{1,2}], T <- Types] ++
    [{from_sets,[X]} || X <- [[],{},[Empty],[Empty,A],[A,B],[One,Two],[One,A],
                             [One,Two,One],{One,A},{Empty,B},{bad},[One|bad]]] ++
    [{F,[X]} || F <- [relation,a_function,family], X <- Rows] ++
    [{F,[X,T]} || F <- [relation,a_function,family], X <- Rows,
                   T <- [1,2,0,-1,['_'],[atom],[{a,b}],[{a,[b]}],[{a,['_']}],[{atom,'_'}]]].

basics() ->
    E = sofs:empty_set(), Empty = sofs:set([]),
    A = sofs:set([1,2,3,4,1.0,a]), B = sofs:set([9,4.0,3.0,1.0,b]),
    C = sofs:set([1,2],[custom]), O = sofs:from_term(1), P = sofs:from_term({a,[c,b]}),
    D = sofs:from_term([[1,2,3],[2.0,3,4],[3.0,6]]), U = sofs:from_term([[]]),
    Q = sofs:set([#{a=>1},#{a=>1.0},1 bsl 200,<<1:1>>,<<2>>,[]]),
    Sets = [E,Empty,A,B,C,O,P,D,U,Q],
    [{F,[X]} || X <- Sets, F <- [to_external,type,to_sets,no_elements,is_set,
            is_sofs_set,is_empty_set,union,intersection,canonical_relation,partition]] ++
    [{F,[X,Y]} || {X,Y} <- [{E,A},{B,E},{A,B},{A,A},{C,A},{A,Empty},{E,E},
                              {P,A},{A,O},{O,P},{O,O},{D,U},{Q,Q}],
           F <- [union,intersection,difference,symdiff,symmetric_partition,
                 product,constant_function,is_equal,is_subset,is_disjoint]] ++
    [{product,[T]} || T <- [{},{A},{A,B},{A,E},{Empty,A},{A,C,E},
                    {A,A,Empty},{A,C,B},{O,A},{O,B,E},{bad},[A,B]]].

relations() ->
    E = sofs:empty_set(), S = sofs:set([a,c,d]), C = sofs:set([a],[custom]),
    R = sofs:relation([{a,b},{c,a},{c,c},{a,c},{d,c},{b,b}]),
    R2 = sofs:relation([{a,1},{b,1.0},{1.0,a},{1,b},{2.0,c}]),
    R3 = sofs:relation([{a,a},{a,b}],[{k,v}]),
    T = sofs:relation([{a,b,c}]), F = sofs:a_function([{a,b},{b,c}]),
    H = sofs:a_function([{a,a},{b,b},{c,c}]), G = sofs:a_function([{a,b},{b,b}]),
    Empty = sofs:relation([]),
    [{Fn,[X]} || X <- [E,S,R,R2,R3,T,F,G,Empty],Fn <- [rel2fam,relation_to_family,domain,range,field,
                    converse,strict_relation,weak_relation,is_a_function,inverse]] ++
    [{Fn,[X,Y]} || {X,Y} <- [{R,S},{R,C},{R,E},{R2,S},{R2,sofs:set([1])},{R3,S},
                 {T,S},{S,S},{E,R},{Empty,E}],Fn <- [image,inverse_image,restriction,drestriction]] ++
    [{extension,[X,Y,Z]} || {X,Y} <- [{E,E},{E,S},{R,S},{Empty,S},{R,C},{T,E}],
                                   Z <- [E,sofs:from_term(x),S,bad]] ++
    [{composite,[X,Y]} || X <- [E,F,G,H,R,R3,Empty,S], Y <- [E,H,G,F,Empty,R,S,R3]].

products() ->
    E = sofs:empty_set(), S = sofs:set([1,2]),
    A = sofs:relation([{a,1},{a,2},{b,2},{c,3}]),
    B = sofs:relation([{1,x},{1,y},{2,z},{3,z}]),
    C = sofs:relation([{1,a},{2,b}],[{k,v}]),
    D = sofs:relation([{{1,2},x},{{2,2},y}],[{{atom,atom},atom}]),
    T = sofs:relation([{a,1,k},{c,3,b},{c,3,d}]),
    Empty = sofs:relation([]),
    [{Op,[X,Y]} || Op <- [relative_product,relative_product1],
                   {X,Y} <- [{A,B},{A,A},{B,C},{C,C},{A,E},{E,B},{S,B},{A,S},{Empty,C}]] ++
    [{relative_product,[L]} || L <- [[],{},[A],{A},[A,A],{A,A,A},[E,A],[C,A],[A,S],[A,bad],[Empty,A]]] ++
    [{relative_product,[L,X]} || L <- [[A,A],{A,A},[E,A],[C,A],[],[A,bad]],X <- [D,C,E,S]] ++
    [{multiple_relative_product,[L,X]} || {L,X} <- [{{B,B},A},{{A,B},A},{{A,B,A},T},{{E,A},A},{{B,C},A},
                      {{E,E},E},{{C},A},{{A,bad},A},{{bad,A},A},{{A,A},S}]] ++
    [{join,[X,I,Y,J]} || {X,Y} <- [{A,B},{B,T},{A,E},{E,E},{A,C},{A,S},{B,Empty}],
                      {I,J} <- [{1,1},{2,1},{1,2},{2,2},{1,3},{-1,1},{1,4},{big,1}]].

projections() ->
    E = sofs:empty_set(), S = sofs:set([b,1]), Empty = sofs:relation([]),
    T = sofs:relation([{a,2,3},{a,1,4},{b,1,5},{c,2,5},{d,1.0,2},{e,2.0,6}]),
    C = sofs:relation([{a,1}],[{k,v}]),
    [{Fn,[I,X]} || Fn <- [partition,partition_family,projection,substitution],
                    X <- [E,S,Empty,T,C],I <- [0,1,2,3,4,1 bsl 70]] ++
    [{Fn,[I,X,U]} || Fn <- [partition,restriction,drestriction],I <- [1,2,3,4],
                         {X,U} <- [{E,S},{S,E},{T,S},{T,E},{C,S},{Empty,S},{T,sofs:set([])}]].

families() ->
    E = sofs:empty_set(), Empty = sofs:family([]), S = sofs:set([1,2]),
    F = sofs:family([{a,[1,2]},{c,[2,4]},{d,[]}]),
    G = sofs:family([{b,[3]},{c,[1,2.0,3]},{d,[4]}]),
    H = sofs:family([{a,[1]},{c,[2]}],[{k,[v]}]),
    N = sofs:from_term([{a,[[1,2],[2.0,3]]},{b,[[4]]}]),
    P = sofs:from_term([{a,[{1,2},{1,3}]},{b,[{3,4}]}]),
    Q = sofs:from_term([{a,[]},{b,[]}]),
    [{Fn,[X]} || Fn <- [fam2rel,family_to_relation,union_of_family,intersection_of_family,
                        family_domain,family_range,family_field,family_union,family_intersection],
                X <- [E,Empty,S,F,G,H,N,P,Q,sofs:from_term([{a,[[1]]},{b,[]}])]] ++
    [{Fn,[X,Y]} || Fn <- [family_union,family_intersection,family_difference],
                  {X,Y} <- [{E,E},{F,G},{G,F},{F,H},{H,E},{E,H},{F,Empty},{S,E},{P,Q},{F,bad}]].

callbacks() ->
    E = sofs:empty_set(), Empty = sofs:relation([]),
    A = sofs:set([1,2,3]), S = sofs:from_term([[1,2],[2],[3]]),
    R = sofs:relation([{a,3},{b,2},{b,1},{a,1}]),
    F = sofs:family([{a,[1,2]},{b,[3]},{d,[]}]),
    K = sofs:set([1,a]), C = sofs:set([a],[custom]),
    Fs = [{callback,Op} || Op <- [identity,keep,invalid,fail,late,split,singleton,binary]] ++
         [{external,{callback,Op}} || Op <- [identity,first,second,reverse_pair,duplicate,fail,
                                late,fourth,type_error,constant,binary]] ++ [{external,bad},bad],
    [{Fn,[Fun,X]} || Fun <- Fs,Fn <- [projection,substitution,partition_family,partition],
                      X <- [E,Empty,R,S,A]] ++
    [{Fn,[Fun,X,Key]} || Fun <- Fs,Fn <- [restriction,drestriction,partition],
                   {X,Key} <- [{R,K},{R,C},{R,E},{S,A},{E,K},{Empty,K}]] ++
    [{specification,[Fun,X]} || X <- [A,S,R,E], Fun <- [{callback,keep},{callback,drop},{callback,invalid},
                    {callback,fail},{external,{callback,drop}},{external,{callback,fail}},bad]] ++
    [{Fn,[Fun,X]} || Fn <- [family_specification,family_projection],
               X <- [F,E,A,sofs:family([])],Fun <- Fs].

graphs() ->
    Family = sofs:family([{a,[b,c]},{b,[d]},{d,[]}]),
    Cyclic = sofs:family([{a,[b]},{b,[c]},{c,[a]}]),
    Types = [[{key,[value]}],[{a,b}],bad,[{x,['_']}]],
    Inputs = [bad,{graph,[],[]},{graph,[a,b,c],[{a,b},{a,b},{b,a}]},{graph,[1,1.0],[]}],
    Families = [Family,Cyclic,sofs:empty_set(),sofs:family([]),sofs:set([a,b])],
    [{family_to_digraph,[X]} || X <- Families] ++
    [{family_to_digraph,[X,Options]} || X <- Families, Options <- [[],[acyclic],[private,cyclic],[bad],bad]] ++
    [{digraph_to_family,[G]} || G <- Inputs] ++
    [{digraph_to_family,[G,T]} || G <- Inputs, T <- Types].

%% Reproducible relations with equal numerical keys represented by different
%% integer and float terms. Compare the entire chosen term after each step.
numeric(N) ->
    I = N rem 7,
    case (N div 7) rem 2 of 0 -> I; _ -> I + 0.0 end.

histories() ->
    lists:append([history(I) || I <- lists:seq(1,24)]) ++
    [{is_type,[nested(atom,N)]} || N <- [1,4,16,32,64]] ++
    [{from_term,[nested(a,N)]} || N <- [1,4,16,32,64]] ++
    [{from_term,[nested(a,N),nested(atom,N)]} || N <- [1,4,16,32,64]].

nested(X,0) -> X;
nested(X,N) when N rem 2 =:= 0 -> nested({X,a},N-1);
nested(X,N) -> nested([X],N-1).

history(I) ->
    L = [{numeric(X*I+3),numeric(X*X+I*5+X)} || X <- lists:seq(0,I+5)],
    M = [{numeric(X*5+I),numeric(X*I+2)} || X <- lists:seq(0,2*I)],
    A = sofs:relation(L), B = sofs:relation(M),
    F = sofs:relation_to_family(A), G = sofs:relation_to_family(B),
    Sets = sofs:from_sets([sofs:domain(A),sofs:range(A),sofs:range(B),sofs:domain(B)]),
    Keys = sofs:set([numeric(I),numeric(I+2),numeric(I+4)]),
    [{relation,[L]}, {from_term,[M]}, {relation,[M,[{a,b}]]},
     {relative_product,[[A,B]]}, {relative_product,[{A,B,A}]},
     {multiple_relative_product,[{B,A},B]}, {multiple_relative_product,[{A,B},A]},
     {image,[A,Keys]}, {inverse_image,[B,Keys]}, {extension,[B,Keys,sofs:from_term(I)]},
     {family_to_relation,[F]}, {family_to_relation,[G]},
     {union_of_family,[F]}, {intersection_of_family,[G]},
     {union,[Sets]}, {intersection,[Sets]}, {partition,[Sets]}, {canonical_relation,[Sets]}] ++
    [{Op,[A,B]} || Op <- [union,intersection,difference,symdiff,symmetric_partition,
                           relative_product,relative_product1]] ++
    [{Op,[F,G]} || Op <- [family_union,family_intersection,family_difference]] ++
    [{Op,[A]} || Op <- [weak_relation,strict_relation,domain,range,field,converse,relation_to_family]] ++
    [{Op,[K,B]} || K <- [1,2], Op <- [projection,substitution,partition,partition_family]] ++
    [{Op,[2,B,Keys]} || Op <- [partition,restriction,drestriction]] ++
    [{join,[A,X,B,Y]} || X <- [1,2], Y <- [1,2]].

%% from_external/2 performs no checks. Observe the calls that actually
%% inspect the resulting payload, including failed list and tuple BIFs.
malformed_external() ->
    Rows = [{bad,[atom]},{[z,a|bad],[atom]},{[[]|bad],[[atom]]},{x,{a,b}},
            {{1,2,3},{a,b}},{{1},{a,b}},{{a},[atom]},{{a},{}},{bad,[['_']]}],
    [{F,[sofs:from_external(D,T)]} || {D,T} <- Rows,
         F <- [to_sets,no_elements,to_external,type,is_sofs_set,is_empty_set]].
