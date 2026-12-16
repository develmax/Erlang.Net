-module(callback_replies).
-record(cfg,{action}).
-export([run/4,go/2]).
run(T,F,Type,V) -> enter(T,F,Type,#cfg{action=V}).
enter(T,F,Type,C) ->
    {M,A}=C#cfg.action,
    case catch M:go(Type,A) of
        {ready,P} ->
            link(P),
            F ! {T,{ready,self()}},
            carry(F,P,M,[]);
        {ready,P,S} ->
            link(P),
            F ! {T,{ready,self()}},
            carry(F,P,M,S);
        {'EXIT',closed} -> F ! {T,{failed,{{'EXIT',closed},{M,go,[Type,A]}}}};
        {failed,R} -> F ! {T,{failed,{R,{M,go,[Type,A]}}}};
        V -> F ! {T,{failed,{unexpected,{{M,go,[Type,A]},V}}}}
    end.
carry(F,P,M,S) -> {F,P,M,S}.
go(_,closed) -> exit(closed);
go(_,X) -> X.
