#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
%% Windows OTP-29.2.1. The input is entirely local and fixed.
-mode(compile).

main([]) ->
    "29"=erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(V)),
    latin1=io:printable_range(),
    {ok,[]}=file:list_dir("."),
    {win32,_}=os:type(),
    Groups=[{Name,run(Ops)} || {Name,Ops}<-groups()],
    Binary=term_to_binary(Groups,[{minor_version,2}]),
    ok=file:write_file("io_text_contract.etf",Binary,[exclusive]),
    Values=[{Name,[Result||{_,Result}<-Rows]}||{Name,Rows}<-Groups],
    Output=term_to_binary(Values,[{minor_version,2}]),
    ok=file:write_file("io_text_results.etf",Output,[exclusive]),
    io:format("~p results bytes~n",[byte_size(Output)]),
    io:format("~p groups ~p rows ~p bytes~n",[length(Groups),lists:sum([length(Ops)||{_,Ops}<-Groups]),byte_size(Binary)]).

run(Ops) ->
    io:format("~p rows~n",[length(Ops)]),
    [{Call,result(Call)} || Call<-Ops].

result({M,F,A}) ->
    try apply(M,F,A) of
        R when is_list(R) -> {ok,R,unicode:characters_to_binary(R)};
        R -> {ok,R}
    catch
        C:E -> {C,E}
    end.

groups() ->
    [{small, small()}, {numbers, numbers()}, {lists, text()},
     {write,write()}, {layout,layout()}, {limits,limits()},
     {support,support()}, {errors,errors()}].

fmt(F,A) -> {io_lib,format,[F,A]}.
fmt(F,A,L) -> {io_lib,format,[F,A,[{chars_limit,L}]]}.
direct(F,A) -> {io_lib_format,fwrite,[F,A]}.

