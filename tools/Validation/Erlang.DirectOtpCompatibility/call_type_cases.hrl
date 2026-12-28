%% Walk literal call targets in the release abstract code. Include guard
%% alternatives and variable argument lists explicitly below.
call_type_targets(M) ->
    {M,Image,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,Forms}}]}} = beam_lib:chunks(Image,[abstract_code]),
    Fixed = [{Owner,Name,Arity} || {function,_,F,3,Clauses} <- Forms,
             F =:= types orelse F =:= will_succeed,
             {clause,_,[{atom,_,Owner},Target,Arguments],_,_} <- Clauses,
             {ok,Name} <- [call_type_name(Target)],
             Arity <- [call_type_arity(Arguments)], Arity >= 0],
    Guarded = [{erlang,Op,2} || Op <- ['+','-','*','/','div','rem','band','bor','bsl','bsr','bxor',
                                       'and','or','xor','<','=<','>=','>','==','/=','=:=','=/=']] ++
              [{erlang,Op,1} || Op <- ['+','-','bnot','not']] ++
              [{erlang,spawn_link,A} || A <- lists:seq(1,4)] ++
              [{lists,F,3} || F <- [mapfoldl,mapfoldr]] ++
              [{erlang,F,1} || F <- [throw,error,exit,other]] ++
              [{missing,unknown,0},{missing,unknown,1},{missing,unknown,3}],
    lists:usort(Fixed ++ Guarded).

call_type_name({match,_,A,B}) ->
    case call_type_name(A) of no -> call_type_name(B); Result -> Result end;
call_type_name({atom,_,A}) -> {ok,A};
call_type_name(_) -> no.

call_type_arity({match,_,A,B}) -> max(call_type_arity(A),call_type_arity(B));
call_type_arity({nil,_}) -> 0;
call_type_arity({cons,_,_,T}) ->
    case call_type_arity(T) of -1 -> -1; N -> N + 1 end;
call_type_arity(_) -> -1.

