%% OTP is invoked only by capture.escript. The guest callback projections
%% preserve the release function identity and order of captured terms.
language_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Validation/Erlang.DirectOtpCompatibility/language-inputs.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Modules">> := Rows, <<"SupportingImages">> := Extra} = json:decode(Plan),
    [io,io_lib_format,io_lib_pretty] = [element(1,pin(Root,Input)) || Input <- Extra],
    Context = case os:getenv("OTP_TEST_FEATURES") of "true" -> test_features; _ -> release end,
    Profile = [language_module(Root,Row) || Row <- Rows],
    [erl_features,erl_scan,io_lib,epp] = [M || {M,_,_} <- Profile],
    53 = lists:sum([length(Api) || {_,Api,_} <- Profile]),
    Payload = {Context,Profile},
    false = language_live(Payload),
    Bytes = term_to_binary(Payload,[deterministic,{minor_version,2}]),
    ok = file:write_file(filename:join(Output,"language.etf"),Bytes),
    Info = #{otp => <<"29.2.1">>,erts => <<"17.1.4">>,profile => Context,
             manifestSha256 => hash(Plan),captureSha256 => hash(Bytes),
             modules => [#{name => M,entries => length(Api),calls => length(Calls),
                           exceptions => length([error || {_,_,{exception,_,_,_}} <- Calls])}
                         || {M,Api,Calls} <- Profile]},
    ok = file:write_file(filename:join(Output,"language.json"),
                         [string:trim(iolist_to_binary(json:format(Info))),"\n"]),
    io:format("~p ~s ~p~n",[Context,hash(Bytes),maps:get(modules,Info)]).