small() ->
    [fmt([],[]),fmt('~b',[123]),fmt(<<"~B">>,[-123]),
     fmt("~.16b ~.16B ~.2+ ~.8#",[255,-4096,7,-65]),
     fmt("~-8.16.0x ~8.16.0X",[-255,"0x",42,'0X']),
     fmt("~*.*.*x",[-12,16,$.,16#face,["0",[$x]]]),
     fmt("~3n~5~~8.3._c~i",[65,ignore]),
     fmt("~c ~tc ~.2c ~-8.3.0c",[16#141,16#141,98,65]),
     fmt("~s ~ts",[alpha,'\x{3bb}']),
     fmt("~2s ~6.4.0s ~.5s",[hello,ok,x]),
     fmt("text\t~p~n~i~p",[{1,2},0,alpha]),
     {io_lib,fwrite,["~c~s~n",[65,test]]},
     {io_lib,fwrite,["~b~n",[-3],[]]},
     direct("~i:~3n~2~",[skip]),
     direct("~.36B ~.2b ~5.4.0B",[36#ABC,-9,65535])].

numbers() ->
    [fmt(F,[N]) || F<-["~e","~f","~g","~.2e","~.1f","~.1g","~-12.4.0g","~6.3f"],
          N<-[0.0,-0.0,1.25,-9.9995,0.1,0.01,9.95,10.0,99.999,100.0,999.0,
              1000.0,10000.0,1.0e-200,1.0e250]] ++
    [{io_lib_format,fwrite_g,[V]} || V<-[0.0,-0.0,1.0e30,123456.75,1.1e-60]] ++
    [fmt(F,[N]) || N<-[0,1,-36,1 bsl 257,-(1 bsl 131)], F<-["~b","~B","~.36+","~.16#","~6.2B"]].

text() ->
    [fmt(F,[V]) || F<-["~s","~ts","~2s","~.4ts","~6.4s","~-6.4..ts","~0ts"],
        V<-[[], "abc", <<"abc">>,[["a",<<"b">>],[$c]],[$a|<<"bc">>],
            [16#e9], <<16#c3,16#a9>>, <<16#ff,16#80>>]] ++
    [fmt(F,[V])||F<-["~ts","~1ts","~.3ts"],V<-[[$e,16#301,$x],[16#1f600,$a],[$a,[16#3bb,$b]]]].

terms() ->
    [0,42,1.5,alpha,'A B','case','\x{3bb}',[],{},#{},<<>>,<<1:3>>,
     <<1,2,3>>,<<"abc">>,<<16#c3,16#a9>>, "abc", [1,2,3], [a|b],
     {ok,1,[2,3]}, #{2=>alpha,1=>[3]}, {tuple,#{7=>a},[1,2]}].

write() ->
    [fmt(F,[V]) || F<-["~w","~tw","~8w","~12.10.0w"],V<-terms()] ++
    [fmt("~W",[V,D])||V<-terms(),D<-[0,1,2,3]].

layout() ->
    [fmt(F,[V])||V<-terms(),F<-["~p","~tp","~lp","~8p"]] ++
    [fmt("~P",[V,D])||V<-terms(),D<-[0,1,2,3]] ++
    [fmt(F,[M])||F<-["~kp","~kw","~tkp","~8.2kp"],M<-[#{2=>{ok,42},1=>alpha},#{b=>2,a=>1}]] ++
    [fmt("~Kp ~Kw",[reversed,#{1=>a,2=>b},ordered,#{2=>b,1=>a}]),
     fmt("a~9p\t~8p~n~8p",[{q,[1,2,3]},[1,2,3],{ok,false}]),
     fmt("~s~p ~p~n",["\nq\t",{ok,7},[a,b,c]]),
     fmt("The halt log ~tp is full~n",[alpha]),
     fmt("The disk log file \"~ts\" contains corrupt data~n",["x\x{3bb}.log"]),
     fmt("\"~ts\": ~tp~n",["test.log","no such file or directory"]),
     fmt("The disk log header is not wellformed: ~p~n",[{error,badarg}])].

limits() ->
    [fmt(F,[V],L) || {F,V}<-[
         {"~s",["ab",<<"cdef">>,["gh"]]},
         {"~s", <<"abcdefghij">>},
         {"~ts",[$a,16#3bb,16#301,$b,$c,$d,$e,$f]},
         {"~8s","abcdefghij"},
         {"~p",{ok,[1,2,3],<<"sample">>}},
         {"~w",{ok,[1,2,3],<<"sample">>}},
         {"~p","abcdefghij"},
         {"~tp",#{1=>[2,3,4],2=>{ok,false}}}],
         L<-[-1,0,1,2,3,4,7,8,12,32]] ++
    [fmt("K~3B ~w ~p~n",[24,{a,b},[a,b,c]],L)||L<-[0,6,12,18,32]].

support() ->
    S=io_lib:scan_format("~3B/~ts/~p",[21,"name",{x,1}]),
    [{io_lib_format,indentation,[V,I]}||V<-[[],[10],"x\txy",[["foo"],$\n,"bar"],<<"abc">>,<<"abc\nq">>,[$a|<<"bc">>]],I<-[0,3,8]] ++
    [{io_lib_format,build,[S]},
     {io_lib_format,build,[S,[{chars_limit,11}]]},
     {io_lib_format,fwrite,["~p~n",[[1,2]],[{chars_limit,4}]]},
     {io_lib,build_text,[S]},
     {io_lib,build_text,[S,[{chars_limit,12}]]},
     {io_lib,fwrite,["~ts~n",["a"],[{chars_limit,1}]]}].

errors() ->
    [fmt(F,A)||{F,A}<-[
         {"~p",[]},{"~",[]},{"~o",[foo]},{"~+",[bad]},{"~c",[bad]},
         {"~p",[1,2]},{"~w",[]},{"~P",[a,none]},{"~W",[foo,bar]},
         {"~s",[<<1:1>>]},{"~s",[[256]]},{"~b",[1.0]},{"~x",[3,1]},
         {"~.1B",[42]},{"~.37B",[1]},{"~.1e",[1.5]},{"~.0f",[1.25]},
         {"~.0g",[1.25]},{"~f",[1]},{"~.2x",[12,<<1>>]},
         {"~-3p",[1]},{"~-3n",[]},{"~2.3s",["abc"]},{"~1.3c",[64]},
         {"~w",bad},{3,[1]},{["~p"],[1]}]] ++
    [direct("~w",[]),direct("~1.2c",[10]),direct("~.1e",[0.1]),
     direct("~x",[1,42]),direct("~i",[ok,extra]),direct("~s",[3]),
     {io_lib_format,build,[bad]},{io_lib_format,build,[[bad]]},
     {io_lib,build_text,[bad]},{io_lib,build_text,[[#{}]]},
     {io_lib_format,indentation,[none,0]},
     {io_lib_format,indentation,[<<"a\tb">>,0]}].
