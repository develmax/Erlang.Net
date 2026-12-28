#!/usr/bin/env escript
%%! +S 1:1 +A 1
-mode(compile).

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(V),
    false=process_flag(trap_exit,true),
    Rows = [owner(Mode) || Mode <- [normal,kill,transfer]] ++ [trap(),retry(),{protocol,protocol()}],
    ok=file:write_file("ram_file_lifetime.etf",term_to_binary(Rows),[exclusive]),
    io:format("~w~n",[Rows]).

owner(Mode) ->
    Caller=self(),
    {Child,Ref}=spawn_monitor(fun()->
        {ok,F={file_descriptor,ram_file,Port}}=ram_file:open("abc",[read,write,binary]),
        {connected,Me}=erlang:port_info(Port,connected),
        true=Me=:=self(),
        case Mode of
            transfer -> true=erlang:port_connect(Port,Caller);
            _ -> ok
        end,
        Caller!{ready,F},
        receive done->ok end
    end),
    receive
        {ready,File={file_descriptor,ram_file,P}} ->
            {connected,Owner}=erlang:port_info(P,connected),
            Name=erlang:port_info(P,name),
            NoProcess=erlang:port_info(P,os_pid),
            case Mode of
                kill -> exit(Child,kill);
                _ -> Child!done
            end,
            receive
                {'DOWN',Ref,process,Child,Reason} ->
                    Result = [erlang:port_info(P)=/=undefined, ram_file:read(File,1),
                              ram_file:write(File,"X"),ram_file:get_file(File),ram_file:close(File),
                              erlang:port_info(P),drained(P)],
                    {Mode,Owner=:=Caller,Name,NoProcess,Reason,Result}
            after 10000->exit(missing_down)
            end;
        {'DOWN',Ref,process,Child,Problem} -> exit({opening_failed,Problem})
    after 10000->exit(missing_ready)
    end.

drained(Port)->
    receive {'EXIT',Port,_}->false after 0->true end.

trap()->
    {ok,F={file_descriptor,ram_file,P}}=ram_file:open(<<>>,[]),
    self()!unrelated,
    self()!{'EXIT',unrelated,kept},
    ok=ram_file:close(F),
    First=drained(P),
    ok=ram_file:close(F),
    Second=drained(P),
    Other=receive unrelated->true after 0->false end,
    Exit=receive {'EXIT',unrelated,kept}->true after 0->false end,
    {trap,First,Second,Other,Exit}.

retry()->
    {ok,F={file_descriptor,ram_file,P}}=ram_file:open("abc",[read,binary]),
    %% Exercise the transient enomem branch without exhausting the host.
    %% Both real read commands advance the file. Observe the queued reply too.
    self()!{P,{data,[1|"enomem"]}},
    Read=ram_file:read(F,1),
    Pending=receive {P,{data,[2,0,0,0,1|Data]}} -> Data after 10000 -> exit(missing_second_read) end,
    Position=ram_file:position(F,cur),
    {retry,Read,Pending,Position,ram_file:close(F)}.

protocol()->
    [response(Bytes)||Bytes<-[
      [0],[0|<<"payload">>],[1|"einval"],[3,0,0,0,23],[3,0,0,0,258],
      [3,0,0,0,1,2],[3,0,0,0],[3,0,0,0,a],[2,0,0,0,2,7,9],
      [2,0,0,0,2|<<"ok">>],[9,1,2,3],fake_exit]].

response(Bytes)->
    {ok,F={file_descriptor,ram_file,P}}=ram_file:open("abc",[read]),
    self()!case Bytes of fake_exit->{'EXIT',P,closed}; _->{P,{data,Bytes}} end,
    Result=try ram_file:get_size(F) of Value -> {returned,Value} catch Class:Reason -> {raised,Class,Reason} end,
    receive {P,{data,[3,0,0,0,3]}}->ok after 10000->exit(missing_live_reply) end,
    ok=ram_file:close(F),
    {Bytes,Result}.
