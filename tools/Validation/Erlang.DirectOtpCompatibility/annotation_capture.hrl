%% Run the upstream test functions first. Observe only public calls made
%% into erl_anno from the test process. Reapply their inputs independently
%% so the compared guest stacks have the same boundary as other profiles.
annotation_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Validation/Erlang.DirectOtpCompatibility/annotation-inputs.json"),
    #{<<"Modules">> := [Input]} = json:decode(Plan),
    {erl_anno,Image,ImageSha,Exports,Imports,_} = pin(Root,Input),
    19 = length(Exports),
    [erlang,lists] = lists:usort([M || {M,_,_} <- Imports]),
    Suite = filename:join(Output,"erl_anno_SUITE.erl"),
    <<"226B0B4DEC466601980FDB3D74D946CAADFD4212689D9C35F7066B4E343C0D21">> = Source =
        hash(read(Output,"erl_anno_SUITE.erl")),
    {ok,erl_anno_SUITE,Binary,Warnings} =
        compile:file(Suite,[binary,deterministic,return_errors,return_warnings]),
    {module,erl_anno_SUITE} = code:load_binary(erl_anno_SUITE,Suite,Binary),
    ok = file:write_file(filename:join(Output,"erl_anno_SUITE.beam"),Binary),
    [{group,anno},{group,parse}] = erl_anno_SUITE:all(),
    [{anno,[],Primary},{parse,[],Parser}] = erl_anno_SUITE:groups(),
    10 = length(Primary),
    2 = length(Parser),
    {module,erl_anno} = code:ensure_loaded(erl_anno),
    SuiteCalls = [{Name,annotation_trace(Name)} || Name <- Primary ++ Parser],
    Calls = lists:append([Entries || {_,Entries} <- SuiteCalls]),
    Controls = annotation_controls(),
    Cases = library_calls(erl_anno,Calls ++ Controls),
    Exports = lists:usort([{F,length(A)} || {_,_,F,A,{value,_}} <- Cases]),
    Capture = {{erl_anno,Image,ImageSha,Exports,Imports,[]},[erlang,lists],Cases},
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    Bytes = term_to_binary([Capture],[deterministic,{minor_version,2}]),
    ok = file:write_file(filename:join(Output,"annotations.etf"),Bytes),
    Details = #{suiteSourceSha256 => Source,suiteImageSha256 => hash(Binary),captureSha256 => hash(Bytes),
                warnings => lists:sum([length(Items) || {_,Items} <- Warnings]),
                cases => [#{name => Name,calls => length(Rows)} || {Name,Rows} <- SuiteCalls],
                suiteCalls => length(Calls),controls => length(Controls),total => length(Cases),errors => Errors},
    ok = file:write_file(filename:join(Output,"annotations.json"),
                         [string:trim(iolist_to_binary(json:format(Details))),"\n"]),
    io:format("~p observed calls, ~p controls, ~p errors~n",[length(Calls),length(Controls),Errors]).

annotation_trace(Name) ->
    trace_public_calls(erl_anno_SUITE,erl_anno,19,Name).

trace_public_calls(Suite,Module,Exports,Name) ->
    {Pid,Ref} = spawn_monitor(fun() ->
        receive run -> ok = Suite:Name([]) end
    end),
    Pattern = {Module,'_','_'},
    try
        Matches = erlang:trace_pattern(Pattern,true,[global]),
        true = Matches >= Exports,
        1 = erlang:trace(Pid,true,[call,{tracer,self()}]),
        Pid ! run,
        receive
            {'DOWN',Ref,process,Pid,normal} -> ok;
            {'DOWN',Ref,process,Pid,Reason} -> error({Name,Reason})
        after 30000 -> error({timeout,Name})
        end,
        Tag = erlang:trace_delivered(all),
        trace_public_drain(Pid,Module,Tag,[])
    after
        erlang:trace_pattern(Pattern,false,[global])
    end.

trace_public_drain(Pid,Module,Tag,Acc) ->
    receive
        {trace,Pid,call,{Module,F,Args}} when F =/= module_info ->
            trace_public_drain(Pid,Module,Tag,[{F,Args}|Acc]);
        {trace_delivered,all,Tag} -> lists:reverse(Acc)
    after 5000 -> error(annotation_trace_timeout)
    end.

annotation_controls() ->
    Big = 1 bsl 130,
    Locations = [0,1,17,Big,{0,1},{2,3},{Big,Big},{1,0},{-1,1},{1,-1},
                 {1,2.0},{3.0,2},{1},{1,2,3},{bad,3},{3,bad},-1,-Big,0.0,1.0,[],bad,#{},<<0>>],
    Lists = [[{location,3}],[{location,{1,7}}],[{location,1},{location,2}],[{text,"s"}],
             [{location,1,extra},{text,"line"}],[{location},{text,"line"}],
             [{file,<<"name">>},{location,1}],[{file,"abc"},{file,"def"},{location,1}],
             [{generated,true},{record,true},{location,{4,7}}],
             [{generated,false},{record,false},{location,5}],[{unknown,1},{location,1}],
             [{location,bad}],[{location,{bad,1}}],[{location,0.2}],
             [{location,1}|tail],[{generated,true}|tail],[x|tail],[{}],[{location}],[{location,1,x}],
             [{record,true,x}],[{text,"ok",x}],[{file,"name",x}],[{end_location,{1,2},x}],
             [{generated,true,x}],[{text,<<"bad">>}],[{text,[1|bad]}],[{location,1},{text,[1|bad]}],
             [{location,1},{end_location,{4,4}},{text,"\n\n"}]],
    Texts = [[],[0],"x","x\n","\r\n","\n\r","a\n\nb",[$a,16#1F600,$b,$\n,16#301],
             [tab,{},#{},-1,65536,16#d800],[a|bad],<<>>,<<1:1>>,false],
    Inferred = [[{location,L},{text,T}] || L <- [1,{2,7},{Big,Big},bad,{bad,bad},1.5,{2.5,3.5}],T <- Texts],
    Read = [{F,[A]} || F <- [new,is_anno,column,end_location,file,generated,line,location,
                              record,text,to_term,from_term],A <- Locations ++ Lists],
    Extra = [{F,[A]} || F <- [is_anno,end_location], A <- Inferred],
    Changes = [{set_file,["f",[],<<>>,<<"file">>,<<1:1>>,false,no_name,[a|bad]]},
               {set_record,[true,false,0,1,1.0,ok,[],<<"true">>]},
               {set_generated,[true,false,0,1,1.0,ok,[],<<"false">>]},
               {set_location,Locations},{set_end_location,Locations},{set_line,Locations},
               {set_text,Texts}],
    Modify = [{F,[V,A]} || {F,Values} <- Changes,V <- Values,
              A <- [0,1,{2,5},-1,{0,0},bad,[],<<>>,#{},[{location,{2,9}}],
                    [{text,"t"},{location,1}],[{location,1},{location,2}],
                    [{generated,true},{record,true},{location,3}],[{item,1}],[x|bad],
                    [{generated,true}|bad],[{location,2}|bad],[{text,"sample",extra}]]],
    lists:uniq(Read ++ Extra ++ Modify).
