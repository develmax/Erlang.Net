%% A single public entry point of net_kernel. Keep the reference count
%% observable through the underlying erlang process flag in the same caller.
monitor_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    Source = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Kernel.Beam/Otp/src/net_kernel.erl"),
    <<"D207F1CB01933A288D90C20CF5545C754213814BAE95A3BA9638316AA25FDAA6">> = hash(Source),
    Image = read(Root,"src/Otp/Original/Foundation/Erlang.Otp.Kernel.Beam/Otp/ebin/net_kernel.beam"),
    {net_kernel,Image,_} = code:get_object_code(net_kernel),
    true = lists:member({monitor_nodes,1},net_kernel:module_info(exports)),
    Zero = erlang:process_flag(monitor_nodes,false),
    0 = Zero,
    Sequences = [[X] || X <- [true,false|samples()]] ++
        [[true,true],[true,false],[true,bad],[true,0,true],[true,true,false,true],
         [true,true,false,false],[true,#{},true,true],lists:duplicate(12,true)],
    Rows = [begin
        Values = [net_kernel:monitor_nodes(Flag) || Flag <- Flags],
        Previous = erlang:process_flag(monitor_nodes,true),
        Added = erlang:process_flag(monitor_nodes,false),
        0 = erlang:process_flag(monitor_nodes,false),
        {Flags,Values,Previous,Added}
    end || Flags <- Sequences],
    Path = filename:join(Output,"monitor.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary({hash(Image),Rows},[{minor_version,2}])),
    io:format("~p monitor sequences, ~p source calls~n",
              [length(Rows),lists:sum([length(S) || S <- Sequences])]).
