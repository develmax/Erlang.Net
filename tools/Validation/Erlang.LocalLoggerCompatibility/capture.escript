#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% A private OTP VM exercises the real logger and an observation handler.
-mode(compile).
-export([log/2]).

log(Event,Config) ->
    self() ! {observed,Event,Config},
    ok.

start_capture() ->
    ok=logger:remove_handler(default),
    ok=logger:add_handler(stream,?MODULE,#{config=>#{marker=>here}}).

events() ->
    receive
        {observed,#{level:=Level,msg:=Msg,meta:=Meta}=Event,#{module:=?MODULE}=Config} ->
            3=map_size(Event),
            #{pid:=Pid,gl:=Gl,time:=Time}=Meta,
            Pid=self(), Gl=group_leader(), true=is_integer(Time) andalso Time>0,
            Rest=maps:without([pid,gl,time],Meta),
            Payload=case Rest of
                #{report_cb:=F} ->
                    true=is_function(F,1),
                    {report,Report}=Msg,
                    Rest#{report_cb=>F(Report)};
                _ -> Rest
            end,
            [{Level,Msg,Payload,maps:remove(module,Config)}|events()]
    after 0 -> [] end.

main([]) ->
    ok=start_capture(),
    ok=error_logger:format("Illegal path: ~ts, extracting in ~ts~n",["../one","./"]),
    ok=logger:log(notice,"hello"),
    ok=logger:log(info,"silent"),
    ok=logger:log(error,"hello ~p",[abc]),
    ok=logger:log(notice,"~s",["hello"],#{one=>2}),
    ok=logger:log(error,#{key=>value},#{mfa=>{archive,check,1}}),
    ok=logger:set_module_level(archive,none),
    ok=logger:log(error,#{key=>suppressed},#{mfa=>{archive,check,1}}),
    ok=logger:unset_module_level(archive),
    ok=logger:set_primary_config(level,error),
    ok=logger:log(notice,"suppressed by the primary level"),
    ok=logger:set_process_metadata(#{extra=>kept,one=>0}),
    ok=logger:log(error,"x",#{one=>1}),
    ok=logger:unset_process_metadata(),
    ok=logger:set_handler_config(stream,level,critical),
    ok=logger:log(error,"suppressed by the handler"),
    ok=logger:log(critical,"critical"),
    ok=logger:remove_handler(stream),
    ok=logger:log(critical,"no receiver"),
    Rows=events(),
    7=length(Rows),
    io:format("~p logger observations~n",[length(Rows)]),
    ok=file:write_file("local_logger.etf",term_to_binary(Rows,[deterministic,{minor_version,2}]),[exclusive]).
