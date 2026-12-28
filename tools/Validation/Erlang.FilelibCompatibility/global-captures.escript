#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    Capture = {capture,all_but_first,binary},
    Opts = [global,Capture],
    Byte = [{"(a)?(b)?(c)?","ac b"},{"(a)|(b)(c)?","ab"},{"(a)?()","abc"},
        {"a","a"},{"a","z"},{"(x*)","abc"},{"(a*?)","aa"},{"(|a)","a"},
        {"(.*)","abc"},{"()",""},{"(a(b)?)","a ab"},{"(a)(b)|(c)","abc"},
        {"([a-z]+)([0-9]*)",<<"a01b z32">>},{"(?:ab)+(ab)?","ab ababab"},
        {"(^|x)","xyz"},{"(x|$)","0123x"},{"($)","a\n"},
        {"(\\d)","d1"},{"([a-z])?([0-9]+)?","b1 42"},
        {"0x([a-zA-Z0-9]+)",["0x1 ",<<"0x123\r\n0xABC">>]},
        {"((a)|(b))+","ab ba"},{"(a*?)(b)","abbbb"},{"(.)",<<0,255,13,10,133>>}],
    Scalar = [16#1f4a1,16#435,13,10,16#1f680,16#2028,16#41],
    Unicode = [{"(.)",Scalar},{"(x*)",Scalar},{"(|.)",Scalar},{"(.+?)",Scalar},
               {"([^A])",Scalar},{[40,16#1f4a1,41],Scalar},
               {"(.*)",unicode:characters_to_binary(Scalar)},{"(\\w+)",Scalar}],
    ByteOps = [{Type,S,P,[],Opts} || {P,S} <- Byte, Type <- [direct,compiled]],
    TextOps = [{direct,S,P,[],[unicode|Opts]} || {P,S} <- Unicode] ++
        [{compiled,S,P,[unicode],Opts} || {P,S} <- Unicode],
    Newlines = [{direct,S,P,[],[{newline,NL},Capture,global]}
        || NL <- [lf,crlf,any,anycrlf], P <- ["(x*)","()","(\\r\\n)","(\\n)","(a|)"],
           S <- ["a\r\nb","\r\n","\n\r","a\r\n\r\nb"]] ++
        [{direct,S,P,[],[{newline,any},global,Capture,unicode]}
         || {P,S} <- Unicode] ++
        [{direct,S,P,[],[{newline,any},global,Capture]} ||
         {P,S} <- [{"(.)",<<0,10,11,12,13,133,255>>},{"(a)?(b)?(c)?","abc\r\n"},
                   {"0x([a-zA-Z0-9]+)",<<"0x1\r\n0xFF">>}]],
    Errors = [{direct,"x","(",[],Opts},{direct,[256],"(.+)",[],Opts},
        {direct,"x",[256],[],Opts}, {direct,<<255>>,"(.)",[],[unicode|Opts]},
        {compiled,"ab","(a)",[unicode],[unicode|Opts]},
        {compiled,"ab","(a)",[],[{newline,any}|Opts]}],
    Ops = ByteOps ++ TextOps ++ Newlines ++ Errors,
    Rows = [{Op,apply_re(Op)} || Op <- Ops],
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p observations, ~p caught exceptions~n",
        [length(Ops),length([ok || {_,{exception,_,_}} <- Rows])]).

apply_re({Type,Subject,Pattern,Compile,Options}) ->
    try
        Input = case Type of
            direct -> Pattern;
            compiled -> {ok,Reg} = re:compile(Pattern,Compile), Reg
        end,
        re:run(Subject,Input,Options)
    catch Class:Reason -> {exception,Class,Reason}
    end.
