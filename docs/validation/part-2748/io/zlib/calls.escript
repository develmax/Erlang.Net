#!/usr/bin/env escript
%% SPDX-License-Identifier: Apache-2.0
%%! +S 2:2 +A 2
-mode(compile).

%% Capture remote zlib calls made by the unmodified callback in a dedicated VM.
%% Only the process below is traced. Neither its input nor its results change.
main([Target]) ->
    Owner = self(),
    Worker = spawn_link(fun() ->
        receive run -> ok end,
        ok = zlib_SUITE:api_deflateParams([]),
        Owner ! {done,self()},
        receive accepted -> ok end
    end),
    Session = trace:session_create(zlib_parameters, self(), []),
    try
        1 = trace:process(Session, Worker, true, [call]),
        Count = trace:function(Session, {zlib,'_','_'}, [{'_',[],[{return_trace}]}], []),
        true = Count > 0,
        Worker ! run,
        receive {done,Worker} -> ok after 60000 -> error(timeout) end,
        Ref = trace:delivered(Session,Worker),
        receive {trace_delivered,Worker,Ref} -> ok after 5000 -> error(delivery) end,
        Worker ! accepted,
        {Rows,Groups} = collect(Worker,none,[],[],0),
        io:format("Captured ~p zlib calls in ~p streams~n",[length(Rows),Groups]),
        ok = file:write_file(Target,term_to_binary(Rows,[deterministic]),[exclusive])
    after
        true = trace:session_destroy(Session)
    end.

collect(Worker,Stream,Stack,Rows,Groups) ->
    receive
        {trace,Worker,call,{zlib,Name,Args}} ->
            Actual = case Args of
                [Stream|Rest] when is_reference(Stream) -> ['$z'|Rest];
                _ -> Args
            end,
            collect(Worker,Stream,[{Name,Actual}|Stack],Rows,Groups);
        {trace,Worker,return_from,{zlib,Name,Arity},Result} ->
            [{Name,Args}|Tail] = Stack,
            Arity = length(Args),
            {After,Output,Next} = case Name of
                open when is_reference(Result) -> {Result,'$z',Groups+1};
                close when is_reference(Stream) -> {none,Result,Groups};
                _ -> {Stream,Result,Groups}
            end,
            collect(Worker,After,Tail,[{Name,Args,Output}|Rows],Next)
    after 0 ->
        %% The original loop returns without close/1 when a block was emitted.
        true = is_reference(Stream),
        [] = Stack,
        {lists:reverse(Rows),Groups}
    end.
