#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).
-include("core_fixtures.hrl").

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    erlang:system_flag(backtrace_depth,32),
    Nodes = samples() ++ scoped(),
    Cases = lists:append([ordinary(N) || N <- Nodes]) ++
            lists:append([faults(N) || N <- invalid()]) ++
            callback_errors() ++ large_inputs(Directory) ++ perturbations(),
    capture(Directory,cerl_trees,Cases),
    capture(Directory,cerl_clauses,clause_cases(Directory)).

capture(Directory,Module,Cases) ->
    Exports = lists:sort([{F,A} || {F,A} <- Module:module_info(exports), F =/= module_info]),
    {ok,{Module,[{imports,Imports}]}} = beam_lib:chunks(code:which(Module),[imports]),
    {ok,Image} = file:read_file(code:which(Module)),
    Digest = binary_to_list(binary:encode_hex(crypto:hash(sha256,Image))),
    Observations = [observe(Module,F,Args) || {F,Args} <- Cases],
    Successful = lists:usort([{F,length(Args)} || {F,Args,{value,_},_} <- Observations]),
    [] = Exports -- Successful,
    Exports = Successful,
    Path = filename:join(Directory,atom_to_list(Module)++".etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({Module,Exports,Imports,Observations,Digest},[{minor_version,2}])),
    Failures = [ok || {_,_,{exception,_,_,_},_} <- Observations],
    Effects = [ok || {_,_,_,[_|_]} <- Observations],
    io:format("~p ~p MFAs ~p imports ~p cases ~p exceptions ~p callback traces~n",
              [Module,length(Exports),length(Imports),length(Cases),length(Failures),length(Effects)]).

observe(Module,F,Args) ->
    put(events,[]),
    Actual = [argument(A) || A <- Args],
    Result = try apply(Module,F,Actual) of
        Value -> {value,Value}
    catch Class:Reason:Trace ->
        Guest = lists:takewhile(fun({M,Fn,_,_}) -> {M,Fn} =/= {?MODULE,observe} end,Trace),
        Frames = [Entry || {M,_,_,_}=Entry <- Guest, M =/= ?MODULE],
        {exception,Class,view(Reason),view(Frames)}
    end,
    {F,Args,Result,lists:reverse(erase(events))}.

view(F) when is_function(F) -> {function,element(2,erlang:fun_info(F,arity))};
view(T) when is_tuple(T) -> list_to_tuple([view(E) || E <- tuple_to_list(T)]);
view([H|T]) -> [view(H)|view(T)];
view(T) -> T.

one(Op) -> {callback,Op,1}.
two(Op) -> {callback,Op,2}.

argument({callback,Op,1}) -> fun(N) -> event(Op,N,[],1) end;
argument({callback,Op,2}) -> fun(N,S) -> event(Op,N,S,2) end;
argument(A) -> A.

event(Op,N,S,A) ->
    Events = get(events),
    put(events,[{Op,N,S}|Events]),
    case Op of
        throw -> throw(marker);
        abort when length(Events) =:= 1 -> erlang:error(marker);
        abort when A =:= 1 -> N;
        abort -> S;
        identity -> N;
        rename -> case cerl:is_c_var(N) of true -> cerl:set_ann(N,[renamed]); false -> N end;
        replace -> case cerl:is_c_int(N) of true -> cerl:c_var(4); false -> N end;
        count -> S+1;
        collect -> [N|S];
        pre_skip -> case cerl:is_c_var(N) of true -> skip; false -> {N,S+10} end;
        pre_replace -> case cerl:is_c_int(N) of true -> {cerl:c_var(4),S+10}; false -> {N,S+10} end;
        pre -> {N,S+10};
        post -> {N,S+1};
        bad_result -> bad
    end.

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

samples() ->
    [apply(cerl,F,A) || {F,A} <- shapes()] ++
    [cerl:ann_abstract(ann(),X) ||
        X <- [1.0,-1,{},[{a,2},b|tail],<<3:5>>,#{1=>integer,1.0=>float},[]]] ++
    [cerl:c_map([]),cerl:c_tuple([]),{c_opaque,[],body},cerl:ann_c_var([meta_var,x,meta_var],name)].


scoped() ->
    Vs = [v(),v2(),cerl:c_var(27),cerl:c_var(-1),cerl:c_var(1 bsl 90)],
    Inner = cerl:c_values(Vs),
    Guard = cerl:c_call(a(),a(),[v2()]),
    Alias = cerl:c_alias(v(),cerl:c_tuple([v2(),v()])),
    Map = cerl:c_map_pattern([cerl:c_map_pair_exact(v2(),v())]),
    Clause = cerl:c_clause([Alias,Map],Guard,Inner),
    Def = cerl:c_fun([v()],cerl:c_apply(fn(),[v2(),v()])),
    [Inner,Alias,Clause,Map,
     cerl:c_let([v(),v2()],Inner,cerl:c_fun([v()],Inner)),
     cerl:c_try(v2(),[v()],Inner,[v2()],Inner),
     cerl:c_letrec([{fn(),Def}],cerl:c_apply(fn(),[v()])),
     cerl:c_module(v(),[fn(),v2()],[{a(),Inner}],[{fn(),Def}]),
     cerl:c_module(v(),[v2()],[{v2(),Inner}],[]),
     cerl:c_bitstr(v(),v2(),cerl:c_var(100),cerl:c_var(101),cerl:c_var(102)),
     cerl:ann_c_record([],v2(),a(),[cerl:c_record_pair(cerl:c_var(28),v())]),
     cerl:c_primop(cerl:c_var(40),[v2()]),cerl:c_fun([v(),v()],v()),
     cerl:c_clause([v(),v2(),v()],Inner),cerl:c_case(v(),[Clause]),
     cerl:c_receive([Clause],v2(),Inner),
     cerl:ann_c_var([{label,17},x,{label,34}],a),
     cerl:ann_c_var([x,{label,17}],a),
     cerl:ann_c_tuple_skel([{label,7}],[v(),v2()]),
     cerl:ann_abstract([{label,15}],{[a,2|tail],{1,2},[]}),
     cerl:c_cons_skel(i(),cerl:c_cons_skel(a(),cerl:c_nil())),
     cerl:ann_c_map(ann(),v(),[cerl:c_map_pair(v2(),i())])].

ordinary(N) ->
    [{F,[N]} || F <- [size,depth,variables,free_variables,next_free_variable_name,label,get_label]] ++
    [{label,[N,101]},{label,[N,-2]},{map,[one(identity),N]},{map,[one(rename),N]},
     {map,[one(replace),N]},{fold,[two(count),3,N]},{fold,[two(collect),[],N]},
     {mapfold,[two(post),1,N]},{mapfold,[two(pre),two(post),2,N]},
     {mapfold,[two(pre_skip),two(post),0,N]},{mapfold,[two(pre_replace),two(post),0,N]}].

invalid() ->
    [bad,{}, {c_var,[]},{invalid,[],value},cerl:c_values(bad),cerl:c_values([v()|bad]),
     cerl:c_values([bad]),cerl:c_tuple_skel([i(),bad]),cerl:c_alias(v(),bad),
     cerl:c_alias(i(),i()),cerl:c_let([bad],i(),v()),cerl:c_fun([i()],v()),
     cerl:c_letrec([bad],i()),cerl:c_module(i(),[],[bad],defs()),
     cerl:c_module(i(),[],[],[{v(),i()},bad]),cerl:c_map_pattern([bad]),
     cerl:ann_c_var(bad,v),cerl:ann_c_var([tag|bad],v),cerl:c_record_pair(i(),bad),
     cerl:c_clause([bad],i()),cerl:c_cons_skel(i(),bad),cerl:c_call(i(),i(),[bad]),
     cerl:c_bitstr(bad,i(),i(),a(),i()),cerl:c_try(v(),[v()],i(),[i()],v())].

faults(N) ->
    [{F,[N]} || F <- [size,depth,variables,free_variables,next_free_variable_name,label,get_label]] ++
    [{map,[one(identity),N]},{fold,[two(count),0,N]},
     {mapfold,[two(post),0,N]},{mapfold,[two(pre),two(post),0,N]}].

callback_errors() ->
    Ns = [i(),v(),cerl:c_values([]),cerl:c_tuple_skel([i(),v()]),cerl:c_alias(v(),a()),
          cerl:c_cons_skel(v(),a()),cerl:c_letrec(defs(),v()),cerl:c_module(i(),[],defs())],
    lists:append([[{map,[bad,N]},{map,[two(count),N]},
        {map,[one(throw),N]},{map,[one(abort),N]},
        {fold,[bad,0,N]},{fold,[one(identity),0,N]},
        {fold,[two(throw),0,N]},{fold,[two(abort),0,N]},
        {mapfold,[bad,0,N]},{mapfold,[one(identity),0,N]},
        {mapfold,[two(bad_result),0,N]},
        {mapfold,[two(bad_result),two(post),0,N]},
        {mapfold,[two(throw),two(post),0,N]},{mapfold,[two(pre),two(throw),0,N]},
        {mapfold,[one(identity),two(post),0,N]},{mapfold,[bad,two(post),0,N]},
        {label,[N,bad]},{label,[N,0.5]}] || N <- Ns]).

large_inputs(Directory) ->
    Source = filename:join(Directory,"nif.erl"),
    {ok,Data} = file:read_file(Source),
    <<"9A89E1622BFDCB73675B8E7E61ECCC2035F5B83098E6451F39B93A22AA39E7B5">> =
        binary:encode_hex(crypto:hash(sha256,Data)),
    {ok,nif,Core} = compile:file(Source,[to_core,binary,deterministic,{d,'WITH_LOAD_NIF'}]),
    [{F,[N]} || N <- [Core,cerl:abstract(lists:seq(1,70))],
               F <- [size,depth,variables,free_variables,next_free_variable_name,label]].

%% Replace one field at a time, leaving the tag and tuple size intact.
%% Pair and list traversal must preserve the partial state at the fault.
perturbations() ->
    Nodes = lists:usort([apply(cerl,F,A) || {F,A} <- shapes()]),
    Changed = [setelement(Index,N,X) || N <- Nodes,
                Index <- lists:seq(2,tuple_size(N)), X <- replacements(element(Index,N),Index)],
    lists:append([faults(N) || N <- Changed]) ++
    lists:append([callback_walk(N) || N <- Nodes]) ++
    [{mapfold,[two(pre),two(bad_result),3,T]} || T <- Nodes].

replacements(_,2) -> [[ann|bad]];
replacements([_|_]=L,_) -> [L++[bad],L++tail];
replacements(_,_) -> [bad].

callback_walk(N) ->
    [{map,[one(abort),N]},{fold,[two(abort),3,N]},
     {mapfold,[two(pre),two(abort),0,N]},
     {mapfold,[two(abort),two(post),0,N]}].

clause_cases(Directory) ->
    Yes = cerl:c_atom(true),
    No = cerl:c_atom(false),
    Cons = cerl:c_cons_skel(v(),v2()),
    Pair = cerl:c_tuple([v(),v2()]),
    Alias = cerl:c_alias(v(),cerl:c_tuple([a(),v2()])),
    Map = cerl:c_map_pattern([cerl:c_map_pair_exact(a(),v2())]),
    Record = cerl:c_record(a(),[record_pair()]),
    Binary = cerl:c_binary([segment()]),
    Patterns = [i(),a(),cerl:c_int(1),cerl:c_float(1.0),cerl:c_float(-0.0),cerl:c_float(0.0),
                v(),v2(),fn(),cerl:c_nil(),Cons,Pair,Alias,Map,Record,Binary,
                cerl:c_alias(v(),cerl:c_alias(v2(),v())),cerl:c_tuple([Alias,Map,Record]),
                cerl:c_tuple_skel([]),cerl:c_tuple_skel([a(),i()]),cerl:abstract([1,2]),
                cerl:abstract({a,19}),cerl:abstract(#{a=>1}),cerl:abstract(<<3:3>>),
                cerl:c_values([v()]),cerl:c_call(a(),a(),[]),{c_opaque,[],opaque},bad],
    Args = Patterns ++ [any,cerl:abstract(<<>>),cerl:abstract([]),cerl:abstract({}),cerl:abstract([a|b]),
                        cerl:abstract([{a,b}|c]),cerl:c_fun([],a()),cerl:c_map(v(),[map_pair()])],
    Guards = [Yes,No,v(),i(),cerl:c_values([]),cerl:c_values([Yes]),cerl:c_values([Yes,No]),
              cerl:c_seq(v(),Yes),cerl:c_let([v()],No,Yes),cerl:c_letrec(defs(),No),
              cerl:c_try(Yes,[v()],No,[v2()],v()),cerl:c_call(a(),a(),[]),bad],
    Clauses = [cerl:c_clause(P,G,a()) || P <- [[],[v()],[v(),v2()],[Alias],[Map],[i()]], G <- Guards],
    Variable = cerl:c_clause([v()],a()),
    Literal = cerl:c_clause([i()],i()),
    Initial = [cerl:c_clause([P],G,a()) || P <- [v(),i(),Alias,Map,Record,Binary],G <- Guards],
    Series = [[C,Literal,Variable] || C <- Initial] ++
             [[Literal,C,Variable] || C <- Initial] ++
             [[C] || C <- Clauses] ++ [[],[Variable,bad],[bad],bad],
    {Expr,Native,Actual} = native_record(Directory),
    [{eval_guard,[G]} || G <- Args ++ Guards] ++
    [{is_catchall,[C]} || C <- Clauses ++ [bad,cerl:c_clause([v()|tail],i()),cerl:c_clause(bad,i())]] ++
    [{any_catchall,[Cs]} || Cs <- Series] ++
    [{reduce,[Cs]} || Cs <- Series] ++
    [{reduce,[Cs,Es]} || Cs <- Series,
                          Es <- [[i()],[v()],[a()],[any],[cerl:abstract({a,1})],[v(),v2()],bad]] ++
    [{match,[P,E]} || P <- Patterns, E <- Args] ++
    [{match_list,[Ps,Es]} || Ps <- [[],[v()],[Alias],[i(),v()],[v(),i()],[i(),Map,v()],[bad],
                                    [Alias,v(),bad],[Cons,v2()],[v()|tail],bad],
                             Es <- [[],[v()],[any],[a()],[v(),a()],[a(),i()],[v(),v(),v()],[any|tail],bad]] ++
    [{match,[P,E]} || P <- [cerl:c_tuple_skel(bad),cerl:c_tuple_skel([v()|bad]),cerl:c_tuple_skel([bad])],
                       E <- [any,v(),i(),cerl:c_tuple_skel(bad),cerl:c_tuple([i()])]] ++
    [{match,[Native,Expr]},{match,[Native,any]},{match,[Native,Map]},
     {match_list,[[Native],[Expr]]},{reduce,[Actual,[Expr]]},{reduce,[Actual]},
     {is_catchall,[hd(Actual)]},{any_catchall,[Actual]}].
