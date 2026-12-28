#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory, Module]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    {Mod, Cases} = case Module of
        "sets" -> {sets, sets_cases()};
        "dict" -> {dict, dict_cases()};
        "array" ->
            %% Preserve all library continuations when the oracle's callback
            %% frame would otherwise consume a slot at the default depth.
            erlang:system_flag(backtrace_depth,32),
            {array, array_cases()};
        "gb_sets" -> {gb_sets, gb_set_cases()};
        "gb_trees" -> {gb_trees, tree_cases()}
    end,
    Exports = lists:sort([{F,A} || {F,A} <- Mod:module_info(exports), F =/= module_info]),
    Exports = lists:usort([{F,length(Args)} || {F, Args} <- Cases]),
    {ok, {Mod, [{imports, Imports}]}} = beam_lib:chunks(code:which(Mod), [imports]),
    {ok,Image} = file:read_file(code:which(Mod)),
    Digest = binary_to_list(binary:encode_hex(crypto:hash(sha256,Image))),
    Observations = [observe(Mod, F, A) || {F,A} <- Cases],
    Path = filename:join(Directory, Module ++ ".etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path, term_to_binary({Mod, Exports, Imports, Observations, Digest}, [{minor_version,2}])),
    io:format("~p ~p MFAs ~p cases ~ts~n", [Mod,length(Exports),length(Observations),Path]).

observe(Mod, Function, Args) ->
    put(events, []),
    Actual = [argument(Arg) || Arg <- Args],
    Result = try apply(Mod, Function, Actual) of
                 Value -> {value,Value}
             catch Class:Reason:Trace ->
                 {exception,Class,reason_view(Reason),frames(Trace)}
             end,
    {Function,Args,Result,lists:reverse(erase(events))}.

%% Retain complete argument and location terms, including error_info.
%% Only local fun identity and the escript harness frames are non-portable.
frames(Trace) ->
    [{M,F,case A of N when is_integer(N) -> N; _ -> [argument_view(X) || X <- A] end,L}
     || {M,F,A,L} <- Trace, lists:member(M,[sets,dict,gb_trees,gb_sets,array,ordsets,orddict,maps,lists,proplists,erlang])].

argument_view(Fun) when is_function(Fun) -> {function,element(2,erlang:fun_info(Fun,arity))};
argument_view(Value) -> Value.

reason_view({badarity,{Fun,Args}}) -> {badarity,{argument_view(Fun),Args}};
reason_view(Reason) -> Reason.

argument({callback,1,Op}) -> fun(K) -> callback(Op,K,[]) end;
argument({callback,2,Op}) -> fun(K,V) -> callback(Op,K,[V]) end;
argument({callback,3,Op}) -> fun(K,V,A) -> callback(Op,K,[V,A]) end;
argument(Value) -> Value.

callback(Op, Key, Args) ->
    put(events, [Key|get(events)]),
    case {Op,Args} of
        {array_generate,[]} when Key =:= 0 -> done;
        {array_generate,[]} -> {{value,Key},Key - 1};
        {array_mapfold,[Value,Acc]} -> {{wrapped,Key,Value},[{Key,Value}|Acc]};
        {array_late,_} when Key =:= 123 -> throw(marker);
        {array_late,[]} -> {Key,Key + 1};
        {array_late,[Value,Acc]} -> {Value,Acc};
        {gather,[Acc]} -> [Key|Acc];
        {collect_pairs,[Value,Acc]} -> [{Key,Value}|Acc];
        {transform_pair,[Value]} -> {wrapped,Key,Value};
        {merge_pair,[Left,Right]} -> {Key,Left,Right};
        {raise_badarg,_} -> throw(badarg);
        {raise_late,_} when Key =:= 123 -> throw(marker);
        {raise_late,[Value]} -> Value;
        {raise_late,[]} -> true;
        {wrap,_} -> {wrapped,Key};
        {constant,_} -> fixed;
        {keep,_} -> true;
        {drop,_} -> false;
        {even,_} -> is_integer(Key) andalso Key rem 2 =:= 0;
        {remap,_} when is_integer(Key), Key rem 3 =:= 0 -> {true,{new,Key}};
        {remap,_} -> Key =/= 1;
        {invalid,_} -> unexpected;
        {raise,_} -> throw(marker)
    end.

sets_cases() ->
    V1 = [{version,1}],
    V2 = [{version,2}],
    Old = sets:from_list([1,2,3,4],V1),
    New = sets:from_list([2,3,4,5]),
    Custom = #{1=>x,2=>y,3=>z,4=>w},
    Bad = {set, odd_size,0,0,0,0,0,{},{}},
    Options = [[], V1, V2, [other|V1], [{version,1},{version,2}], [{version}],
               [{version,0,extra}], [version], [{version,3}], [{version,1.0}], [other|broken], bad],
    Base = [{new,[]},{from_list,[[]]},{from_list,[bad]},{from_list,[[one|bad]]},
            {from_list,[bad,V1]},{from_list,[[one|bad],V1]},
            {union,[[]]},{intersection,[[]]},{union,[[foo]]},{intersection,[[foo]]},
            {union,[[Old,New,Custom]]},{intersection,[[New,Old,Custom]]},
            {union,[bad]},{intersection,[bad]},
            {union,[[New|bad]]},{intersection,[[Old|bad]]},
            {union,[[New,Old|bad]]},{intersection,[[New,Old|bad]]},
            {is_set,[Bad]},{size,[Bad]},{is_empty,[Bad]},{is_set,[{set}]},
            {size,[bad]},{is_empty,[bad]},{to_list,[bad]},{is_set,[bad]},
            {is_element,[key,bad]},{add_element,[key,bad]},{del_element,[key,bad]},
            {is_subset,[#{},bad]},{is_subset,[Old,bad]},{is_subset,[bad,New]},
            {subtract,[bad,Old]},{subtract,[New,bad]},{subtract,[Old,bad]},
            {union,[[New,bad]]},{intersection,[[Old,New,bad]]},
            {union,[bad,New]},{intersection,[Old,bad]},{is_disjoint,[Old,bad]},{is_equal,[bad,Old]}],
    Exact = [0,0.0,-0.0,1,1.0,1 bsl 180,-(1 bsl 129),a,<<1,2,3>>,<<7:3>>,
             {a,1},[],[1,2], [3|tail],#{x=>[1]},#{1=>1,1.0=>2}],
    Base ++ [{new,[Opt]} || Opt <- Options] ++
        [{from_list,[[1,1,1.0],Opt]} || Opt <- Options] ++
        lists:append([set_cases(V,L) || V <- [V1,V2],
             L <- [[],[1],[1,2,1,3],[1,17,33,49],Exact,lists:seq(1,33),lists:seq(1,81),lists:seq(1,163)]]) ++
        lists:append([set_pairs(L,R) || L <- [Old,New,Custom,#{}],
                                       R <- [Old,New,Custom,#{},#{2=>q},#{2=>q,3=>z},#{1=>w,2=>q,3=>z,6=>v}]]) ++
        lists:append([set_boundary(N,V1) || N <- [79,80,81,82,159,160,161,320,321,1281,2561]]) ++
        lists:append([set_contract(N,V1) || N <- [81,160,161,321]]) ++
        lists:append([set_failures(Set) || Set <- [Old,New]]) ++
        [{from_list,[lists:seq(1, N)]} || N <- [31,32,33,63,64,65,255,256,257,1024]].

set_cases(Version, List) ->
    S = sets:from_list(List,Version),
    [{from_list,[List,Version]},{size,[S]},{is_empty,[S]},{is_set,[S]},{to_list,[S]},
     {add_element,[1,S]},{add_element,[missing,S]},{del_element,[1,S]},
     {del_element,[missing,S]},{is_element,[1,S]},{is_element,[1.0,S]},
     {is_element,[missing,S]},{map,[{callback,1,wrap},S]},{map,[{callback,1,constant},S]},
     {filter,[{callback,1,keep},S]},{filter,[{callback,1,even},S]},
     {filter,[{callback,1,drop},S]},{filtermap,[{callback,1,remap},S]},
     {fold,[{callback,2,gather},[],S]}].

set_pairs(L,R) ->
    [{Op,[L,R]} || Op <- [union,intersection,subtract,is_equal,is_subset,is_disjoint]].

set_boundary(N,Version) ->
    L = lists:seq(1,N),
    S = sets:from_list(L,Version),
    [{from_list,[L,Version]},{add_element,[N+1,S]},{add_element,[N,S]},
     {del_element,[N,S]},{filter,[{callback,1,drop},S]}].

set_contract(N,Version) ->
    S = sets:from_list(lists:seq(1,N),Version),
    Threshold = element(7,S),
    Low = lists:foldl(fun sets:del_element/2, S, lists:seq(Threshold+1,N)),
    [{del_element,[Threshold,Low]},{del_element,[nonexistent,Low]}].

set_failures(Set) ->
    [{fold,[bad,[],Set]},{fold,[{callback,1,keep},[],Set]},
     {map,[bad,Set]},{filter,[bad,Set]},{filtermap,[bad,Set]},
     {filter,[{callback,1,invalid},Set]},{filtermap,[{callback,1,invalid},Set]},
     {map,[{callback,1,raise},Set]},{fold,[{callback,2,raise},[],Set]},
     {filter,[{callback,1,raise},Set]},{filtermap,[{callback,1,raise},Set]}].

dict_cases() ->
    Exact = [0,0.0,-0.0,1,1.0,1 bsl 180,-(1 bsl 129),a,<<1,2,3>>,<<7:3>>,
             {a,1},[],[1,2], [3|tail],#{x=>[1]},#{1=>1,1.0=>2}],
    Empty = dict:new(),
    One = dict:from_list([{1,one}]),
    Zero = dict:from_list([{0,zero}]),
    BadSize = setelement(2,Empty,not_a_size),
    Numeric = dict:from_list([{1,10},{17,2.5},{2,1 bsl 190}]),
    Lists = dict:from_list([{1,[]},{17,[1,2]},{33,[head|tail]}]),
    Base = [{new,[]},{from_list,[bad]},{from_list,[[bad]]},{from_list,[[{a,b},bad]]},
            {from_list,[[{a,b}|broken]]},{from_list,[[{a,b,c}]]},{size,[BadSize]},
            {size,[setelement(2,Empty,-1)]},{is_empty,[BadSize]},
            {update_counter,[1,4,Numeric]},{update_counter,[1,0.25,Numeric]},
            {update_counter,[17,1.25,Numeric]},{update_counter,[2,1 bsl 225,Numeric]},
            {update_counter,[3,-1.5,Numeric]},{update_counter,[1,bad,Numeric]},
            {update_counter,[1,1,One]},{append,[1,atom,One]},
            {update_counter,[33,1,Lists]},
            {update,[33,bad,Lists]},{update,[33,bad,init,Lists]},
            {update,[49,bad,init,Lists]},
            {merge,[{callback,3,raise}, Lists,dict:from_list([{33,last}])]},
            {map,[{callback,2,raise_late},dict:from_list([{K,K} || K <- lists:seq(1,161)])]},
            {append_list,[1,[],One]},{append_list,[17,bare_tail,Lists]},
            {append,[33,bad,Lists]},{append_list,[33,[],Lists]},
            {update,[1,{callback,1,raise_badarg},One]},
            {update,[1,{callback,1,raise_badarg},default,One]},
            {update,[1,{callback,1,raise},One]},{update,[1,bad,One]},
            {update,[1,bad,default,One]},{update,[2,bad,One]},
            {update,[2,bad,default,One]},{update,[1,{callback,2,keep},One]},
            {merge,[bad,bad,Empty]},{merge,[bad,bad,One]},
            {merge,[bad,One,bad]},{merge,[bad,Empty,One]},{merge,[bad,One,Zero]},
            {merge,[bad,One,One]},{merge,[bad,One,Numeric]},
            {merge,[{callback,3,raise},Numeric,One]}],
    Groups = [[],[{1,a}],[{1,a},{17,b},{1,c},{33,d}],[{0,first},{16,second},{32,third}],
              [{K,{value,K}} || K <- Exact],
              [{K,K*K} || K <- lists:seq(1,81)],
              [{K,K*K} || K <- lists:seq(1,163)]],
    Base ++ lists:append([dict_group(Pairs) || Pairs <- Groups]) ++
        [{merge,[{callback,3,merge_pair},A,B]} || A <- [Empty,One,Numeric,Lists], B <- [Empty,One,Numeric,Lists]] ++
        lists:append([dict_failures(D) || D <- [Empty,One,Zero]]) ++
        lists:append([dict_boundary(N) || N <- [79,80,81,82,159,160,161,320,321,1281,2561]]) ++
        [{Op,[bad]} || Op <- [size,is_empty,to_list,fetch_keys]] ++
        [{Op,[key,bad]} || Op <- [is_key,fetch,find,erase,take]] ++
        [{Op,[key,1,bad]} || Op <- [store,append,append_list,update,update_counter]] ++
        [{Op,[bad,bad]} || Op <- [map,filter]] ++ [{fold,[bad,[],bad]}].

dict_group(Pairs) ->
    D = dict:from_list(Pairs),
    [{from_list,[Pairs]},{to_list,[D]},{size,[D]},{is_empty,[D]},{fetch_keys,[D]},
     {fold,[{callback,3,collect_pairs},[],D]},{map,[{callback,2,transform_pair},D]},
     {filter,[{callback,2,keep},D]},{filter,[{callback,2,even},D]},
     {filter,[{callback,2,drop},D]}] ++
        lists:append([[{Op,[Key,D]} || Op <- [is_key,find,fetch,erase,take]] ++
            [{store,[Key,changed,D]}, {append,[Key,changed,D]},
             {append_list,[Key,[changed,twice],D]},
             {update,[Key,{callback,1,wrap},D]},
             {update,[Key,{callback,1,wrap},initial,D]}] || Key <- [0,1,1.0,17,33,missing]]).

dict_boundary(N) ->
    List = [{K,K} || K <- lists:seq(1,N)],
    D = dict:from_list(List),
    Threshold = element(7,D),
    Low = lists:foldl(fun dict:erase/2,D,lists:seq(Threshold+1,N)),
    [{from_list,[List]},{store,[N+1,next,D]},{store,[N,last,D]},
     {erase,[Threshold,Low]},{take,[Threshold,Low]},
     {filter,[{callback,2,drop},D]}].

dict_failures(D) ->
    [{map,[bad,D]},{filter,[bad,D]},{fold,[bad,[],D]},
     {map,[{callback,1,wrap},D]},{filter,[{callback,2,invalid},D]},
     {map,[{callback,2,raise},D]},{filter,[{callback,2,raise},D]},
     {fold,[{callback,3,raise},[],D]}].

tree_cases() ->
    E = gb_trees:empty(),
    T = gb_trees:from_list([{K,K*K} || K <- lists:seq(1,5)]),
    Terms = [0,0.0,-0.0,1,1.0,1 bsl 140,-(1 bsl 120),a,<<1,2>>,<<7:3>>,{a,1},[],[1,2],[3|tail],#{x=>[1]}],
    Pairs = [{K,{val,K}} || K <- Terms],
    Base = [{empty,[]},{from_list,[bad]},{from_list,[[bad]]},{from_list,[[{a,v}|bad]]},
            {from_list,[[{k,v},bad]]},{from_orddict,[bad]},{from_orddict,[[bad]]},
            {from_orddict,[[{a,x},bad]]},{from_orddict,[[{a,x},{a,y}]]},
            {from_orddict,[[{b,x},{a,y}]]},{from_orddict,[[{1,x},{1.0,y}]]},
            {from_orddict,[[{a,y},{b,x},{a,z}]]},
            {from_orddict,[[{a,z},{b,x},{c,x},{d,x},{d,f},{e,y},{f,z}]]},
            {balance,[{2,nil}]},{balance,[{0,{1,val,nil,nil}}]},
            {next,[[]]},{next,[{bad,[]}]},{next,[{ordered,[bad]}]},
            {iterator,[E,bad]},{iterator_from,[1,T,bad]},
            {map,[bad,T]},{map,[{callback,1,wrap},T]},{map,[{callback,2,raise},T]},
            {map,[{callback,2,raise_late},gb_trees:from_list([{K,K} || K <- lists:seq(118,125)])]}],
    Bad = [{Op,[bad]} || Op <- [is_empty,size,balance,take_smallest,smallest,
              take_largest,largest,to_list,keys,values,iterator,next]] ++
          [{Op,[key,bad]} || Op <- [is_defined,lookup,get,delete,delete_any,take,take_any,smaller,larger,iterator_from]] ++
          [{Op,[key,value,bad]} || Op <- [insert,enter,update]] ++
          [{Op,[{-1,nil}]} || Op <- [size,balance,take_smallest,take_largest]],
    Base ++ Bad ++ tree_malformed() ++
        lists:append([tree_group(L) || L <- [[],[{1,a}],Pairs,lists:reverse(Pairs),
                      [{K,K} || K <- lists:seq(1,5)], [{K,K} || K <- lists:seq(1,16)]]]) ++
        lists:append([tree_steps(N) || N <- [0,1,2,3,4,5,6,7,8,9,10,12,15,16,17,31,32,33,63,64,65,127,128,129,255,256,257]]) ++
        lists:append([tree_iterator(gb_trees:iterator(T,Order)) || Order <- [ordered,reversed]]).

tree_malformed() ->
    Node = {1,val,nil,nil},
    Trees = [{1,broken},{2,{1,val,broken,nil}},{2,{1,val,nil,broken}},
             {0,Node},{1,nil},{bad,Node},{bad,nil},{1.0,Node},{-1,Node}],
    Checks = lists:append([
        [{Op,[T]} || Op <- [size,is_empty,balance,smallest,largest,take_smallest,take_largest,
                             to_list,keys,values,iterator]] ++
        [{Op,[Key,T]} || Op <- [delete,delete_any,take,take_any,is_defined,lookup,get,
                                 smaller,larger,iterator_from], Key <- [0,1,2]] ++
        [{Op,[Key,value,T]} || Op <- [insert,update,enter], Key <- [0,1,2]] ++
        [{map,[{callback,2,transform_pair},T]}]
        || T <- Trees]),
    [{balance,[{1 bsl 34,nil}]}|Checks].

tree_group(Pairs) ->
    T = gb_trees:from_list(Pairs),
    Sorted = orddict:from_list(Pairs),
    [{from_list,[Pairs]},{from_orddict,[Sorted]},{size,[T]},{is_empty,[T]},
     {to_list,[T]},{keys,[T]},{values,[T]},{balance,[T]},
     {map,[{callback,2,transform_pair},T]},
     {take_smallest,[T]},{take_largest,[T]},{smallest,[T]},{largest,[T]},
     {iterator,[T]},{iterator,[T,reversed]},{iterator,[T,ordered]}] ++
        lists:append([[{Op,[K,T]} || Op <- [lookup,get,is_defined,delete,delete_any,take,take_any,
                                            smaller,larger,iterator_from]] ++
                      [{Op,[K,next,T]} || Op <- [update,enter,insert]] ++
                      [{iterator_from,[K,T,Order]} || Order <- [ordered,reversed]]
                         || K <- [0,1,1.0,2.5,4,17,missing]]).

tree_steps(N) ->
    L = lists:seq(1,N),
    Forward = lists:foldl(fun(K,T) -> gb_trees:insert(K,K,T) end,gb_trees:empty(),L),
    Reverse = lists:foldr(fun(K,T) -> gb_trees:insert(K,K,T) end,gb_trees:empty(),L),
    [{insert,[N+1,N+1,Forward]},{insert,[0,0,Reverse]},{balance,[Forward]},
     {delete_any,[N div 2,Forward]},{take_any,[N div 2,Reverse]},
     {from_list,[[{K,K} || K <- L]]}].

tree_iterator(Iterator) ->
    [{next,[Iterator]}|case gb_trees:next(Iterator) of
        none -> [];
        {_,_,Next} -> tree_iterator(Next)
    end].

gb_set_cases() ->
    E = gb_sets:empty(),
    T = gb_sets:from_list(lists:seq(1,5)),
    Terms = [0,0.0,-0.0,1,1.0,1 bsl 160,-(1 bsl 120),a,<<1,2>>,<<7:3>>,
             {a,1},{a,1.0},[],[1,2],[3|tail],#{x=>[1]},#{1=>1,1.0=>2}],
    Base = [{new,[]},{empty,[]},{singleton,[1.0]},{singleton,[{}]},
            {from_list,[bad]},{from_list,[[a|bad]]},{from_ordset,[bad]},
            {from_ordset,[[a|bad]]},{from_ordset,[[a,a]]},{from_ordset,[[1,1.0]]},
            {from_ordset,[[b,a]]},{from_ordset,[[a,b,c,d,d,f,g]]},
            {balance,[{2,nil}]},{balance,[{0,{1,nil,nil}}]},
            {next,[[]]},{next,[{bad,[]}]},{next,[{ordered,[bad]}]},
            {iterator,[E,bad]},{iterator_from,[1,T,bad]},
            {union,[[]]},{intersection,[[]]},
            {union,[[E,T,gb_sets:singleton(a)]]},{intersection,[[T,T,E]]},
            {union,[[bad]]},{intersection,[[bad]]},
            {union,[[E|bad]]},{intersection,[[T|bad]]},
            {union,[[E,bad]]},{intersection,[[T,bad]]},
            {union,[[T,E|bad]]},{intersection,[[T,E|bad]]},
            {map,[{callback,1,raise},T]},{fold,[{callback,2,raise},[],T]}],
    Invalid = [{Op,[bad]} || Op <- [is_empty,is_set,size,balance,take_smallest,smallest,
                                    take_largest,largest,to_list,iterator,next,union,intersection]] ++
              [{Op,[key,bad]} || Op <- [is_member,is_element,insert,add,add_element,delete,
                                        delete_any,del_element,smaller,larger,iterator_from]] ++
              [{Op,[Bad]} || Bad <- [{-1,nil},{bad,nil},{0,{x,y,z}},{1,nil},{0,{}},{bad,{key,nil,nil}}],
                             Op <- [is_set,is_empty,size]] ++
              [{Op,[{-1,nil}]} || Op <- [balance,take_smallest,take_largest]] ++
              [{Op,[{callback,1,keep},bad]} || Op <- [map,filter,filtermap]] ++
              [{fold,[{callback,2,gather},[],bad]}] ++
              lists:append([gb_set_pairs(A,B) || {A,B} <- [{bad,E},{T,bad},{{bad,nil},T}]]) ++
              lists:append([set_failures(Set) || Set <- [E,gb_sets:singleton(one),T]]),
    Groups = [[],[1],[1,2,3,4,5],Terms,lists:reverse(Terms),lists:seq(1,16)],
    PairSets = [gb_sets:from_list(L) || L <- [[],[1.0],[1,3],[0,1.0],[1,2,3,4],
                     [1.0,2.0,3.0,4.0], Terms, lists:seq(1,9),lists:seq(0,9),
                     lists:seq(1,11), lists:seq(2,64,2),lists:seq(1,65,2)]],
    Base ++ Invalid ++ gb_set_malformed() ++ gb_set_late_errors() ++
        lists:append([gb_set_group(L) || L <- Groups]) ++
        lists:append([gb_set_pairs(A,B) || A <- PairSets, B <- PairSets]) ++
        lists:append([gb_set_steps(N) || N <- [0,1,2,3,4,5,7,8,9,10,11,12,15,16,17,31,32,33,63,64,65,127,128,129,255,256,257]]) ++
        lists:append([gb_set_iterator(gb_sets:iterator(T,Order)) || Order <- [ordered,reversed]]).

gb_set_malformed() ->
    Node = {1,nil,nil},
    Good = gb_sets:singleton(1),
    Trees = [{1,broken},{2,{1,broken,nil}},{2,{1,nil,broken}},
             {0,Node},{1,nil},{bad,Node},{bad,nil},{1.0,Node},{-1,Node}],
    Checks = lists:append([
        [{Op,[S]} || Op <- [size,is_set,balance,smallest,largest,take_smallest,take_largest,to_list,iterator]] ++
        [{Op,[Key,S]} || Op <- [insert,delete,delete_any,is_member,smaller,larger,iterator_from], Key <- [0,1,2]] ++
        [{Op,[{callback,1,keep},S]} || Op <- [map,filter,filtermap]] ++
        [{fold,[{callback,2,gather},[],S]}] ++
        gb_set_pairs(S,Good) ++ gb_set_pairs(Good,S)
            || S <- Trees]),
    [{balance,[{1 bsl 34,nil}]}|Checks].

gb_set_late_errors() ->
    Sets = [gb_sets:from_list(lists:seq(Low,High)) ||
            {Low,High} <- [{118,125},{110,123},{123,131},{119,135}]],
    lists:append([[{Op,[{callback,1,raise_late},S]} || Op <- [map,filter,filtermap]] ++
                  [{fold,[{callback,2,raise_late},[],S]}] || S <- Sets]).

gb_set_group(List) ->
    S = gb_sets:from_list(List),
    [{from_list,[List]},{from_ordset,[ordsets:from_list(List)]},
     {size,[S]},{is_empty,[S]},{is_set,[S]},{to_list,[S]},{balance,[S]},
     {take_smallest,[S]},{take_largest,[S]},{smallest,[S]},{largest,[S]},
     {iterator,[S]},{iterator,[S,reversed]},{iterator,[S,ordered]},
     {fold,[{callback,2,gather},[],S]},{map,[{callback,1,wrap},S]},
     {map,[{callback,1,constant},S]},{filter,[{callback,1,keep},S]},
     {filter,[{callback,1,drop},S]},{filter,[{callback,1,even},S]},
     {filtermap,[{callback,1,remap},S]},{filtermap,[{callback,1,drop},S]}] ++
        lists:append([[{Op,[K,S]} || Op <- [is_member,is_element,insert,add,add_element,
                                            delete,delete_any,del_element,smaller,larger,iterator_from]] ++
                      [{iterator_from,[K,S,Order]} || Order <- [ordered,reversed]]
                          || K <- [0,1,1.0,2.5,4,17,missing]]).

gb_set_pairs(Left,Right) ->
    [{Op,[Left,Right]} || Op <- [union,intersection,subtract,difference,is_equal,is_subset,is_disjoint]].

gb_set_steps(N) ->
    List = lists:seq(1,N),
    Forward = lists:foldl(fun gb_sets:insert/2,gb_sets:empty(),List),
    Reverse = lists:foldr(fun gb_sets:insert/2,gb_sets:empty(),List),
    [{insert,[N+1,Forward]},{insert,[0,Reverse]},{balance,[Forward]},
     {delete_any,[N div 2,Forward]},{del_element,[N div 2,Reverse]},
     {union,[gb_sets:singleton(0),Forward]},{from_list,[List]}].

gb_set_iterator(Iterator) ->
    [{next,[Iterator]}|case gb_sets:next(Iterator) of
        none -> [];
        {_,Next} -> gb_set_iterator(Next)
    end].

array_cases() ->
    E = array:new(),
    A = array:new(3),
    L = array:from_list([1,1.0,a,undefined,2]),
    T = array:from_list(lists:seq(1,34)),
    B = array:set(32,b,array:set(10,a,array:new([{default,0}]))),
    C = array:slice(5,23,T),
    D = array:shift(-17,L),
    Large = array:set(258,last,array:set(123,mid,array:set(0,first,E))),
    Huge = array:set(1 bsl 75,high,E),
    Old = {array,4,0,d,{d,a,d,b,d,d,d,d,d,d}},
    Branch = {array,13,100,d,{10,{d,a,c,d,d,d,d,d,d,d},10,10,10,10,10,10,10,10,10}},
    Options = [[],fixed,{fixed,false},{fixed,true},{default,{x,y}},
               {size,17},16,0,1 bsl 80,[3,{fixed,false}],[fixed,{default,0},4],
               [4,{default,[]},{size,16},{fixed,false},17], [1,2,{fixed,false}],
               -1,1.0,bad,{size,-1},{fixed,invalid},[fixed|bad],[bad]],
    Base = [{new,[]},{new,[-1,[]]},{new,[1.0,fixed]},
            {concat,[[]]},{concat,[[bad]]},{concat,[bad,L]},{concat,[L,bad]},
            {concat,[[L,bad]]},{concat,[[L,T,bad]]},{concat,[[L|bad]]},{concat,[[L,T|bad]]},
            {from_list,[[a|bad]]},{from_list,[bad,0]},{from_orddict,[bad,0]},
            {upgrade,[Old]},{upgrade,[Branch]},{upgrade,[{array,12,0,d,10}]},
            {upgrade,[{array,1,10,d,broken}]},{upgrade,[{array,bad,10,d,10}]},
            {get,[1 bsl 75,Huge]},{get,[(1 bsl 75)-1,Huge]},
            {set,[1 bsl 75,next,E]},{reset,[1 bsl 75,Huge]},
            {sparse_mapfoldl,[{callback,3,array_mapfold},[],Huge]},
            {sparse_mapfoldr,[{callback,3,array_mapfold},[],Huge]}],
    Invalid = [{Op,[bad]} || Op <- [is_array,size,default,fix,is_fix,relax,resize,sparse_size,
                     to_list,sparse_to_list,from_list,to_orddict,sparse_to_orddict,from_orddict,concat,upgrade]] ++
              [{Op,[Index,S]} || {Index,S} <- [{-1,L},{1.0,T},{bad,B},{0,bad},{3,A}],
                                   Op <- [get,reset,resize]] ++
              [{set,[Index,x,S]} || {Index,S} <- [{-1,L},{1.0,T},{bad,B},{0,bad},{3,A}]] ++
              [{Op,[x,bad]} || Op <- [append,prepend,shift]] ++
              [{slice,[I,N,T]} || {I,N} <- [{-1,2},{0,-1},{34,1},{3.0,3},{0,bad}]] ++
              [{shift,[35,T]},{shift,[bad,T]},{slice,[0,0,bad]},
               {from,[bad,0]},{from,[{callback,2,keep},0]},{from,[{callback,1,invalid},0]},
               {from,[{callback,1,raise},0]},{from,[{callback,1,array_late},122]}] ++
              [{Op,[Bad]} || Bad <- [setelement(2,E,bad),setelement(2,E,-1),Old],
                             Op <- [size,is_array,fix,is_fix,relax,default]],
    Pairs = [[],[{0,a}],[{1,a}],[{15,a},{16,b}],[{16,a}],[{17,a}],
             [{32,b}],[{256,a}],[{257,b}],[{512,a},{513,b},{1024,c}],
             [{0,a},{1,b},{1023,last}],[{1,undefined},{19,x},{511,undefined}],
             [{4095,a},{4096,b}],[{8193,a}], [bad],[{0,x},bad],[{1,x}|bad],
             [{bad,x}],[{0,x},{0,y}],[{1,x},{0,y}],[{-1,x}],[{0.0,y}]],
    Base ++ Invalid ++ array_extra(E,T) ++ [{new,[Opt]} || Opt <- Options] ++
        [{new,[4,Opt]} || Opt <- Options] ++
        lists:append([[{from_orddict,[P]},{from_orddict,[P,0]}] || P <- Pairs]) ++
        lists:append([array_boundary(N) || N <- [0,1,2,14,15,16,17,18,31,32,33,127,128,129,255,256,257,4095,4096,4097]]) ++
        lists:append([array_views(S) || S <- [E,A,L,T,B,C,D,Large,array:fix(C),array:shift(10,T)]]) ++
        lists:append([array_combine(X,Y) || X <- [E,A,L,B,C,D],Y <- [E,L,T,B,C]]) ++
        lists:append([array_callbacks(S) || S <- [E,A,L,T,B,C,D,Large,array:from_list([1.0,1,1.0,2],1)]]) ++
        lists:append([array_failures(Op,T,Large) || Op <- array_folds()]) ++
        [{Op,[Arg,S]} || Op <- [map,sparse_map], {Arg,S} <- [{bad,L},{{callback,1,keep},L},
                               {{callback,2,raise},T},{{callback,2,raise_late},Large},
                               {{callback,2,wrap},bad}]] ++
        lists:append([[{from,[{callback,1,array_generate},N]},
                       {from,[{callback,1,array_generate},N,0]},
                       {from_list,[lists:seq(1,N)]},{from_list,[lists:seq(1,N),0]}]
                          || N <- [0,1,15,16,17,255,256,257]]).

array_history(0,_) -> [];
array_history(K,A) ->
    N = array:size(A),
    {Op,Args} = case K rem 15 of
        0 -> {append,[{tail,K},A]};
        1 -> {prepend,[[K],A]};
        2 -> {shift,[-(K rem 31)-1,A]};
        3 -> {slice,[N div 5,N div 2,A]};
        4 -> {resize,[N + K rem 52,A]};
        5 -> {set,[N + K rem 11,{outside,K},A]};
        6 -> {set,[N div 2,{middle,K},A]};
        7 -> {shift,[N div 3,A]};
        8 -> {resize,[N div 2,A]};
        9 -> {reset,[N div 4,A]};
        10 -> {concat,[A,array:from_list([0,1.0,{k,K}])]};
        11 -> {slice,[N div 3,N - N div 3,A]};
        12 -> {set,[K rem 263,K,A]};
        13 -> {prepend,[K,A]};
        14 -> {resize,[A]}
    end,
    Next = apply(array,Op,Args),
    [{Op,Args},{sparse_to_orddict,[Next]} | array_history(K-1,Next)].

array_extra(E,T) ->
    Broken = setelement(2,E,wrong_size),
    OldLeaf = {a,b,c,d,e,f,g,h,i,j},
    OldBranch = {OldLeaf,10,10,10,10,10,10,10,10,10,10},
    [{Op,[Arg]} || Op <- [size,default,is_array,fix,is_fix,relax,upgrade], Arg <- [Broken,{},bad]] ++
        [{upgrade,[{array,N,Max,d,Es}]} || {N,Max,Es} <- [{0,0,OldLeaf},{4,0.0,OldLeaf},{10,10,OldLeaf},
              {11,0,OldBranch},{5,0,{}},{3,0,{a,b}},{1,0,setelement(11,OldBranch,0)}]] ++
        [{Op,[Broken]} || Op <- [sparse_size,resize,to_list,sparse_to_list,to_orddict,sparse_to_orddict]] ++
        [{Op,[{callback,2,wrap},Broken]} || Op <- [map,sparse_map]] ++
        [{Op,[N,Broken]} || Op <- [get,reset,resize,shift],N <- [0,1]] ++
        [{Op,[X,0,Y]} || Op <- [slice], X <- [0,1,3],Y <- [T,array:shift(-4,T)]] ++
        [{from_orddict,[[{I,v},{I+17,w}],d]} || I <- [0,15,16,17,31,32,33,239,240,241,255,256,257,
             271,272,273,4095,4096,4097,65535,65536,65537]] ++
        [{from_orddict,[[{0,v},{I,x},{I+1,y},{I+17,w}],d]} || I <- [255,256,257,4095,4096,4097,65535,65536,65537]] ++
        [{from_orddict,[[{I,v},{I+17,w}|bad]]} || I <- [0,15,16,17]] ++
        array_history(90,E) ++ array_history(90,array:from_list(lists:seq(1,265),0)).

array_boundary(N) ->
    E = array:new(N,{fixed,false}),
    T = array:set(N,last,E),
    B = array:set(0,first,T),
    [{new,[N]}, {set,[N,last,E]}, {set,[0,first,T]}, {append,[x,B]}, {prepend,[x,B]},
     {reset,[N,B]}, {resize,[N div 2,B]}, {resize,[N+16,T]},
     {shift,[N,B]}, {shift,[-N,B]}, {slice,[N,1,B]}, {slice,[0,N,B]},
     {get,[N,B]}, {get,[N+1,B]}].

array_views(S) ->
    N = array:size(S),
    [{Op,[S]} || Op <- [is_array,size,default,sparse_size,fix,is_fix,relax,
           resize,to_list,sparse_to_list,to_orddict,sparse_to_orddict,upgrade]] ++
        [{resize,[I,S]} || I <- [0,1,N div 2,N,N+1,N+64]] ++
        [{shift,[I,S]} || I <- [-257,-1,0,N div 2,N]] ++
        [{slice,[I,N-I,S]} || I <- [0,N div 2,N]] ++
        [{Op,[K,S]} || Op <- [get,reset], K <- [0,1,15,16,17,N-1,N,N+1]] ++
        [{set,[K,updated,S]} || K <- [0,1,15,16,17,N-1,N,N+1]] ++
        [{append,[x,S]},{prepend,[x,S]}].

array_combine(A,B) ->
    [{concat,[A,B]},{concat,[[A,B]]},{concat,[[A,B,A]]}].

array_folds() ->
    [foldl,foldr,sparse_foldl,sparse_foldr,mapfoldl,mapfoldr,sparse_mapfoldl,sparse_mapfoldr].

array_function(Op) ->
    case lists:member(Op,[mapfoldl,mapfoldr,sparse_mapfoldl,sparse_mapfoldr]) of
        true -> {callback,3,array_mapfold};
        false -> {callback,3,collect_pairs}
    end.

array_callbacks(S) ->
    N = array:size(S),
    [{map,[{callback,2,transform_pair},S]}, {sparse_map,[{callback,2,transform_pair},S]}] ++
        lists:append([[{Op,[array_function(Op),[],S]},
                       {Op,[N div 4,N-2,array_function(Op),[],S]},
                       {Op,[N+1,N-1,array_function(Op),[],S]}] || Op <- array_folds()]).

array_failures(Op,T,Large) ->
    F = {callback,3,raise},
    [{Op,[bad,0,T]}, {Op,[F,0,bad]}, {Op,[{callback,2,wrap},0,T]},
     {Op,[-1,3,F,0,T]}, {Op,[1,34,F,0,T]}, {Op,[1,3,F,0,bad]},
     {Op,[F,0,T]}, {Op,[F,0,Large]}, {Op,[0,1,F,0,T]},
     {Op,[{callback,3,invalid},[],T]}, {Op,[{callback,3,array_late},[],Large]}].
