-module(io_check).
-export([value/0,start/2,stop/1,prep_stop/1]).

write() ->
    Leader = group_leader(),
    true = Leader =/= self(),
    Ref = make_ref(),
    Leader ! {io_request,self(),Ref,{put_chars,unicode,<<"io\n">>}},
    receive {io_reply,Ref,ok} -> ok after 3000 -> error(no_reply) end.

start(normal,[Owner]) ->
    ok = write(),
    Root = spawn_link(fun() ->
        receive run -> ok = write(), Owner ! written end,
        receive finish -> ok end
    end),
    Owner ! {root,Root},
    {ok,Root,Owner}.

prep_stop(Owner) ->
    ok = write(),
    Owner ! prepared,
    Owner.

stop(Owner) ->
    ok = write(),
    Owner ! stopped,
    ok.

value() ->
    ok = application:load({application,io_demo,[{description,"io"},{vsn,"1"},
        {modules,[io_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{io_check,[self()]}}]}),
    ok = application:start(io_demo),
    receive {root,Pid} -> Pid ! run after 5000 -> error(no_start) end,
    receive written -> ok after 5000 -> error(no_write) end,
    ok = application:stop(io_demo),
    receive prepared -> ok after 5000 -> error(no_prep) end,
    receive stopped -> ok after 5000 -> error(no_stop) end,
    ok = application:unload(io_demo),
    passed.
