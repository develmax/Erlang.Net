#!/usr/bin/env escript
%%! +S 1:1 +A 1
-mode(compile).

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(V),
    false = process_flag(trap_exit, true),
    Exports = lists:sort([{F,N} || {F,N} <- ram_file:module_info(exports), F =/= module_info]),
    18 = length(Exports),
    Groups = [{G,run(Ops,#{},[])} || {G,Ops} <- scenarios()],
    {ok,File} = file:open("ram_file_contract.etf",[write,binary,exclusive]),
    ok=file:write(File,term_to_binary({Exports,Groups})),
    ok=file:close(File),
    [io:format("~p ~p~n",[Name,length(Rows)]) || {Name,Rows} <- Groups],
    io:format("~p operations~n",[lists:sum([length(R) || {_,R} <- Groups])]).

run([],Files,Acc) ->
    true=lists:all(fun({file_descriptor,ram_file,P})-> erlang:port_info(P) =:= undefined end,
                   maps:values(Files)),
    lists:reverse(Acc);
run([{Target,Args}|Rest],Files,Acc) ->
    {M,F,Slot} = case Target of
        {open,Module,S} -> {Module,open,S};
        {Module,Function} -> {Module,Function,none};
        Function -> {ram_file,Function,none}
    end,
    Values = [maps:get(A,Files,A) || A <- Args],
    {Observation,Next} =
        try erlang:apply(M,F,Values) of
            {ok,{file_descriptor,ram_file,P}=Handle} when is_port(P), Slot=/=none ->
                {connected,Owner}=erlang:port_info(P,connected),
                true=Owner=:=self(),
                false=maps:is_key(Slot,Files),
                {{returned,{ok,ram_file}}, Files#{Slot=>Handle}};
            Value -> {{returned,Value}, Files}
        catch
            Class:Reason:Stack ->
                Extra = case Stack of
                    [{ram_file,F,Frame,Location}|_] ->
                        {ram_file,F,case is_list(Frame) of true->length(Frame); false->Frame end,
                         proplists:get_value(line,Location)};
                    _ -> other
                end,
                {{raised,Class,Reason,Extra},Files}
        end,
    run(Rest,Next,[{M,F,Slot,Args,Observation}|Acc]).

open(Data,Opts)-> {{open,ram_file,a},[Data,Opts]}.
close()->{close,[a]}.
snapshot()->[{get_size,[a]},{get_file,[a]},{position,[a,cur]}].

modes(Opts)->
    [open([97,<<98,99>>],Opts)] ++ snapshot() ++ [
        {read,[a,0]},{pread,[a,2,0]},{pread,[a,-1,1]},{pwrite,[a,-1,"X"]},
        {pread,[a,4,2]},{read,[a,1]},{position,[a,cur]},{write,[a,[<<88>>]]},
        {position,[a,cur]},{truncate,[a]}] ++ snapshot() ++
        [{sync,[a]},{datasync,[a]},close()].

scenarios()->
    [{{modes,Opts},modes(Opts)} || Opts <- [[],[read],[write],[binary],[read,write],
        [write,binary],[read,write,binary],[binary,binary,ram,read,read]]] ++
    [{empty,[open(<<>>,[read,write,binary]),{read,[a,1]},{read,[a,0]},{pread,[a,8,0]},
        {get_file,[a]},{get_size,[a]},{write,[a,[]]},close()]},
     {invalid,[open([256],[]), open(bad,[write]),open("abc",[binary,list]),open([],[read|bad]),
        open("abc",read),open("abc",[compressed]),open("abc",[raw]),
        {{open,file,a},["data",[ram,raw]]},
        {get_file,[{file_descriptor,other,bad}]},{get_size,[{file_descriptor,other,bad}]},
        {advise,[{file_descriptor,other,bad},0,0,normal]},{allocate,[{file_descriptor,other,bad},0,0]},
        {get_size,[bad]},{get_file,[bad]},{close,[bad]},{read,[bad,1]},{write,[bad,[]]},
        {sync,[bad]},{datasync,[bad]},{truncate,[bad]},{position,[bad,bof]},
        {pread,[bad,[]]},{pread,[bad,1,2]},{pwrite,[bad,[]]},{pwrite,[bad,1,[]]},
        {ipread_s32bu_p32bu,[bad,0,1]},{copy,[bad,bad,1]},{advise,[bad,0,1,normal]},
        {allocate,[bad,0,1]}]},
     {future,[open("abc",[read,write,binary]),{pwrite,[a,6,<<>>]},{get_file,[a]},
        {position,[a,cur]},{position,[a,8]},{write,[a,[]]},{get_size,[a]},{get_file,[a]},
        {position,[a,9]},{truncate,[a]},{get_file,[a]},{position,[a,1]},{truncate,[a]},
        {pwrite,[a,5,"B"]}] ++ snapshot() ++ [close()]},
     {pages,[open(<<>>,[read,write,binary]),
        {pwrite,[a,1022,<<"ABCDEF">>]},{pwrite,[a,4094,"uvwxyz"]},{get_size,[a]},
        {pread,[a,1020,12]},{pread,[a,4090,15]},{pread,[a,2047,7]},
        {position,[a,1025]},{truncate,[a]},{get_size,[a]},
        {pwrite,[a,4098,<<"!">>]},{pread,[a,1020,12]},{pread,[a,4090,15]},
        {position,[a,1024]},{truncate,[a]},{pwrite,[a,1030,<<"!">>]},
        {pread,[a,1020,11]},{position,[a,cur]},{get_size,[a]},close()]},
     {vectors,[open("abc",[read,write]),{pread,[a,[{0,1},{2,0},{8,1}]]},{pread,[a,[]]},
        {pwrite,[a,[{0,<<"1">>},{2,256}]]},{get_file,[a]},
        {pwrite,[a,[{0,<<"2">>},{2147483648,<<"X">>}]]},{get_file,[a]},
        {pwrite,[a,[{0,<<"3">>},{-1,<<"X">>}]]},{get_file,[a]},
        {pwrite,[a,[{0,"Y"}|bad]]},{get_file,[a]},{pread,[a,[{1,1}|bad]]},{pwrite,[a,[]]},
        {pwrite,[a,0,65]},{write,[a,65]},{get_file,[a]},
        {pwrite,[a,[{2,[<<1>>,[2]|<<3>>]},{1,"zz"},{0,"a"}]]},{pread,[a,[{0,4},{2,3},{5,0}]]},
        {pread,[a,[{1,-1}]]},{pread,[a,[{-2147483649,1}]]},{pread,[a,[{a,1}]]},{pread,[a,bad]},
        {pwrite,[a,[{bad,<<>>}]]},{pwrite,[a,bad]},{pwrite,[a,bad,"b"]},{pread,[a,a,1]},
        {pread,[a,1,-1]},{pread,[a,1,2147483648]},close()]},
     {limits,[open("abc",[read,write]),
        {position,[a,2147483647]},{position,[a,{cur,1}]},{position,[a,cur]},
        {position,[a,{cur,2147483647}]},{position,[a,{cur,1}]},{position,[a,cur]},
        {position,[a,{cur,-2147483648}]},{position,[a,{bof,-2147483648}]},
        {position,[a,2147483648]},{position,[a,{eof,-1}]},{position,[a,bad]},
        {position,[a,{bad,2147483648}]},{position,[a,bof]},{read,[a,2147483648]},
        {pread,[a,2147483648,1]},{pwrite,[a,-2147483649,"z"]},{read,[a,-1]},
        {read,[a,atom]},{read,[a,1.0]},close()]},
     {hints,[open(<<>>,[binary])] ++ [{advise,[a,-1,1 bsl 70,A]} ||
        A <- [normal,random,sequential,will_need,dont_need,no_reuse,unknown]] ++
        [{allocate,[a,-1,-2]},{allocate,[a,1 bsl 120,1 bsl 100]},{get_file,[a]},
         {advise,[a,bad,0,bad]},{advise,[a,1,1.5,normal]},{allocate,[a,0,bad]},close()]},
     {stale,[open(<<>>,[binary]),close(),close(),{read,[a,1]},{write,[a,bad]},{write,[a,"ok"]},
        {pread,[a,[]]},{pwrite,[a,[{0,"ok"}]]},{get_file,[a]},{get_size,[a]},
        {sync,[a]},{datasync,[a]},{truncate,[a]},{position,[a,0]},{advise,[a,0,0,normal]},
        {allocate,[a,0,4]}]},
     {indirect,[open(<<3:32,8:32,"abc">>,[read,binary]),{ipread_s32bu_p32bu,[a,0,3]},
        {ipread_s32bu_p32bu,[a,0,2]},{ipread_s32bu_p32bu,[a,0,infinity]},
        {ipread_s32bu_p32bu,[a,5,12]},{ipread_s32bu_p32bu,[a,-1,3]},
        {{file,ipread_s32bu_p32bu},[a,0,4]},close()]},
     {copy,[open("abcdef",[read]), {{open,ram_file,b},[<<>>,[read,write,binary]]},
        {copy,[a,b,2]},{copy,[a,b,0]},{copy,[a,b,infinity]},{copy,[a,b,-1]},{get_file,[b]},
        {position,[a,bof]},{position,[b,bof]},{{file,copy},[a,b,4]},{get_file,[b]},
        close(),{close,[b]}]},
     {file,[{{open,file,a},[<<"abc">>,[ram,read,write,binary]]},{{file,read},[a,2]},
        {{file,position},[a,bof]},{{file,write},[a,"xyz"]},{{file,pread},[a,0,3]},
        {{file,pwrite},[a,[{0,"0"},{2,"2"}]]},{{file,pread},[a,[{0,1},{1,2},{4,1}]]},
        {{file,advise},[a,0,1,will_need]},{{file,allocate},[a,0,3]},{{file,sync},[a]},
        {{file,datasync},[a]},{{file,position},[a,1]},{{file,truncate},[a]}] ++ snapshot()
        ++ [{{file,close},[a]}]}].