call_type_cases(M) ->
    Small = {t_integer,{-7,13}},
    Zero = {t_integer,{0,0}},
    One = {t_integer,{1,1}},
    Pair = {t_tuple,2,true,#{1=>One,2=>Small}},
    Map = {t_map,{t_atom,[a,b]},Small},
    Boolean = {t_atom,[false,true]},
    Numeric = {t_number,any},
    List = {t_list,Small,nil},
    Cons = {t_cons,Small,nil},
    Fun = {t_fun,1,any,Small},
    Mixed = [Small,Map,Fun,Numeric],
    Targets = call_type_targets(M),
    Standard = [{F,[Owner,Name,Args]} || {Owner,Name,A} <- Targets, F <- [types,will_succeed],
       Args <- [lists:duplicate(A,X) || X <- [any,none,Small,Boolean,List]] ++
               [lists:sublist(Mixed,A),lists:sublist([Fun,Pair,List,Map],A)]],
    Unary = [{types,[erlang,Test,[Type]]} ||
       Test <- [is_atom,is_binary,is_bitstring,is_boolean,is_float,is_function,is_integer,is_list,is_map,
                is_number,is_pid,is_port,is_record,is_reference,is_tuple,hd,tl,abs,tuple_size,bit_size,byte_size],
       Type <- [nil,pid,port,reference,identifier,other,{t_atom,[a,b]},{t_atom,[false]},
                {t_atom,[a,true]},Zero,Fun,Map,Pair,Cons,{t_bs_context,8},{t_bitstring,3,false},
                {t_float,{-1.5,1.25}},Numeric,{t_union,Boolean,none,Small,none,none,none}]],
    Integer = [{t_integer,{Lo,Hi}} || {Lo,Hi} <- [{-3,-2},{0,0},{1,1},{2,5},{1,255},
                 {'-inf',0},{1,'+inf'},{1 bsl 127,1 bsl 127},{1 bsl 128,1 bsl 128}]],
    More = [{t_integer,any},Small,Numeric,{t_float,any},Boolean,any,none],
    Pairs = [{X,One} || X <- Integer ++ More] ++ [{Small,X} || X <- Integer ++ More],
    Operations = ['+','-','*','/','div','rem','band','bor','bsl','bsr','bxor','<','=<','>','>='],
    Arithmetic = [{F,[erlang,Op,[A,B]]} || F <- [types,will_succeed],Op <- Operations,{A,B} <- Pairs] ++
                 [{arith_type,[{bif,Op},[A,B]]} || Op <- Operations,{A,B} <- Pairs] ++
                 [{arith_type,[{bif,Op},[A]]} || Op <- ['-','bnot','+','unsupported'], A <- Integer ++ More],
    Left = {t_record,{mod,left},#{}},
    Right = {t_record,{mod,right},#{}},
    Union = beam_types:join(Left,Right),
    Records = [{types,[erlang,is_record,[T,{t_atom,[mod]},{t_atom,[Id]}]]}
               || T <- [Left,Right,Union,any,{t_record,nil,#{}},none], Id <- [left,right,both]],
    Index = [Zero,One,{t_integer,{-1,-1}},{t_integer,{2,2}},{t_integer,{256,256}},
             {t_integer,{16777216,16777216}},Small,any,none,Boolean],
    Positions = [{types,[erlang,is_function,[Type,A]]} || A <- Index,Type <- [Fun,any,none,Pair]] ++
                [{types,[lists,keyfind,[One,A,List]]} || A <- Index] ++
                [{F,[erlang,element,[A,Tuple]]} || F <- [types,will_succeed], A <- Index,
                       Tuple <- [Pair,{t_tuple,0,false,#{}},any]],
    ListTypes = [nil,List,Cons,{t_cons,Pair,nil},{t_list,any,any},{t_list,Small,pid},any,none],
    Lists = [{types,[lists,zip,[X,Y]]} || X <- ListTypes, Y <- ListTypes] ++
            [{types,[lists,zipwith,[{t_fun,2,any,Small},X,Y]]} || X <- ListTypes, Y <- ListTypes] ++
            [{types,[lists,F,[X]]} || F <- [reverse,sort,unzip],X <- ListTypes] ++
            [{types,[lists,F,[Fun,X]]} || F <- [map,filter,filtermap,partition], X <- ListTypes],
    Updates = [{types,[maps,Op,[Key,Map]]} || Op <- [remove,get,is_key,find,take],
                       Key <- [One,{t_atom,[a]},{t_atom,[z]},any]] ++
              [{types,[maps,update_with,[Key,Fun,Map]]} || Key <- [{t_atom,[a]},One,any]] ++
              [{types,[maps,from_list,[X]]} || X <- ListTypes],
    %% Size limits are inclusive and the compiled guard on spawn_request
    %% has to distinguish improper lists from lists at the argument cap.
    Spawns = [{F,[erlang,spawn_request,Args]} || F <- [types,will_succeed],
                 Args <- [lists:duplicate(N,any) || N <- lists:seq(0,7)] ++
                         [[any|bad],[any,any|bad],bad,#{}]],
    Branches = [{types,[lists,keyfind,[Small,{t_integer,{N,N}},List]]}
                   || N <- [-1,0,1,16777214,16777215,16777216,1 bsl 128]] ++
               [{F,[erlang,setelement,[I,T,Boolean]]} || F <- [types,will_succeed],
                   I <- Index ++ [{t_integer,{1,2}}], T <- [Pair,any,{t_tuple,3,false,#{1=>Small}}]] ++
               [{will_succeed,[erlang,Op,[Small,{t_integer,{N,N}}]]}
                   || Op <- ['div','rem','bsl','bsr'], N <- [-2,-1,0,1,63,64,65]] ++
               [{types,[lists,Op,[{t_fun,2,any,Pair},Small,T]]}
                   || Op <- [foldl,foldr,mapfoldl,mapfoldr], T <- ListTypes] ++
               [{types,[lists,unzip,[T]]} || T <- [{t_list,Pair,nil},{t_cons,Pair,nil}]] ++
               [{types,[erlang,is_boolean,[{t_atom,Es}]]}
                   || Es <- [[false,true],[false,a],[a,true],[a,b],[a|broken]]],
    TailErrors = [{F,[Owner,Name,Args]} || F <- [types,will_succeed],
                    {Owner,Name} <- [{erlang,unknown},{erlang,spawn_link},{erlang,'rem'},
                                     {missing,unknown},{lists,unzip}],
                    Args <- [bad,{},[any|bad],[One,Small|broken]]],
    Invalid = [{F,[erlang,Op,[X,One]]} || F <- [types,will_succeed], Op <- ['+','div',element,is_function],
                     X <- [broken,{},[],{t_integer,invalid},{t_tuple,1,true,bad}]] ++
              [{arith_type,[{bif,'+'},[X,One]]} || X <- [broken,[],{},<<0:2>>]] ++
              [{types,[unknown,unknown,Invalid]} || Invalid <- [bad,[any|bad],#{}]],
    Inputs = lists:uniq(fun assembler_key/1, Standard ++ Unary ++ Arithmetic ++ Records ++
                        Positions ++ Lists ++ Updates ++ Spawns ++ Branches ++ TailErrors ++ Invalid),
    library_calls(M,Inputs).
