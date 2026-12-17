-module(wrapped_options).
-record(config,{name,mode,handler}).
-record(box,{config}).
-export([run/4]).
run(T,S,F,Type) ->
    process_flag(trap_exit,true),
    D=S#box.config,
    case {D#config.mode,D#config.handler} of
        {off,_} -> simple(T,F,Type,D);
        {P,{wrapper,[M,A]}} -> invoke(T,F,Type,M,A,P,[D#config.name]);
        {P,{M,A}} -> invoke(T,F,Type,M,A,P,[D#config.name]);
        {P,M} -> F ! {T,{failed,{keys,{{handler,M},{mode,P}}}}}
    end.
simple(T,F,Type,D) -> {T,F,Type,D}.
invoke(T,F,Type,M,A,P,L) -> {T,F,Type,M,A,P,L}.
