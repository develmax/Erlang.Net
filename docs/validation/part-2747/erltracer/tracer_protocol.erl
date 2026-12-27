-module(tracer_protocol).
-export([enabled/3,trace/5,behaviour_info/1,metadata/0,metadata/1,on_load/0,indirect/2]).

enabled(Tag,State,Tracee) -> erl_tracer:enabled(Tag,State,Tracee).
trace(Tag,State,Tracee,Message,Options) -> erl_tracer:trace(Tag,State,Tracee,Message,Options).
behaviour_info(Key) -> erl_tracer:behaviour_info(Key).
metadata() -> erl_tracer:module_info().
metadata(Key) -> erl_tracer:module_info(Key).
on_load() -> erl_tracer:on_load().
indirect(Function,Arguments) -> erlang:apply(erl_tracer,Function,Arguments).
