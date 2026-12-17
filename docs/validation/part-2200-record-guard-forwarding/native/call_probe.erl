-module(call_probe).
-export([prepare/2, guarded/1, resumed/0, resumed/1]).
-record(cfg,{item,attrs=[],first,second,extra,flag=false,mode=regular}).

resumed() -> ignored, catch preview(interrupt), resume_case().
resumed(X) -> catch preview(X), resume_case(X,done).
preview(interrupt) -> throw(rejected);
preview(X) -> X.
resume_case() -> continued.
resume_case(X,Code) -> {Code,X}.

guarded({slot,X,_}) -> guarded(X);
guarded(X) ->
    trace_case(5,from,to,"probe",[{stage,guarded},{value,X}]),
    case inspect_case(X) of
        _Info=#{key:=P} when is_pid(P) -> catch preview_pid(P);
        nothing -> {missing,key}
    end.
inspect_case(X) -> X.
preview_pid(_) -> throw(found).

prepare(Ctx,Opts) ->
    Req=[item],
    case fold(Opts,#cfg{},Req) of
        {done,#cfg{item=I,attrs=A,mode=Mode}=C} ->
            Args=(case Mode of regular -> []; Mode -> [{mode,Mode}] end) ++
                [base,{fixed,1}|sift(Mode,A)],
            case (catch candidate(I,Args)) of
                {pass,X} ->
                    Y=X,
                    trace_case(3,from,to,"candidate",[{stage,candidate},C]),
                    Updated=C#cfg{first=Y,second=X},
                    case use_candidate(Ctx,Updated) of
                        {done,Result} ->
                            _ = confirm(X,Result),
                            {ok,Y,Result};
                        {fail,R} ->
                            R2={refused,R},
                            Error={failure,R2},
                            trace_case(4,from,to,"refusal",[{stage,rejected},{observed,X}]),
                            discard_case(X),
                            Error
                    end;
                {fail,R} ->
                    R2={candidate_error,R},
                    Error={failure,R2},
                    trace_case(4,from,to,"err",[{stage,error},C,Error]),
                    Error;
                {'EXIT',R} ->
                    R2={exception,R},
                    Error={failure,R2},
                    trace_case(4,from,to,"exit",[{stage,exit},C,Error]),
                    Error
            end;
        {fail,_Reason}=Error ->
            trace_case(4,from,to,"opts",[{stage,opts},#cfg{},Error,{opts,Opts}]),
            Error
    end.
fold([{K,V}|Rest],C,Required) ->
    Left=Required--[K],
    case K of
        item -> fold(Rest,C#cfg{item=V},Left);
        attrs when is_list(V) -> fold(Rest,C#cfg{attrs=V},Left);
        extra when is_atom(V) -> fold(Rest,C#cfg{extra=V},Left);
        flag when is_boolean(V) -> fold(Rest,C#cfg{flag=V},Left);
        mode when V =:= regular orelse V =:= custom -> fold(Rest,C#cfg{mode=V},Left);
        Bad -> {fail,{unknown,Bad}}
    end;
fold([],C,[]) -> {done,C};
fold([],_C,Req) -> {fail,{missing,Req}};
fold(Bad,_C,_Req) -> {fail,{invalid,Bad}}.
sift(custom=_Mode,A) ->
    case local_mode() of
        {a,b} -> change_case(A);
        _ -> A
    end;
sift(_Mode,A) -> A.
local_mode() -> {a,b}.
change_case(A) -> [new|A].
candidate(odd,_) -> {unexpected,tag};
candidate(reject,_) -> {fail,no};
candidate(raised,_) -> exit(reason);
candidate(I,Args) -> {pass,{I,Args}}.
use_candidate(odd,_) -> malformed;
use_candidate(reject,_) -> {fail,second};
use_candidate(_,#cfg{first=X,second=X,extra=E,flag=F}) -> {done,{X,E,F}}.
trace_case(_,_,_,_,[{stage,guarded},{value,abrupt}]) -> throw(uncaught);
trace_case(_,_,_,_,[{stage,candidate},#cfg{item=stop}]) -> throw(before_update);
trace_case(_,_,_,_,_) -> ok.
discard_case({stop_cleanup,_}) -> throw(cleanup);
discard_case(_) -> ok.
confirm({stop_final,_},_) -> throw(last);
confirm(_,_) -> ok.
