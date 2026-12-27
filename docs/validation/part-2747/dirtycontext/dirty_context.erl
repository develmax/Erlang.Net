-module(dirty_context).
-export([run/0]).

run() ->
    {Start,0}=erlang:statistics(context_switches),
    normal=erts_debug:dirty(normal,scheduler,type),
    {Normal,0}=erlang:statistics(context_switches),
    dirty_cpu=erts_debug:dirty_cpu(scheduler,type),
    {Cpu,0}=erlang:statistics(context_switches),
    dirty_io=erts_debug:dirty_io(scheduler,type),
    {Io,0}=erlang:statistics(context_switches),
    dirty_cpu=erts_debug:dirty(dirty_cpu,scheduler,type),
    {ViaCpu,0}=erlang:statistics(context_switches),
    dirty_io=erts_debug:dirty(dirty_io,scheduler,type),
    {ViaIo,0}=erlang:statistics(context_switches),
    {Start,Normal,Cpu,Io,ViaCpu,ViaIo}.
