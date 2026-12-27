#!/usr/bin/env escript
-mode(compile).

main([Dir,Output]) ->
    preloaded=code:which(erl_tracer),
    {erl_tracer,Beam,_}=code:get_object_code(erl_tracer),
    {ok,{erl_tracer,[{imports,[{erlang,get_module_info,1},{erlang,get_module_info,2},
            {erlang,load_nif,2},{erlang,nif_error,1}]},{exports,Exports}]}}=beam_lib:chunks(Beam,[imports,exports]),
    {module,tracer_protocol}=code:load_abs(filename:join(Dir,"tracer_protocol")),
    Exports=lists:sort(tracer_protocol:metadata(exports)),
    [{enabled,3},{trace,5}]=tracer_protocol:metadata(nifs),
    [{module,erl_tracer},{exports,_},{attributes,[]},{compile,[]},{md5,<<_:128>>}]=tracer_protocol:metadata(),
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),run()} end),
    Result=receive
        {Pid,X} -> receive {'DOWN',Ref,process,Pid,Why} -> normal=Why,X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,E} -> error({failed,E})
    after 60000 -> error(timeout)
    end,
    {_,Rows}=Result,
    ok=file:write_file(Output,term_to_binary(Result)),
    io:format("ok oracle rows=~p errors=~p events=~p~n",[length(Rows),
        length([C || {_,_,{C,_,_},_} <- Rows]),length([M || {_,_,_,M} <- Rows, M=/=none])]).

run() ->
    Self=self(),
    {Dead,Ref}=spawn_monitor(fun()->ok end),
    receive {'DOWN',Ref,process,Dead,normal}->ok end,
    {ok,Loaded}=erl_ddll:loaded_drivers(),
    true=lists:member("ram_file_drv",Loaded),
    Port=open_port({spawn,ram_file_drv},[binary]),
    {output,0}=erlang:port_info(Port,output),
    Inputs=[{behaviour_info,[Value]} || Value <- [callbacks,optional_callbacks,other,1,{},#{}]]++
       [{metadata,[Key]} || Key <- [module,exports,functions,attributes,native,native_addresses,other,1]]++
       [{on_load,[]},{indirect,[enabled,[trace_status,Self,undefined]]}]++
       [{enabled,[Tag,State,Tracee]} ||
              Tag <- [trace_status,send,seq_trace,{},12],
              State <- [Self,Dead,Port,undefined,false,[],{erl_tracer,Self},#{},<<"payload">>],
              Tracee <- [Self,Port,undefined]]++
       [{trace,[Tag,Self,label,{payload,1},Options]} ||
              Tag <- [send,seq_trace,receive_event,{tag,1}],
              Options <- [[],false,{},0,#{},#{unknown=>123},
                         #{extra=>false},#{match_spec_result=>false},#{scheduler_id=>[]},
                         #{extra=>{extra,1},match_spec_result=>true,scheduler_id=>2},
                         #{match_spec_result=>ok,scheduler_id=>false},
                         #{timestamp=>bad_option},#{timestamp=>false},#{timestamp=>monotonic},
                         #{timestamp=>strict_monotonic},#{timestamp=>timestamp},
                         #{timestamp=>timestamp,extra=>extra,match_spec_result=>42,scheduler_id=>3}]]++
       [{trace,[send,Self,Self,binary:copy(<<7,9>>,512),#{extra=>Dead}]},
        {trace,[send,Self,Self,final,#{}]},
        {trace,[send,Port,one,two,#{}]},
        {trace,[seq_trace,Port,one,two,#{match_spec_result=>false}]},
        {trace,[send,Port,one,two,#{timestamp=>bad_option}]}]++
       [{trace,[send,To,Self,ignored,#{}]} || To <- [Dead,other,[],undefined,{erl_tracer,Self}]]++
       [{indirect,[trace,[call,Self,Self,late,#{scheduler_id=>2}]]}],
    Rows=[row(Input,Self,Dead,Port) || Input <- Inputs],
    true=erlang:port_close(Port),
    More=[row(Input,Self,Dead,Port) || Input <- [
        {enabled,[trace_status,Port,Port]},{enabled,[send,Port,Port]},
        {trace,[call,Port,one,two,#{}]}]],
    {message_queue_len,0}=process_info(Self,message_queue_len),
    Tracer=spawn(fun()->receive Msg->Self!{observed,Msg} end end),
    false=seq_trace:set_system_tracer({erl_tracer,Tracer}),
    Tracer=seq_trace:get_system_tracer(),
    0=seq_trace:set_token(label,73),
    false=seq_trace:set_token(print,true),
    ok=seq_trace:print(event),
    {4,73,1,Self,0}=seq_trace:get_token(),
    true=seq_trace:reset_trace(),
    receive {observed,{seq_trace,73,{print,{0,1},Self,[],event}}}->ok after 5000->error(seq_trace) end,
    seq_trace:set_system_tracer(false),
    {erl_tracer,Rows++More}.

row({F,A},Self,Dead,Port) ->
    Result=try apply(tracer_protocol,F,A) of
        Value -> {ok,Value}
    catch C:E:S -> {C,E,[X || {M,_,_,_}=X <- S, M=:=erl_tracer orelse M=:=erlang]} end,
    Delivery=case {F,A} of
        {trace,[_,Self,_,_,Opts]} -> delivery(Opts);
        {trace,[_,Port,_,_,_]} -> erlang:port_info(Port,output);
        {indirect,[trace,[_,Self,_,_,Opts]]} -> delivery(Opts);
        _ -> none
    end,
    encode({F,A,Result,Delivery},Self,Dead,Port).

delivery(#{timestamp:=Value}) when Value=:=bad_option; Value=:=false -> none;
delivery(Opts) ->
    Msg=receive X -> X after 5000 -> error({missing,Opts}) end,
    case Opts of
        #{timestamp:=Kind} ->
            Last=tuple_size(Msg),
            Stamp=element(Last,Msg),
            case {Kind,Stamp} of
                {monotonic,N} when is_integer(N) -> ok;
                {strict_monotonic,{N,U}} when is_integer(N),is_integer(U) -> ok;
                {timestamp,{A,B,C}} when is_integer(A),is_integer(B),is_integer(C),A>0,
                        B>=0,B<1000000,C>=0,C<1000000 -> ok
            end,
            true=(get(Kind)=:=undefined orelse
                (Kind=:=monotonic andalso get(Kind)=<Stamp) orelse get(Kind)<Stamp),
            put(Kind,Stamp),
            setelement(Last,Msg,{checked,Kind});
        _ -> Msg
    end.

encode(S,S,_,_)->'$self';
encode(D,_,D,_)->'$dead';
encode(P,_,_,P)->'$port';
encode(T,S,D,P) when is_tuple(T)->list_to_tuple([encode(V,S,D,P)||V<-tuple_to_list(T)]);
encode(M,S,D,P) when is_map(M)->maps:from_list([{encode(K,S,D,P),encode(V,S,D,P)}||{K,V}<-maps:to_list(M)]);
encode([H|T],S,D,P)->[encode(H,S,D,P)|encode(T,S,D,P)];
encode(T,_,_,_)->T.
