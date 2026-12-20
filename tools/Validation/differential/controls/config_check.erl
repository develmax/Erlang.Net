-module(config_check).
-export([start/2,stop/1,value/0]).
start(normal, []) ->
    {ok,configured} = application:get_env(config_demo,token),
    configured = application:get_env(config_demo,token,default),
    {ok,spawn_link(fun() -> receive done -> ok end end)}.
stop(_) -> ok.
value() ->
    Spec = {application,config_demo,[{description,"configuration"},{vsn,"1"},
        {modules,[config_check]},{registered,[]},{applications,[kernel,stdlib]},
        {env,[{token,configured}]},{mod,{config_check,[]}}]},
    ok = application:load(Spec),
    {ok,configured} = application:get_env(config_demo,token),
    ok = application:start(config_demo),
    ok = application:stop(config_demo),
    {ok,configured} = application:get_env(config_demo,token),
    ok = application:unload(config_demo),
    undefined = application:get_env(config_demo,token),
    default = application:get_env(config_demo,token,default),
    passed.