language_module(Root,#{<<"Selected">> := Names} = Input) ->
    {M,_,_,Exports,_,_} = pin(Root,Input),
    Api = [{F,A} || {F,A} <- Exports,lists:member(fa(F,A),Names)],
    true = lists:sort(Names) =:= lists:sort([fa(F,A) || {F,A} <- Api]),
    Cases = [{F,Args,language_project(language_call(M,F,Args))} || {F,Args} <- language_cases(M)],
    Api = lists:usort([{F,length(A)} || {F,A,_} <- Cases]),
    Api = lists:usort([{F,length(A)} || {F,A,{value,_}} <- Cases]),
    {M,Api,Cases}.

language_call(erl_features,F,Args)
        when F =:= init_parse_state; F =:= update_parse_state; F =:= keyword_fun ->
    Params = lists:droplast(Args) ++ [fun erlang:is_integer/1],
    case call(erl_features,F,Params) of
        {value,{ok,{Active,Test}}} ->
            Words = ['maybe','else','unless','ifn','while','until','return',missing,0,foo,23.5],
            {value,{ok,{Active,Test},[Test(Word) || Word <- Words]}};
        Other -> Other
    end;
language_call(M,F,Args) -> call(M,F,Args).

language_project(Fun) when is_function(Fun) ->
    {module,M} = erlang:fun_info(Fun,module),
    {name,N} = erlang:fun_info(Fun,name),
    {arity,A} = erlang:fun_info(Fun,arity),
    case erlang:fun_info(Fun,type) of
        {type,external} -> {external,M,N,A};
        {type,local} ->
            {index,I} = erlang:fun_info(Fun,index),
            {new_uniq,D} = erlang:fun_info(Fun,new_uniq),
            {env,Env} = erlang:fun_info(Fun,env),
            {local,M,N,A,I,D,language_project(Env)}
    end;
language_project([X|Xs]) -> [language_project(X)|language_project(Xs)];
language_project(T) when is_tuple(T) -> list_to_tuple([language_project(X) || X <- tuple_to_list(T)]);
language_project(M) when is_map(M) ->
    maps:from_list([{language_project(K),language_project(V)} || {K,V} <- maps:to_list(M)]);
language_project(X) -> X.

language_live(T) when is_function(T); is_pid(T); is_port(T); is_reference(T) -> true;
language_live([H|T]) -> language_live(H) orelse language_live(T);
language_live(T) when is_tuple(T) -> language_live(tuple_to_list(T));
language_live(T) when is_map(T) -> language_live(maps:to_list(T));
language_live(_) -> false.

language_cases(erl_features) -> feature_inputs();
language_cases(erl_scan) -> scanner_metadata_inputs();
language_cases(io_lib) -> writer_inputs();
language_cases(epp) -> preprocessor_inputs().

feature_inputs() ->
    Names = erl_features:all(),
    Choices = erl_features:configurable(),
    [First|_] = Choices,
    Bad = [unknown,'maybe',{},[x],<<1:1>>,false,[],1,1.0],
    Details = [{F,[V]} || V <- Names ++ Bad,F <- [info,short,long,keywords]],
    Options = [[],[other,unused], [ignore,{feature,ignored,other}],
               [{feature,all,enable}], [{feature,all,disable}],
               [{feature,all,enable},{feature,First,disable}],
               [{feature,First,disable},{feature,all,enable}],
               [{feature,First,disable},{feature,First,enable},{feature,First,enable}],
               [{feature,First,enable},{feature,First,disable},{feature,First,disable}],
               [{feature,unknown,disable},{feature,unknown,enable}],
               [{feature,permanent_ftr,disable},{feature,unknown,enable}],
               [{feature,First,enable}|invalid],bad] ++
              [[{feature,X,Op}] || X <- Names ++ Bad,Op <- [enable,disable]],
    Init = [{F,[Opts,is_integer]} || F <- [keyword_fun,init_parse_state],Opts <- Options],
    Update = [{F,[Op,V,Current,is_integer]} || F <- [keyword_fun,update_parse_state],
              Op <- [enable,disable,unexpected], V <- Names ++ [unknown,all],
              Current <- [[],[First],[First,First],bad,[other|tail]]],
    Kind = [invalid_features,not_configurable,incorrect_features,bad],
    Format = [{format_error,[{K,L}]} || K <- Kind,L <- [[],[foo],[foo,bar],[foo,bar,baz],[foo|bad],bad]],
    Info = [{error_info,#{module => erl_features,cause => #{1 => "unknown feature"}}}],
    Two = [{format_error,[invalid_feature,Stack]} || Stack <-
           [[{erl_features,info,[missing],Info}],[],[bad],[{m,f,1,[]}],
            [{m,f,1,[{error_info,#{}}]}],[{m,f,1,[{error_info,#{cause => bad}}]}]]],
    [{F,[]} || F <- [all,enabled,keywords,configurable]] ++ Details ++ Init ++ Update ++
    Format ++ [{format_error,[bad]}] ++ Two.

scanner_metadata_inputs() ->
    Fixed = ['after','begin','case','try','cond','catch','andalso','orelse','end','fun','if',
             'let','of','receive','when','bnot','not','div','rem','band','and','bor','bxor','bsl',
             'bsr','or','xor'],
    More = ['maybe','else','unless','while','until','ifn',record,'return',bad,[],1,<<"if">>,{}],
    Words = [{F,[Word]} || F <- [reserved_word,f_reserved_word],Word <- Fixed ++ More],
    Annotations = [1,{2,3},[{location,8},{text,"run"}],[{location,{2,5}},{text,"a\nb"}],
                   [{generated,true},{location,9}],[],[x|tail],bad,-1,{0,0}],
    Tokens = lists:append([[{atom,A,hello},{'+',A},{bad,A,word,extra}] || A <- Annotations]) ++
             [{},[],[a],ok,{x},0,<<"token">>],
    Details = [{F,[V]} || F <- [line,column,location,end_location,text,category,symbol],V <- Tokens],
    Continuations = [{continuation_location,[{erl_scan_continuation,a,C,b,L,c,d,e}]} ||
                     C <- [no_col,1,0,bad],L <- [1,0,-9,bad]] ++
                    [{continuation_location,[X]} || X <- [{},[],bad,{erl_scan_continuation,1}]],
    Descriptors = [{unterminated,char},indentation,white_space,string_concat,unexpected,
                   {illegal,atom},{illegal,integer},{illegal,{tuple,2}},{base,1},{base,80},
                   {other,[foo,42,<<"hi">>]}, {something,1.25}, {unterminated,bad,[]},
                   {unterminated,{sigil,1,3},"bad"}] ++
                  [{unterminated,What,Head} || What <- [atom,string,{string,3},{sigil,s,40,41},{sigil,b,4}],
                                                Head <- [[],"abc","a\n\"\t'","λ😀",[1,2|bad]]],
    Words ++ Details ++ Continuations ++ [{format_error,[X]} || X <- Descriptors].
