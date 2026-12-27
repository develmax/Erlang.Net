-module(pending_name_probe).
-export([run/4]).

run(First, Next, Path, Publish) ->
    {module,pending_name_target} = erlang:load_module(pending_name_target,First),
    Before = sample(Path),
    {error,on_load} = erlang:load_module(pending_name_target,Next),
    Staged = sample(Path),
    ok = erlang:call_on_load_function(pending_name_target),
    Completed = sample(Path),
    true = erlang:finish_after_on_load(pending_name_target,Publish),
    After = sample(Path),
    {Before,Staged,Completed,After}.

sample(Path) ->
    A = pending_name_target:marker(),
    {error,{load_failed,_}} = R = pending_name_target:attempt(Path),
    R = pending_name_target:attempt(Path),
    badarg = try pending_name_target:attempt(-1) catch error:Reason -> Reason end,
    A = pending_name_target:marker(),
    {A,R}.
