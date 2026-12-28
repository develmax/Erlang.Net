%% Public type operations, external encodings and invalid inputs.
types_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    [Row] = [M || #{<<"Input">> := #{<<"Module">> := <<"beam_types">>}} = M <- All],
    {{beam_types,_,_,Api,_,[]},Deps,Calls} = Entry = library_process(Root,Row),
    [erlang,erts_internal,lists,maps,ordsets] = Deps,
    28 = length(Api),
    Path = filename:join(Output,"types.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary([Entry],[deterministic,{minor_version,2}])),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Calls]),
    io:format("~p type calls, ~p exceptions~n",[length(Calls),Errors]).

types_cases(M) ->
    Yes = {t_atom,[true]},
    Bool = {t_atom,[false,true]},
    Int = {t_integer,any},
    Small = {t_integer,{-10,17}},
    One = {t_integer,{1,1}},
    Float = {t_float,any},
    Fraction = {t_float,{-0.5,1.0}},
    Map = {t_map,any,any},
    Pair = {t_tuple,2,true,#{1=>Yes,2=>Small}},
    Empty = {t_tuple,0,true,#{}},
    Tagged = {t_record,{mod,name},#{f=>{present,Yes},g=>missing}},
    Sequence = {t_list,Small,nil},
    Number = {t_number,any},
    Unit = {t_bitstring,8,false},
    Binary = {t_bs_matchable,16},
    Dynamic = {t_union,Bool,none,Small,none,none,none},
    Wide = 1 bsl 1050,
    Large = {t_integer,{-Wide,Wide}},
    Bad = [0,-2,1.0,unknown,{},[],[a|b],#{},<<0:3>>],
    Values = [any,none,nil,pid,port,reference,identifier,other,Yes,Bool,Int,Small,One,
              Float,Fraction,Map,Pair,Empty,Tagged,Sequence,Number,Unit,Binary,Dynamic,
              {t_fun,any,any,any},{t_cons,Yes,nil},Large,{t_bs_context,2}],
    More = [{t_integer,{a,b}},{t_atom,[]},{t_fun,0,{m,1},any},{t_tuple,1,true,broken},
            {t_tuple,1,true,#{1=>unknown}},{t_tuple,2,true,#{1=>pid,2=>unknown}},
            {t_tuple,1,true,#{1=>pid,2=>unknown}},{t_tuple,4,false,#{a=>unknown,3=>none}},
            {t_record,nil,broken},{t_record,nil,#{a=>missing}},{t_record,nil,#{f=>{present,unknown}}},
            {t_record,nil,#{a=>unknown}},{t_map,none,none},{t_map,Small,Yes},
            {t_tuple,2,true,#{1=>Yes,2=>One}},{t_float,{2.5,2.5}},{t_list,any,any},
            {t_atom,[a,b,c]},{t_atom,[a]},{t_bitstring,16,true},{t_float,{1.0,-1.0}},
            {t_integer,{'-inf',1}},{t_number,{2,'+inf'}},
            lists:foldl(fun(_,T) -> {t_list,T,nil} end,One,lists:seq(1,18))],
    Unary = [{F,[A]} || F <- [get_bs_matchable_unit,get_singleton_value,is_boolean_type,
                 is_bs_matchable_type,is_numerical_type,is_singleton_type,limit_depth,normalize,
                 verified_type], A <- Values ++ More ++ Bad],
    Pairs = [{F,[A,B]} || F <- [meet,join,subtract], A <- Values, B <- Values],
    Fold = [{F,[A]} || F <- [meet,join], A <- [[],[Int],[Int,Float],[Yes,Small,Map],
              [any,none,Int],[Yes|bad],no,Values,lists:reverse(Values)]],
    Outputs = [{make_boolean,[]}] ++
              [{F,[V]} || F <- [make_atom,make_integer,make_float],
                 V <- [true,false,q,Wide,-Wide,-7,0,9,-1.5,0.0,1.0,<<>>,[],#{}]] ++
              [{make_integer,[A,B]} || A <- [-Wide,-5,0,8,10.0,no],B <- [Wide,4,-7,10.0,no]] ++
              [{make_cons,[Head,Tail]} || Head <- [Int,Small,Yes,Map,none],
                   Tail <- [nil,{t_cons,Yes,nil},Sequence,Int,none,any]],
    Inputs = [{make_type_from_value,[V]} || V <- Bad ++ [true,false,Wide,-Wide,undefined,1.2,
                   [1,2,false],[a,3|b],{a,ok,1},#{k=>#{x=>[]},v=>2.5},
                   lists:seq(1,40),list_to_tuple(lists:seq(1,18)),
                   maps:from_list([{I,I*I} || I <- lists:seq(1,65)])] ++
                   [<<0:N>> || N <- [0,1,2,3,7,8,15,16,24,32,64,128,254,256,512,519]]],
    Maps = [#{},#{1=>Small},#{1=>Yes,2=>Float},invalid],
    Fields = [{get_tuple_element,[I,Es]} || I <- [1,2,13,name],Es <- Maps] ++
             [{F,[I,V,Es]} || F <- [set_record_field,set_tuple_element], Es <- Maps,
                        I <- [1,2,12,13,name],V <- [Yes,Small,none,any]] ++
             [{update_tuple,[T,L]} || T <- [any,none,Pair,Empty,Map,{t_tuple,1,false,#{}},Dynamic],
                        L <- [[{1,Int}],[{2,any}],[{2,One},{3,Int}],[{1,none}],[],[bad],[{1,Yes}|bad]]],
    Data = types_external(Values ++ More),
    library_calls(M,lists:uniq(Unary ++ Pairs ++ Fold ++ Inputs ++ Outputs ++ Fields ++ Data)).

types_external(Types) ->
    Edge = 1 bsl 59,
    Values = Types ++ [{t_integer,{X,X}} || X <- [-Edge-1,-Edge,-Edge+1,Edge-1,Edge,Edge+1]] ++
                      [{t_bs_matchable,N} || N <- [0,1,2,8,16,63,128,254,255,256,257,bad]] ++
                      [{t_bitstring,N,false} || N <- [0,1,2,8,16,63,128,254,255,256,257,bad]],
    Bits = [1 bsl X || X <- lists:seq(0,12)] ++ [0,3,9,33,64+128,4095,8191],
    Headers = [<<T:16>> || T <- Bits] ++
              [<<U:16,V:64>> || U <- [16#2020,16#4020],V <- [-98,0,7,1 bsl 60]] ++
              [<<16#6020:16,-30:64,80:64>>] ++
              [<<16#8002:16,N>> || N <- [0,1,4,7,255]],
    Samples = Headers ++ [<<H/binary,1,2,3>> || H <- Headers] ++
              [<<>>,<<0>>,<<0:3>>,<<0:17>>,<<16#8001:16>>,<<16#2001:16,0:48>>,
               <<16#6020:16,0:120>>,<<16#40,1,0>>,<<1,2,3,4,5>>,<<0,1,0,2,0,4>>,none,0],
    [{encode_ext,[T]} || T <- Values] ++
    [{decode_ext,[D]} || D <- Samples] ++
    [{convert_ext,[V,D]} || V <- [0,2,3,4,5,old], D <- Samples].
