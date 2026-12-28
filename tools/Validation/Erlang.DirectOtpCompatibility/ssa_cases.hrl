%% Records are ordinary terms in the capture. Keep function values out
%% of the transport by recording the exact selected external identities.
ssa_cases(M) ->
    [A,B,C,D,E] = Vars = [{b_var,I} || I <- lists:seq(1,5)],
    [L1,L2,L3] = [{b_literal,I} || I <- [1,2,3]],
    Plus = {b_set,#{},A,{bif,'+'},[L1,L2]},
    Calc = {b_set,#{},B,{bif,'-'},[A,L1]},
    Test = {b_set,#{},C,{bif,is_integer},[B]},
    First = {b_set,#{},D,put_tuple,[A,B]},
    Second = {b_set,#{},D,put_tuple,[B,A]},
    Lookup = {b_set,#{},E,get_tuple_element,[D,L1]},
    Plan = [Plus,Calc,Test],
    Return = {b_ret,#{},E},
    Direct = {b_br,#{},{b_literal,true},4,4},
    Branch = {b_br,#{},C,2,3},
    Dispatch = {b_switch,#{},A,3,[{L2,2},{L1,3},{L3,2}]},
    Join = {b_set,#{},E,phi,[{A,2},{B,3}]},
    Base = #{0 => {b_blk,#{},Plan,Branch},
             2 => {b_blk,#{},[First],Direct},
             3 => {b_blk,#{},[Second],Direct},
             4 => {b_blk,#{},[Join],Return}},
    Switch = Base#{0=>{b_blk,#{},Plan,Dispatch}},
    Loop = Base#{2=>{b_blk,#{},[First],{b_br,#{},A,2,4}}},
    Redundant = Base#{5=>{b_blk,#{},[Lookup],Return}},
    Basic = #{0=>{b_blk,#{},Plan,Return}},
    Straight = #{0=>{b_blk,#{},[Plus],{b_br,#{},{b_literal,true},2,2}},
                 2=>{b_blk,#{},[Calc],{b_ret,#{},B}}},
    Empty = #{0=>{b_blk,#{},[],{b_ret,#{},L1}}},
    Maps = [Base,Switch,Loop,Redundant,Basic,Straight,Empty],
    [3,2] = M:successors(0,Base),
    #{0:=[],2:=[0],3:=[0],4:=[2,3]} = M:predecessors(Base),
    {b_literal,3} = M:eval_instr(Plus),
    failed = M:eval_instr({b_set,#{},A,{bif,'div'},[L1,{b_literal,0}]}),
    any = M:eval_instr(Calc),
    any = M:eval_instr({b_set,#{},A,{bif,put},[L1,L2]}),
    Constructs = [{b_function,#{},[A,B],Base,8},maps:get(0,Base),Plus,Branch,Dispatch,Return],
    Blocks = lists:usort(lists:append([maps:values(Bs) || Bs <- Maps])),
    Cases = ssa_annotations(M,Constructs) ++ ssa_operations(A,B,L1,L2,Vars) ++
            ssa_evaluation(A,B) ++ ssa_flow(M,Maps,Vars,Plus) ++
            ssa_failures(A,Plus,Base) ++
            [{successors,[Block]} || Block <- Blocks] ++
            [{used,[Item]} || Item <- Blocks ++ Plan ++ [Join,Lookup,Return,Direct,Branch,Dispatch]] ++
            [{normalize,[T]} || T <- [Return,Branch,Direct,Dispatch,setelement(3,Dispatch,L2),
                setelement(3,Dispatch,{b_literal,77}),setelement(5,Dispatch,[]),
                {b_br,#{},C,3,3},{b_br,#{},{b_literal,true},2,3},{b_br,#{},{b_literal,false},2,3}]],
    library_calls(M,lists:uniq(fun assembler_key/1,Cases)) ++ ssa_callbacks(M,Basic,Base,Plus,Calc,Test,Return).

ssa_annotations(M,Constructs) ->
    Values = [ok,0,1.5,-1,1 bsl 90,#{inner=>[1,2]},[3|4]],
    [{add_anno,[Key,V,Term]} || Term <- Constructs, Key <- [source,location], V <- Values] ++
    [{get_anno,[Key,Term]} || Original <- Constructs,
        Term <- [Original,M:add_anno(source,42,Original)], Key <- [source,missing]] ++
    [{get_anno,[Key,Term,default]} || Original <- Constructs,
        Term <- [Original,M:add_anno(source,42,Original)], Key <- [source,missing]].

ssa_operations(A,B,L1,L2,Vars) ->
    Ops = [bs_init_writable,build_stacktrace,call,landingpad,peek_message,raw_raise,wait_timeout,
           {bif,'+'},{float,get},bs_create_bin,bs_extract,bs_match,bs_start_match,bs_test_tail,
           bs_get_tail,extract,get_hd,get_tl,get_map_element,get_record_element,get_tuple_element,
           has_map_field,is_nonempty_list,is_record_accessible,is_tagged_tuple,make_fun,match_fail,
           phi,put_map,put_list,put_tuple,{succeeded,guard},update_record,update_tuple,unknown],
    Bifs = ['and','or','xor','band','bor','bxor','+','*','==','/=','=:=','=/=','-','div','<',unknown],
    [{F,[{b_set,#{},A,Op,[B]}]} || F <- [clobbers_xregs,no_side_effect,is_loop_header], Op <- Ops] ++
    [{is_loop_header,[{b_set,#{},A,wait_timeout,[X]}]} || X <- [{b_literal,0},{b_literal,1},B]] ++
    [{can_be_guard_bif,[Owner,F,N]} || Owner <- [erlang,other],
        F <- [binary_to_atom,binary_to_existing_atom,list_to_atom,list_to_existing_atom,is_atom,unknown],
        N <- [0,1,2,3]] ++
    [{normalize,[{b_set,Anno,A,{bif,F},Args}]} || F <- Bifs,
        Args <- [[L1,B],[B,L1],[L1,L2],Vars], Anno <- [#{},#{arg_types=>#{1=>integer}},#{arg_types=>#{}}]].

%% Cover every pure erlang BIF admitted for literal evaluation. The
%% release source independently supplies the exact names and arities.
ssa_pure_calls() ->
    [{'*',[7,2]},
     {'+',[7]},
     {'+',[7,2]},
     {'++',[[1,2],[3,4]]},
     {'-',[7]},
     {'-',[7,2]},
     {'--',[[1,2,2],[2]]},
     {'/',[7,2]},
     {'/=',[7,2]},
     {'<',[7,2]},
     {'=/=',[7,2]},
     {'=:=',[7,2]},
     {'=<',[7,2]},
     {'==',[7,2]},
     {'>',[7,2]},
     {'>=',[7,2]},
     {'and',[true,false]},
     {'band',[7,2]},
     {'bnot',[7]},
     {'bor',[7,2]},
     {'bsl',[7,2]},
     {'bsr',[7,2]},
     {'bxor',[7,2]},
     {'div',[7,2]},
     {'not',[true]},
     {'or',[true,false]},
     {'rem',[7,2]},
     {'xor',[true,true]},
     {abs,[7]},
     {atom_to_binary,[atom]},
     {atom_to_binary,[atom,utf8]},
     {atom_to_list,[atom]},
     {binary_part,[<<1,2,3>>,{1,2}]},
     {binary_part,[<<1,2,3>>,1,2]},
     {binary_to_atom,[<<"ok">>]},
     {binary_to_atom,[<<"ok">>,utf8]},
     {binary_to_float,[<<"1.5">>]},
     {binary_to_integer,[<<"-100">>]},
     {binary_to_list,[<<0,127,255>>]},
     {binary_to_list,[<<1,2,3>>,1,2]},
     {bit_size,[<<5:3>>]},
     {byte_size,[<<5:3>>]},
     {ceil,[1.5]},
     {element,[2,{alpha,beta}]},
     {float,[12]},
     {float_to_list,[1.5]},
     {float_to_binary,[1.5]},
     {floor,[-1.5]},
     {hd,[[1,2]]},
     {integer_to_binary,[-15]},
     {integer_to_list,[127]},
     {is_atom,[atom]},
     {is_boolean,[true]},
     {is_binary,[<<>>]},
     {is_bitstring,[<<1:1>>]},
     {is_float,[1.0]},
     {is_function,[not_fun]},
     {is_function,[not_fun,2]},
     {is_integer,[1]},
     {is_integer,[3,2,4]},
     {is_list,[[x,y]]},
     {is_map,[#{}]},
     {is_map_key,[key,#{key=>value}]},
     {is_number,[1.0]},
     {is_pid,[not_pid]},
     {is_port,[not_port]},
     {is_record,[{r,one}]},
     {is_record,[{r,one},r]},
     {is_record,[{r,one},r,2]},
     {is_reference,[not_reference]},
     {is_tuple,[{}]},
     {length,[[1,2,3]]},
     {list_to_atom,["ok"]},
     {list_to_binary,[[0,127,255]]},
     {list_to_float,["2.5"]},
     {list_to_integer,["-128"]},
     {list_to_integer,["ff",16]},
     {list_to_pid,["invalid"]},
     {list_to_tuple,[[1,2]]},
     {max,[7,2]},
     {make_fun,[erlang,abs,-1]},
     {map_get,[a,#{a=>1}]},
     {min,[7,2]},
     {pid_to_list,[not_pid]},
     {round,[1.5]},
     {setelement,[2,{a,b},c]},
     {size,[{a,b}]},
     {split_binary,[<<1,2>>,1]},
     {tl,[[a,b]]},
     {trunc,[-1.5]},
     {tuple_size,[{a,b}]},
     {tuple_to_list,[{1,2,3}]}].

ssa_evaluation(A,B) ->
    Builtins = ssa_pure_calls() ++ [{'+',[1,2]},{'+',[1.0,2]},{'-',[-5]},{abs,[-5]},{'*',[1 bsl 70,3]},
                {'div',[7,3]},{'div',[1,0]},{'rem',[-5,2]},{'/',[0,0]},
                {'=:=',[1,1.0]},{'==',[1,1.0]},{'>',[2,1]},{'not',[true]},
                {is_integer,[1]},{is_tuple,[{}]},{is_map,[#{}]},
                {length,[[1,2,3]]},{length,[[a|b]]},{hd,[[x,y]]},{hd,[[]]},
                {tuple_size,[{x,y}]},{element,[2,{1,2}]},{setelement,[1,{x,y},42]},
                {map_size,[#{x=>1}]},{map_get,[x,#{x=>9}]},{map_get,[x,#{}]},
                {byte_size,[<<1,2,3>>]},{bit_size,[<<1:3>>]},{binary_part,[<<7,8,9>>,1,2]},
                {put,[key,value]},{unknown,[1]},{abs,[]},{'+',[1,2,3,4]}],
    [{eval_instr,[{b_set,#{},A,{bif,F},[{b_literal,V} || V <- Values]}]} || {F,Values} <- Builtins] ++
    [{eval_instr,[Term]} || Term <- [{b_set,#{},A,{bif,'+'},[A,B]},
                                     {b_set,#{},A,call,[A,B]},bad,{},[]]].

ssa_flow(M,Maps,[A,B,C,_,_],Plus) ->
    lists:append([begin
        Reachable = M:rpo(Bs),
        Preds = M:predecessors(Bs),
        Linear = M:linearize_only(Bs),
        {Dom,Number} = M:dominators(Reachable,Bs),
        Outputs = [{F,[Bs]} || F <- [predecessors,linearize,linearize_only,rpo,trim_unreachable]] ++
                  [{trim_unreachable,[Linear]},{dominators,[Reachable,Bs]},
                   {dominators_from_predecessors,[Reachable,Preds]},
                   {merge_blocks,[Reachable,Bs]},{insert_on_edges,[[],Bs,101]}],
        Traversals = [{F,[Ls,Bs]} || Ls <- [[],[0],Reachable,lists:reverse(Reachable)],
             F <- [rpo,def,definitions,uses]] ++
            [{def_unused,[Ls,Used,Bs]} || Ls <- [[],Reachable], Used <- [[],[A],[A,B,C]]] ++
            [{common_dominators,[Ls,Dom,Number]} || Ls <- [[0],Reachable,lists:reverse(Reachable)]] ++
            [{rename_vars,[Rename,Reachable,Bs]} || Rename <- [#{},#{A=>B,B=>C},[{B,C}],#{A=>{b_literal,0}}]],
        Edges = [{From,To} || From <- Reachable,To <- M:successors(From,Bs)],
        Change = [{insert_on_edges,[Rows,Bs,101]} || {From,To} <- Edges,
                   Rows <- [[{From,To,[Plus]}],[{From,To,[]},{From,To,[Plus]}]]],
        Outputs ++ Traversals ++ Change ++ [{successors,[L,Bs]} || L <- Reachable] ++
            [{between,[0,L,Preds,Bs]} || L <- Reachable]
    end || Bs <- Maps]).

ssa_callbacks(M,Basic,Base,Plus,Calc,Test,Return) ->
    Replacements = #{Plus=>Test,Calc=>Calc,Test=>Plus,Return=>Return},
    Sequences = #{Plus=>[],Calc=>[Plus,Calc],Test=>[Test],Return=>[Return]},
    Cases = [{fold_blocks,{maps,put,3},[0,2,3,4],#{},Base},
             {fold_blocks,{maps,put,3},[],#{},Base},
             {fold_instrs,{ordsets,add_element,2},[0],[],Basic},
             {fold_instrs,{ordsets,add_element,2},[],[],Basic},
             {mapfold_blocks,{erlang,make_tuple,3},[2],[],Base},
             {mapfold_instrs,{maps,take,2},[0],Replacements,Basic},
             {flatmapfold_instrs,{maps,take,2},[0],Sequences,Basic}],
    Fold = [{ssa_callback,M,F,[Id,L,Acc,Bs],
              call(M,F,[erlang:make_fun(Owner,Name,A),L,Acc,Bs])}
             || {F,{Owner,Name,A}=Id,L,Acc,Bs} <- Cases],
    Split = [{ssa_callback,M,F,[[0],{erlang,Pred,1},Basic,101],
                call(M,F,[[0],erlang:make_fun(erlang,Pred,1),Basic,101])}
              || F <- [split_blocks_before,split_blocks_after], Pred <- [is_tuple,is_integer]],
    Fold ++ Split.

ssa_failures(A,Plus,Base) ->
    [{insert_on_edges,[[{0,1,[Plus]}],Base,101]},{insert_on_edges,[[{99,0,[]}],Base,101]},
     {insert_on_edges,[[{0,2,[]}],Base,bad]},{successors,[999,Base]},
     {get_anno,[missing,Plus]},{normalize,[{b_switch,#{},A,0,[bad]}]},
     {successors,[{b_blk,#{},[],{b_switch,#{},A,0,[bad]}}]},
     {dominators_from_predecessors,[[0],#{0=>[1]}]},
     {fold_blocks,[bad,[0],#{},Base]},{fold_instrs,[bad,[0],[],Base]},
     {mapfold_instrs,[bad,[0],[],Base]},{flatmapfold_instrs,[bad,[0],[],Base]}] ++
    [{F,[X]} || F <- [normalize,successors,clobbers_xregs,no_side_effect,is_loop_header,
                      trim_unreachable,linearize,linearize_only,rpo,predecessors,used],
                X <- [bad,{},1,[],<<>>,#{0=>broken}]] ++
    [{F,[Ls,Base]} || F <- [def,rpo,definitions,uses],Ls <- [[999],[0|bad],bad]] ++
    [{F,Args} || X <- [bad,{},1,[],<<>>],
                 {F,Args} <- [{add_anno,[key,1,X]},{get_anno,[key,X]},{get_anno,[key,X,other]},
                              {rename_vars,[X,[0],Base]},{merge_blocks,[[0],X]},
                              {split_blocks_before,[[0],X,Base,101]},
                              {split_blocks_after,[[0],X,Base,101]}]].
