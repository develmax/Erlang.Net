#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% OTP 29.2.1 scanner terms and exceptions. Nothing is formatted as text.
-mode(compile).

main([]) ->
    Cases=[{[$~,C],case C of
                 $~ -> []; $n -> []; $W -> [term,2]; $P -> [term,2];
                 $x -> [8,"0x"]; $X -> [9,"0X"]; _ -> [term]
             end} || C<-"wpWPsefgbBxX+#c~ni"] ++
        [{"hello",[]},{"",[]},{'~ts ~~',[<<"binary">>]},
         {<<"~10.4.0B">>,[25]},{"~-*.*.*tlkP",[17,8,$0,value,4]},
         {"~*.**w",[-10,3,v]},{"~*.*.*tlKp",[-12,0,$x,reversed,#{a=>1}]},
         {"~..*~",[]},{"~..*~",[pad]},{"~.0.*kKp",[pad,ordered,a]},
         {"~Kkw",[reversed,b]},{"~kKp",[undefined,c]},{"~Kp",[other,d]},
         {"~000000000000000123456789012345678901234567890.9f",[1.25]},
         {"~ttllkks~n",["hi"]},{"~-*w",[-4,value]},
         {"~p~tp~w~n",[a,b,c,d]}, {"~*p",[bad,term]}, {"~p",[]},
         {"~p",[a|tail]}, {"~n",bad}, {"~-w",[a]}, {"~",[]},
         {"~0",[]},{"~~",[a]},{"~P",[term]},{"~a",[]},
         {"~..",[]},{"~K",[]},{[32|tail],bad},{[a,[b],123],[]},
         {<<7:3>>,[]},{-2,[]},{"~.**p",[2,x]},{"~.*s",[-2,x]},
         {"~+~#~c~i",[1,2,3,4]},{"~.f",[a]},{"~..-s",[test]}],
    Scan=[{{M,F,[Fmt,Args]},observe(M,F,[Fmt,Args])} ||
        {Fmt,Args}<-Cases,{M,F}<-[{io_lib_format,scan},{io_lib,scan_format}]],
    Good=[Specs || {{io_lib_format,_,_},{returned,{Specs,_}}}<-Scan],
    [Spec]=io_lib:scan_format("~p",[x]),
    Bad=[bad,[foo],[#{}],[Spec#{encoding=>unknown}],[Spec#{strings=>bad}],
         [Spec#{maps_order=>other}],[Spec#{width=>3,adjust=>bad}],[maps:without([args,maps_order],Spec)]],
    Unscan=[{{M,F,[Input]},observe(M,F,[Input])} ||
        Input<-Good++Bad,{M,F}<-[{io_lib_format,unscan},{io_lib,unscan_format}]],
    Rows=Scan++Unscan,
    io:format("~p scan, ~p unscan, ~p total~n",[length(Scan),length(Unscan),length(Rows)]),
    ok=file:write_file("io_format_scan.etf",term_to_binary(Rows,[deterministic,{minor_version,2}]),[exclusive]).

observe(M,F,A) ->
    try apply(M,F,A) of Value -> {returned,Value}
    catch Class:Reason:Stack -> {Class,Reason,hd(Stack)}
    end.
