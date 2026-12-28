#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([File]) ->
    {ok, "29.2.1"} = version(),
    {ok, {gen, [{imports, Imports}]}} = beam_lib:chunks(code:which(gen), [imports]),
    Exports = lists:sort(gen:module_info(exports) -- [{module_info,0}, {module_info,1}]),
    Proc = lists:sort(proc_lib:module_info(exports) -- [{module_info,0}, {module_info,1}]),
    io:format("gen exports ~B imports ~p~n", [length(Exports), lists:usort([M || {M,_,_} <- Imports])]),
    Cases = [
        {name,[{local,a}]}, {name,[{global,{a,1}}]}, {name,[{via,test,<<1,2>>}]},
        {name,[wrong]}, {name,[{other,1}]}, {get_proc_name,[{local,wrong}]},
        {get_proc_name,[wrong]}, {unregister_name,[{local,wrong}]}, {unregister_name,[wrong]},
        {start,[server,nolink,bad,cb,[],[]]},
        {call,[missing_endpoint,tag,msg]}, {call,[missing_endpoint,tag,msg,0]},
        {call,[{missing_endpoint,node()},tag,msg,1]},
        {call,[{server,'missing@remote'},tag,msg,infinity]},
        {call,[wrong,tag,msg,invalid]}, {call,[wrong,tag,msg,-1]},
        {stop,[missing_endpoint]}, {stop,[missing_endpoint,normal,0]},
        {stop,[wrong,normal,invalid]}, {reply,[{bad,tag},1]}, {reply,[bad,yes]},
        {reqids_new,[]}, {reqids_size,[#{}]}, {reqids_size,[#{a => b}]},
        {reqids_size,[bad]}, {reqids_to_list,[#{}]}, {reqids_to_list,[#{a => {val,1}}]},
        {reqids_to_list,[bad]}, {reqids_add,[bad,label,#{}]},
        {send_request,[x,y,z,l,wrong]}, {check_response,[other,wrong]},
        {check_response,[other,#{},true]}, {check_response,[other,#{k => v},false]},
        {check_response,[{'DOWN',k,process,who,why},#{k => v},false]},
        {check_response,[{'DOWN',k,process,who,why},#{k => v},true]},
        {check_response,[other,#{},invalid]}, {check_response,[other,wrong,false]},
        {wait_response,[bogus,0]}, {wait_response,[#{},infinity,true]},
        {wait_response,[#{},-1,false]}, {wait_response,[#{},0.125,false]},
        {wait_response,[bogus,0.25]}, {wait_response,[bogus,{abs,-(1 bsl 64)}]},
        {wait_response,[bogus,{abs,1 bsl 64}]}, {wait_response,[bogus,1 bsl 32]},
        {wait_response,[#{a => b},0,false]}, {wait_response,[[],0,true]},
        {receive_response,[#{},0,true]}, {receive_response,[#{},-1,false]},
        {receive_response,[#{},4294967295,true]}, {receive_response,[#{},0,bad]},
        {receive_response,[#{bad => true},0,true]}, {receive_response,[bogus,wrong]},
        {receive_response,[bogus,0]}, {receive_response,[#{}, {abs,1.0},false]},
        {debug_options,[foo,[]]}, {debug_options,[foo,[{debug,[]}]]},
        {debug_options,[foo,[{debug,[trace]}]]}, {debug_options,[foo,[{debug,x,y}]]},
        {hibernate_after,[[]]}, {hibernate_after,[[{hibernate_after,123},{hibernate_after,456}]]},
        {hibernate_after,[[wrong,{other,1},{hibernate_after,anything}]]},
        {hibernate_after,[[{hibernate_after,1,2}]]}, {hibernate_after,[malformed]},
        {format_status_header,["Server",server]}, {format_status_header,["Server",{name,1}]},
        {'@wait_response_recv_opt',[missing_endpoint,tag,msg]},
        {format_status_header,[[],unicode]}, {format_status,[absent,normal,#{state => 42},[]]},
        {format_status,[absent,normal,#{state => #{n => 4}},undefined]}
    ],
    Rows = [{F,Args,observe(F,Args)} || {F,Args} <- Cases],
    ok = file:write_file(File, term_to_binary({Exports,Rows,Proc})),
    io:format("oracle cases ~B~n", [length(Rows)]).

version() ->
    {ok, Bin} = file:read_file(filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"])),
    {ok, string:trim(binary_to_list(Bin))}.

observe(F, Args) ->
    try apply(gen,F,Args) of
        Return -> {return,Return}
    catch
        Class:Reason:Trace -> {Class,Reason,[Frame || {gen,_,_,_}=Frame <- Trace]}
    end.
