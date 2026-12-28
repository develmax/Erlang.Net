#!/usr/bin/env escript
-mode(compile).

main([File]) ->
    Limit=erlang:system_info(process_limit),
    true=(Limit =< 2048),
    F=fun()->receive stop -> ok end end,
    First=spawn(F),
    Workers=fill(F,Limit,[First]),
    try
        Parent=self(),
        self() ! {sentinel,Parent},
        Rows=[{Arity,Path,run(Arity,Path,F)} || Arity <- [2,3,4,5],
             Path <- [opt,request,badopt,bad_request,silent]],
        receive {sentinel,Parent} -> ok after 0 -> error(lost_sentinel) end,
        {messages,[]}=process_info(self(),messages),
        {monitors,[]}=process_info(self(),monitors),
        {priority_messages,false}=process_info(self(),priority_messages),
        ok=file:write_file(File,term_to_binary(Rows)),
        io:format("ok otp capacity=~B cases=~B~n",[Limit,length(Rows)])
    after
        lists:foreach(fun(P)-> P ! stop end,Workers)
    end.

fill(_,0,_) -> error(unbounded);
fill(F,N,Actors) ->
    try spawn(F) of
        P -> fill(F,N-1,[P|Actors])
    catch error:system_limit -> Actors
    end.

run(N,Path,F) ->
    Options=[{monitor,[priority,{alias,explicit_unalias}]}],
    Opts=case Path of
             badopt -> [bad|Options];
             bad_request -> [bad|Options];
             silent -> [{reply,no}|Options];
             _ -> Options
         end,
    Function=case Path of opt -> spawn_opt; badopt -> spawn_opt; _ -> spawn_request end,
    Args=case N of
             2 -> [F,Opts];
             3 -> [node(),F,Opts];
             4 -> [erlang,apply,[F,[]],Opts];
             5 -> [node(),erlang,apply,[F,[]],Opts]
         end,
    try apply(erlang,Function,Args) of
        Ref when is_reference(Ref) ->
            Msg=case Path of
                     silent -> receive {_,Ref,_,_}->error(unexpected_reply) after 0 -> silent end;
                     _ -> receive {spawn_reply,Ref,error,R} -> {error,R} after 1000 -> error(lost_reply) end
                 end,
            {reply,Msg,erlang:unalias(Ref),erlang:spawn_request_abandon(Ref)};
        _ -> error(unexpected_child)
    catch
        Class:Reason:Stack ->
            [{erlang,Function,Args,Info}|_]=Stack,
            {exception,Class,Reason,Info}
    end.
