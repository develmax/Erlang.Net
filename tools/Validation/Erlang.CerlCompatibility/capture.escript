#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    erlang:system_flag(backtrace_depth,32),
    Exports = lists:sort([{F,A} || {F,A} <- cerl:module_info(exports), F =/= module_info]),
    267 = length(Exports),
    Nodes = samples(),
    Cases = constructors(Exports) ++
            [{F,[N]} || {F,1} <- Exports, N <- Nodes] ++
            lists:append([tree_cases(N) || N <- Nodes]) ++
            literals() ++ maps_and_patterns() ++ lists_and_data() ++ bitstrings() ++
            nested() ++ malformed() ++ [{F,lists:duplicate(A,bad)} || {F,A} <- Exports, A > 0],
    {ok,{cerl,[{imports,Imports}]}} = beam_lib:chunks(code:which(cerl),[imports]),
    {ok,Image} = file:read_file(code:which(cerl)),
    Digest = binary_to_list(binary:encode_hex(crypto:hash(sha256,Image))),
    Observations = [observe(F,Args) || {F,Args} <- Cases],
    Successful = lists:usort([{F,length(Args)} || {F,Args,{value,_}} <- Observations]),
    [] = Exports -- Successful,
    Exports = Successful,
    Path = filename:join(Directory,"cerl.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({cerl,Exports,Imports,Observations,Digest},[{minor_version,2}])),
    Failures = [ok || {_,_,{exception,_,_,_}} <- Observations],
    io:format("cerl ~p MFAs ~p imports ~p cases ~p exceptions~n",
              [length(Exports),length(Imports),length(Cases),length(Failures)]).

observe(F,Args) ->
    Result = try apply(cerl,F,Args) of
        Value -> {value,Value}
    catch Class:Reason:Trace ->
        Frames = lists:takewhile(fun({M,_,_,_}) -> M =/= ?MODULE end,Trace),
        {exception,Class,Reason,Frames}
    end,
    {F,Args,Result}.

ann() -> [compiler_generated,{line,17},{file,"sample.erl"}].
i() -> cerl:c_int(19).
a() -> cerl:c_atom(alpha).
v() -> cerl:c_var('X').
v2() -> cerl:c_var(2).
fn() -> cerl:c_fname(go,1).
fun_node() -> cerl:c_fun([v()],cerl:c_call(a(),a(),[v()])).
defs() -> [{fn(),fun_node()}].
cl() -> cerl:c_clause([v()],i()).
segment() -> cerl:c_bitstr(v(),i(),cerl:c_atom(integer),cerl:abstract([unsigned,big])).
record_pair() -> cerl:c_record_pair(a(),v()).
map_pair() -> cerl:c_map_pair_exact(a(),v()).

shapes() ->
    [{c_alias,[v(),i()]},{c_apply,[fn(),[v()]]},{c_binary,[[segment()]]},
     {c_bitstr,[v(),cerl:c_atom(binary),cerl:abstract([])]},
     {c_bitstr,[v(),i(),a(),i()]},{c_bitstr,[v(),i(),i(),a(),i()]},
     {c_call,[a(),a(),[v()]]},{c_case,[v(),[cl()]]},{c_catch,[v()]},
     {c_clause,[[v()],i()]},{c_clause,[[v()],a(),i()]},
     {c_cons,[v(),i()]},{c_cons_skel,[i(),a()]},
     {c_fun,[[v()],i()]},{c_let,[[v()],i(),v()]},{c_letrec,[defs(),v()]},
     {c_map,[[map_pair()]]},{c_map,[v(),[map_pair()]]},{c_map_pair,[a(),v()]},
     {c_map_pair_exact,[a(),i()]},{c_map_pattern,[[map_pair()]]},
     {c_module,[a(),[fn()],defs()]},{c_module,[a(),[fn()],[{a(),i()}],defs()]},
     {c_primop,[a(),[v()]]},{c_receive,[[cl()]]},{c_receive,[[cl()],i(),a()]},
     {c_record,[a(),[record_pair()]]},{c_record_pair,[a(),v()]},
     {c_seq,[i(),a()]},{c_try,[i(),[v()],v(),[v2()],i()]},{c_tuple,[[i(),v()]]},
     {c_tuple_skel,[[i(),a()]]},{c_values,[[i(),v()]]},{c_var,['X']},{c_fname,[go,1]},
     {abstract,[#{x=>42}]},{c_int,[33]},{c_float,[-0.0]},{c_atom,[alpha]},
     {c_char,[$A]},{c_string,["hello"]},{c_nil,[]}].

constructors(Exports) ->
    Cases = lists:append([[{F,Args},
        {list_to_atom("ann_"++atom_to_list(F)),[ann()|Args]},
        {list_to_atom("update_"++atom_to_list(F)),[cerl:set_ann(apply(cerl,F,Args),ann())|Args]}]
        || {F,Args} <- shapes()]),
    [{F,Args} || {F,Args} <- Cases, lists:member({F,length(Args)},Exports)] ++
    [{ann_c_map_pair,[ann(),cerl:c_atom(exact),a(),i()]},
     {update_c_map_pair,[map_pair(),cerl:c_atom(assoc),a(),v()]},
     {ann_c_record,[ann(),v(),a(),[record_pair()]]},
     {update_c_record,[cerl:c_record(a(),[]),v(),a(),[record_pair()]]},
     {update_c_fname,[fn(),new_name]}].

samples() ->
    [apply(cerl,F,A) || {F,A} <- shapes()] ++
    [cerl:ann_abstract(ann(),X) ||
        X <- [1.0,-1,{},[{a,2},b|tail],<<3:5>>,#{1=>integer,1.0=>float},[]]] ++
    [cerl:c_map([]),cerl:c_tuple([]),{c_opaque,[],body},cerl:ann_c_var([meta_var,x,meta_var],name)].

tree_cases(Node) ->
    A = ann(),
    Type = cerl:type(Node),
    Heads = [{copy_ann,[v(),Node]},{set_ann,[Node,A]},{add_ann,[A,Node]},
             {meta,[cerl:set_ann(Node,A)]},{update_tree,[Node,[]]}],
    case Type of
        opaque -> Heads;
        _ ->
            Groups = cerl:subtrees(Node),
            Heads ++ [{make_tree,[Type,Groups]},{ann_make_tree,[A,Type,Groups]},
                      {update_tree,[Node,Groups]},{update_tree,[v(),Type,Groups]},
                      {make_tree,[Type,[[bad]|Groups]]},{ann_make_tree,[A,Type,[[]]]}]
    end.

literals() ->
    Codes = lists:seq(-2,257) ++ [16#20AC,16#1F64F,16#10FFFF,16#110000,1 bsl 70],
    [{F,[cerl:c_int(C)]} || C <- Codes, F <- [char_lit,is_c_char,is_print_char,int_lit]] ++
    [{F,[cerl:c_string(Cs)]} ||
        Cs <- [Codes,"a\t\"\\\n",[16#20AC,16#1F64F],[1,2|tail],[12,bad],[bad],[],[0,8,127,128]],
        F <- [string_lit,is_c_string,is_print_string]] ++
    [{F,[cerl:c_atom(N)]} || N <- ['an atom','a\'b','',list_to_atom([16#1F64F,16#20AC])],
        F <- [atom_name,atom_lit]] ++
    [{F,[L]} || L <- ["an atom",[16#20AC],[],[-1],[16#D800],[1|tail],lists:duplicate(256,$a)],
        F <- [c_atom]] ++
    [{ann_c_atom,[ann(),L]} || L <- ["ok",[16#20AC],[1|tail],lists:duplicate(255,$a)]] ++
    [{float_lit,[cerl:c_float(N)]} || N <- [-0.0,0.0,1.0,3.141592653589793,1.0e-300,1.0e200]] ++
    [{is_literal_term,[T]} || T <- [fun erlang:length/1,fun(X) -> X end,
        {a,[1|b],#{<<1:1>>=>1.0}},[fun erlang:exit/2|tail],{fun() -> ok end},
        #{fun(X) -> X end=>true},<<7:3>>,[],1 bsl 100]] ++
    [{unfold_literal,[cerl:ann_abstract(ann(),T)]} || T <- [{a,{{b},[1,2|x]}},[1,2,3],#{},-0.0]].

maps_and_patterns() ->
    Lit = cerl:abstract(#{1=>integer,1.0=>float}),
    Assoc = cerl:c_map_pair(i(),a()),
    Update = cerl:c_map_pair_exact(i(),i()),
    Missing = cerl:c_map_pair_exact(a(),i()),
    Pairs = [[Assoc,Update],[Update,Assoc],[Assoc,Missing],[Assoc,map_pair()],[map_pair(),bad],
             [cerl:c_map_pair_exact(cerl:c_int(1),i())],[Assoc|tail],[],[bad],bad],
    [{c_map,[Arg,Es]} || Arg <- [Lit,v(),a()], Es <- Pairs] ++
    [{update_c_map,[Arg,Lit,Es]} || Arg <- [cerl:c_map_pattern([]),cerl:c_map(v(),[]),Lit], Es <- Pairs] ++
    [{map_es,[cerl:ann_abstract(ann(),maps:from_list([{I,{I,I}} || I <- lists:seq(1,N)]))]}
        || N <- [0,1,32,33,128]] ++
    [{make_tree,[map,[[v()],[Assoc,Update]]]},
     {make_tree,[map,[[Lit],[Update]]]},
     {pat_list_vars,[[v(),v2(),cerl:c_alias(fn(),v()),v()]]},
     {pat_vars,[cerl:c_binary([cerl:c_bitstr(v(),v2(),v2(),v2(),v2())])]},
     {pat_vars,[cerl:c_map_pattern([cerl:c_map_pair(v(),v2()),cerl:c_map_pair_exact(fn(),v())])]},
     {pat_vars,[cerl:c_record(v(),[cerl:c_record_pair(v2(),fn())])]},
     {pat_vars,[cerl:c_cons_skel(v(),cerl:c_cons_skel(v2(),fn()))]},
     {clause_vars,[cerl:c_clause([cerl:c_alias(v2(),v()),cerl:c_tuple([v2(),v()])],i())]}].

lists_and_data() ->
    Inputs = [[],[a()],[i(),a()],[v(),i(),a()],[a(),v(),i()],[a()|bad],tail],
    lists:append([[{make_list,[L]},{make_list,[L,T]},{ann_make_list,[ann(),L]},
                   {ann_make_list,[ann(),L,T]},{update_list,[v(),L]},{update_list,[v(),L,T]}]
                  || L <- Inputs, T <- [none,v(),i(),cerl:c_nil()]]) ++
    lists:append([[{make_data,[K,L]},{make_data_skel,[K,L]},
                   {ann_make_data,[ann(),K,L]},{ann_make_data_skel,[ann(),K,L]},
                   {update_data,[v(),K,L]},{update_data_skel,[v(),K,L]}]
                  || L <- Inputs, K <- [{atomic,a},cons,tuple,bad]]) ++
    [{F,[N]} || N <- [cerl:make_list([v(),a(),i()]),cerl:make_list([i(),v(),a()],v2()),
        cerl:ann_c_cons_skel(ann(),v(),cerl:ann_c_cons_skel(ann(),a(),v2())),
        cerl:c_cons_skel(i(),cerl:c_cons_skel(a(),cerl:c_nil())),
        cerl:c_tuple_skel([cerl:c_cons_skel(i(),a()),cerl:c_tuple_skel([i()])])],
      F <- [list_length,list_elements,fold_literal,meta,unfold_literal,data_es,pat_vars]].

bitstrings() ->
    [{bitstr_bitsize,[cerl:c_bitstr(i(),S,U,T,i())]} ||
     S <- [cerl:c_int(0),cerl:c_int(-1),i(),cerl:c_atom(undefined),cerl:c_atom(all),v()],
     U <- [i(),cerl:c_float(1.25),v(),a()],
     T <- [v(),a(),cerl:c_atom(binary),cerl:c_atom(utf8),cerl:c_atom(utf16),cerl:c_atom(utf32)]].

malformed() ->
    [{F,[N]} || F <- [meta,subtrees,fold_literal,pat_vars,list_elements,list_length,case_arity,module_vars,letrec_vars],
        N <- [cerl:c_case(a(),[]),cerl:c_case(a(),[bad]),cerl:c_case(a(),[cerl:c_clause(bad,i())]),
              cerl:c_module(a(),[],[bad]),cerl:c_module(a(),[],[bad],[]),
              cerl:c_module(a(),[],[{a(),bad}],[]),cerl:c_letrec([bad],a()),
              cerl:c_binary([bad]),cerl:c_map_pattern([bad]),cerl:c_alias(v(),bad),
              cerl:c_cons_skel(bad,a()),cerl:c_cons_skel(a(),bad),cerl:c_cons_skel(i(),cerl:abstract([a,b|tail])),
              cerl:c_tuple_skel([i(),a(),bad]),cerl:c_tuple_skel([i(),i()|tail]),cerl:c_values(bad),
              cerl:ann_c_var([x|bad],name),cerl:ann_c_var([meta_var|bad],name),
              cerl:c_tuple_skel(bad),cerl:c_tuple_skel([i()|bad]),cerl:c_tuple_skel([bad]),
              cerl:c_tuple_skel([i(),cerl:c_cons_skel(a(),bad)])]] ++
    [{make_tree,[letrec,[X,[i()]]]} || X <- [[i()],[i(),i(),i()],[i(),a()|tail],bad]] ++
    [{get_ann,[{x,y}]},{set_ann,[{x,y},zz]},{copy_ann,[v(),bad]},{update_tree,[{x,y},[]]},
     {add_ann,[bad,v()]},{ann_c_char,[ann(),bad]},{c_char,[-1]},
     {c_tuple,[[i()|bad]]},{update_c_tuple,[v(),[i()|tail]]},
     {pat_list_vars,[[v(),bad]]},{pat_list_vars,[[v()|tail]]}].

%% Deterministic nested trees exercise source continuations at reused call
%% sites and the difference between declaration patterns and record reads.
nested() ->
    Seeds = [bad,{c_var,[]},{invalid,annotation,x},a(),v(),cerl:c_tuple_skel(bad),
             cerl:ann_c_var([bad|tail],v),cerl:c_record(a(),[record_pair()])],
    Trees = [wrap(I,4,lists:nth(1+I rem length(Seeds),Seeds)) || I <- lists:seq(1,240)],
    [{F,[T]} || T <- Trees, F <- [fold_literal,meta,pat_vars,subtrees,type]] ++
    [{F,[T]} || F <- [fold_literal,meta],
                T <- [cerl:c_tuple_skel([cerl:c_tuple_skel([bad])]),
                      cerl:c_tuple_skel([cerl:c_tuple_skel([i(),bad])]),
                      cerl:c_tuple_skel([cerl:c_values([bad])]),
                      cerl:c_alias(v(),cerl:c_alias(bad,a())),
                      cerl:c_alias(cerl:c_alias(bad,a()),a())]] ++
    [{meta,[cerl:ann_c_letrec([tag],[{v(),i()},{a(),T}],v())]} || T <- Trees] ++
    [{F,[T]} || T <- [cerl:ann_c_var([meta_var|tail],a),cerl:ann_c_var([first,meta_var|tail],a),
                       cerl:c_values([a(),i(),v()|bad]),cerl:c_binary([v(),v()|bad]),
                       cerl:c_module(a(),[fn()],[{v(),a()},bad],defs()),cerl:c_letrec([{v(),a()}|tail],i()),
                       cerl:ann_c_map([a],a(),bad),cerl:c_map_pattern([cerl:c_map_pair(i(),bad)]),
                       cerl:ann_c_tuple_skel([foo],[i(),a(),v(),bad])],
                F <- [meta,fold_literal,subtrees,pat_vars,module_vars,letrec_vars]] ++
    [{make_tree,[module,[[i()],[],A,B]]} || A <- [[],bad,[i()],[i(),v()],[i(),v()|bad]],
                                            B <- [[],[i()],[i(),a()|bad],[i(),a(),v()]]] ++
    [{F,[cerl:ann_abstract(ann(),Map)]} ||
        Map <- [#{foo=>a,bar=>b,1=>1,1.0=>2,-0.0=>z,0.0=>p,<<1:3>>=>[]},
                maps:from_list([{K,K} || K <- lists:seq(-99,76)]), #{{x,y}=>[a|b],#{}=>ok}],
        F <- [map_es,map_arg,is_literal_term]].

wrap(_,0,N) -> N;
wrap(I,D,N) ->
    A = case I rem 4 of 0 -> [ann]; _ -> [] end,
    T = case (I + 13*D) rem 12 of
        0 -> cerl:ann_c_cons_skel(A,N,v());
        1 -> cerl:ann_c_cons_skel(A,v(),N);
        2 -> cerl:ann_c_tuple_skel(A,[N]);
        3 -> cerl:ann_c_tuple_skel(A,[i(),a(),N]);
        4 -> cerl:ann_c_alias(A,v(),N);
        5 -> cerl:ann_c_letrec(A,[{v(),N}],a());
        6 -> cerl:ann_c_binary(A,[i(),N]);
        7 -> cerl:ann_c_bitstr(A,N,i(),i(),a(),a());
        8 -> cerl:ann_c_fun(A,[v()],N);
        9 -> cerl:ann_c_values(A,[v(),i(),N]);
        10 -> cerl:ann_c_clause(A,[N],a(),a());
        11 -> cerl:ann_c_call(A,a(),a(),[N])
    end,
    wrap(I div 3,D-1,T).
