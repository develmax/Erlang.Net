%% Generic recursive call shapes, an OTP compiler instruction corpus and
%% XML Schema base64 lexical categories, all observed on the same release.
traversal_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"TraversalModules">> := Modules} = json:decode(Plan),
    {lists,ListImage,_} = code:get_object_code(lists),
    ListImage = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam"),
    <<"8941092DC34F0470CD404979E1890DF514D83F2EEB3B0AA8A276553E76471262">> = hash(ListImage),
    4 = length(Modules),
    Core = [traversal_module(Root,Row) || Row <- Modules],
    Captures = [erlang:append_element(Row,Deps) || {Row,Deps} <- Core],
    Exports = lists:sort([{M,F,A} || {{M,_,_,Api,_,_},_} <- Core, {F,A} <- Api]),
    10 = length(Exports),
    {Client,Selected,ConsumerCases} = consumer(Exports,[Row || {Row,_} <- Core]),
    File = filename:join(Output,"traversal.etf"),
    ok = filelib:ensure_dir(File),
    ok = file:write_file(File,term_to_binary(Captures,[{minor_version,2}])),
    ok = file:write_file(filename:join(Output,"traversal-consumer.etf"),
                         term_to_binary({Client,Selected,ConsumerCases,[]},[{minor_version,2}])),
    Cases = lists:append([Tests || {{_,_,_,_,_,Tests},_} <- Core]),
    N = length([exception || {_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p traversal modules, ~p entries, ~p calls, ~p errors, ~p connected calls~n",
              [length(Modules),length(Exports),length(Cases),N,length(ConsumerCases)]).

traversal_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    case maps:find(<<"CallbackFingerprint">>,Input) of
        {ok,Unique} ->
            Unique = binary:encode_hex(M:module_info(md5)),
            try M:replace_labels([{select,kind,x,{f,0},[a|bad]}],[],#{},missing) of
                _ -> error(expected_fun)
            catch error:function_clause:S ->
                [{lists,map_1,[Callback,bad],_}|_] = S,
                {name,'-replace_labels_1/4-anonymous-0-'} = erlang:fun_info(Callback,name),
                {new_index,0} = erlang:fun_info(Callback,new_index),
                {arity,1} = erlang:fun_info(Callback,arity),
                {env,[#{},missing]} = erlang:fun_info(Callback,env)
            end;
        error -> ok
    end,
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Deps = lists:usort([D || {D,_,_} <- Imports,D =/= erlang]),
    Cases = [{F,Args,call(M,F,Args)} || {F,A} <- Exports, Args <- traversal_args(M,F,A)],
    Exports = lists:usort([{F,length(Args)} || {F,Args,{value,_}} <- Cases]),
    {{M,Image,Sha,Exports,Imports,Cases},Deps}.

traversal_args(ct_master_status,handle_event,2) ->
    [[{event,Name,Node,Data},State] || Name <- [ok,start,done], Node <- [node,undefined],
                                       Data <- samples(), State <- [state,{state,[]}]] ++
        [[X,{state,[]}] || X <- [{event},{event,1,2},{event,a,b,c,d},{other,a,b,c}|samples()]];
traversal_args(ct_master_status,_,A) ->
    [lists:duplicate(A,X) || X <- samples()];
traversal_args(xmerl_b64Bin_scan,scan,1) ->
    [[X] || X <- samples()] ++
    [[[X]] || X <- lists:seq(0,255) ++ [16#10FFFF,-1,1 bsl 90]] ++
    [[[X,$A]] || X <- [float(N) || N <- lists:seq(0,255)]] ++
    [["A Q g w " ++ [X]] || X <- lists:seq(0,127)] ++
    [[S] || S <- ["A","VGFibGU=","QXl6==","A== =", "   A", "A   ","A?",[65|bad],
                   [32|bad],[32,32|bad],lists:duplicate(2049,$Q)]];
traversal_args(beam_utils,split_even,1) ->
    [[List] || List <- samples() ++ [lists:seq(1,N) || N <- lists:seq(0,32)] ++
                             [[a,b|improper],lists:seq(1,4096),lists:seq(1,4097)]];
traversal_args(beam_utils,replace_labels,4) ->
    label_cases();
traversal_args(beam_flatten,module,2) ->
    [[X,[]] || X <- samples()] ++
    [flat_args(Fs) || Fs <- [[],bad,[bad],[{function,a,1,1,[]}|bad],[{other,a,1,1,[]}]]] ++
    [flat_code(Is) || Is <- [bad,[ignore|bad],[{block,bad}],[{block,[bad]}],
                             [{block,[{set,[],[],{alloc,3,bad}}]}],
                             [{block,[{set,[],[],{alloc,3,{nozero,1,2,bad}}}]}],
                             lists:duplicate(2049,ignore)]] ++
    [flat_code([{label,1},{block,Is},return]) || Is <- flat_blocks()] ++
    [flat_args(lists:duplicate(N,{function,name,0,1,[return]}) ++ Tail)
     || N <- lists:seq(1,12), Tail <- [[bad],bad,[{function,name,0,2,[{block,[bad]}]}]]].

label_cases() ->
    A = [12,31],
    B = [20,21],
    C = fun lists:reverse/1,
    Wrong = fun lists:reverse/2,
    D = #{0 => zero,0.0 => float_zero,1 => one,1.0 => float_one,A => found},
    S = fun(Vs) -> {select,which,reg,{f,A},Vs} end,
    All = label_instructions(A) ++ label_instructions(B),
    [[[I],[acc],D,C] || I <- All ++ lists:append([label_instructions(L) || L <- [0,0.0,1,1.0]])] ++
    [[All,[],D,C],[lists:reverse(All),[tail],D,C],
     [lists:duplicate(2049,{jump,{f,A}}),[],D,bad],
     [lists:duplicate(1024,{jump,{f,B}}),[],D,C],
     [[{jump,{f,B}}],[],bad,C],[[{jump,{f,A}}],[],D,Wrong]] ++
    [[[I],[],D,F] || I <- label_instructions(B),F <- [bad,Wrong]] ++
    [[[S(Vs)],[],D,F] || F <- [bad,Wrong,C],
                        Vs <- [[{f,B}],[{f,A},{f,B}],[a,{f,B}],[a,b,{f,B}],
                               [a,b,c,d,{f,B}],[a|bad],[a,b|bad],bad,[],[x,{f,A}]]] ++
    [[X,[tail],D,bad] || X <- samples()] ++
    [[[{jump,{f,X}}],[tail],#{X=>X},bad] || X <- samples()].

label_instructions(L) ->
    F = {f,L},
    [{test,is_atom,F,[x]},{test,op,F,4,[a],dst},
     {select,kind,x,F,[other,11,F,F]},{'try',r,F},{'catch',r,F},{jump,F},
     {loop_rec,F,x},{loop_rec_end,F},{wait,F},{wait_timeout,F,timeout},
     {bif,name,F,[],r},{gc_bif,name,F,4,[x],r},{call,1,F},{call_fun2,F,2,fn},
     {make_fun3,F,1,2,3,4},{bs_create_bin,F,0,1,2,dst,{list,[a]}},
     {put_map,F,assoc,src,dst,0,[]},{get_map_elements,F,src,[]},
     {put_record,F,name,src,dst,1,[]},{get_record_elements,F,src,[]},
     {bs_start_match4,F,1,src,dst},{bs_match,F,ctx,[rule]},ignore,{jump,other}].

flat_args(Fs) -> [{example,[{start,0}],[],#{line => 1},Fs,9},[]].
flat_code(Is) -> flat_args([{function,start,0,1,Is}]).

flat_blocks() ->
    A = {x,0},
    B = {y,1},
    Fail = {f,0},
    S = [{set,[A],[B],{bif,is_integer,Fail}},
         {set,[A],[A,B],{alloc,1,{gc_bif,'+',Fail}}},
         {set,[A],[B],move},{set,[A],[B],fmove},{set,[A],[B],fconv},
         {set,[A],[A,B],put_list},{set,[A],[B,A],put_tuple2},
         {set,[B],[A],{get_tuple_element,1}},{set,[A],[B],get_hd},
         {set,[A],[B],get_tl},{set,[A],[B,one,two],{alloc,2,{put_map,assoc,Fail}}},
         {set,[],[],remove_message},{set,[],[],{line,42}},
         {set,[],[],{executable_line,4,8}},{set,[A,B],[A,B],swap}],
    Alloc = [{set,[],[],{alloc,2,X}} || X <- [{nozero,nostack,4,[]},
              {nozero,1,0,[{init,A}]},{nozero,2,3,[{init,A},{init,B}]}]],
    Debug = [{set,[],[A],{debug_line,2,4,0,Info}}
             || Info <- [#{frame_size => entry},#{frame_size => 0},#{}|samples()]],
    Invalid = [{set,[A,B],[B,A],swap},{set,[1,2],[1.0,2],swap},{set,[A],[],move}],
    All = S ++ Alloc ++ Debug,
    [[],All,lists:reverse(All)] ++ [[I] || I <- All ++ Invalid] ++
        [[{set,[A],[X],move},{set,[B],[A,X],put_list}] || X <- samples()].
