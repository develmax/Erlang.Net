#!/usr/bin/env escript
-mode(compile).

main([Oracle,Observed,Mode]) ->
    {Expected,AllErrors}=read(Oracle),
    {Rows,Errors}=read(Observed),
    24=length(Rows),24=length(Expected),16=length(AllErrors),
    Keys=[{F,Arg}||{F,Arg,_}<-Expected],
    Keys=[{F,Arg}||{F,Arg,_}<-Rows],
    check(otp,Expected),
    case Mode of
        "strict" ->
            8=length(Errors),
            Errors=[X || {erlang,_,_}=X<-AllErrors],
            check(strict,Rows);
        M when M=="beam"; M=="entry" ->
            Errors=AllErrors,
            check(beam,Rows)
    end,
    Different=[{OTP,Actual}||{OTP,Actual}<-lists:zip(Expected,Rows),OTP=/=Actual],
    io:format("ok ~s rows=24 stacks=~p exact_cost_rows=~p~n",
              [Mode,length(Errors),24-length(Different)]),
    lists:foreach(fun({A,B})->io:format("otp=~w runtime=~w~n",[A,B]) end,Different).

read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).

check(Mode,Rows) ->
    Numbers=[N||{measure,N,_}<-Rows],
    [0,1,37,1998,1999,2000,2001,3988,3992,3993,3994,3995,3996,3997,3998,3999,4000,4001,
     7999,8000,8001,576460752303423487]=Numbers,
    D=maps:from_list([{N,P}||{measure,N,P}<-Rows]),
    {P0,Base,_,_,_,_,_}=maps:get(0,D),
    true=lists:all(fun(N)->element(2,maps:get(N,D))=:=Base+N end,lists:sublist(Numbers,7)),
    Full=maps:get(4000,D),
    true=lists:all(fun(N)->N<4000 orelse maps:get(N,D)=:=Full end,Numbers),
    [{true,Pair},{false,Pair}]=[{B,P}||{direct,B,P}<-Rows],
    {P0,X,Y}=Pair,
    true=X>=4000 andalso X<8000 andalso Y>=8000 andalso Y<12000,
    case Mode of strict->{0,4000,8000}=Pair; _->ok end,
    lists:foreach(fun(N)->
        Row={P0,After,On,OnAgain,Off,Bump,BumpOver}=maps:get(N,D),
        true=lists:all(fun(P)->is_integer(P) andalso P>=0 end,tuple_to_list(Row)),
        true=After>=P0 andalso After=<On andalso On<OnAgain andalso
             OnAgain<Off andalso Off<Bump andalso Bump<BumpOver,
        true=lists:all(fun(Cost)->Cost=:=4000 orelse Cost=:=4001 end,
            [OnAgain-On,Off-OnAgain,Bump-Off,BumpOver-Bump]),
        case Mode of
            strict->
                Charge=min(N,4000),
                Boundary=case Charge of 4000->8000; _->4000 end,
                Expected={0,Charge,Boundary,Boundary+4000,Boundary+8000,Boundary+12000,Boundary+16000},
                Expected=Row;
            _->ok
        end
    end,Numbers).
