-module(prep_state_check).
-export([value/0,start/2,prep_stop/1,stop/1]).

start(normal,[Mode,Owner]) ->
    Root = spawn_link(fun() -> receive finish -> ok end end),
    {ok,Root,{Mode,Owner}}.

prep_stop({thrown,Owner}) -> throw({new_state,Owner});
prep_stop({returned,_}) -> {'EXIT',reason};
prep_stop({raised,_}) -> exit(reason);
prep_stop({tagged,_}) -> throw({'EXIT',reason}).

stop({Result,Owner}) -> Owner ! {stopped,Result}, ok.

check(Mode,Expected) ->
    ok = application:load({application,prep_demo,[{description,"state"},{vsn,"1"},
        {modules,[prep_state_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{prep_state_check,[Mode,self()]}}]}),
    ok = application:start(prep_demo),
    ok = application:stop(prep_demo),
    receive {stopped,State} -> Expected = State after 3000 -> error(no_stop) end,
    ok = application:unload(prep_demo).

value() ->
    check(thrown,new_state),check(returned,returned),check(raised,raised),check(tagged,tagged),passed.
