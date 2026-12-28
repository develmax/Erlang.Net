#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Output]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    {win32,nt} = os:type(),
    ok = logger:set_primary_config(level, emergency),
    Initial = [{"HOME","Q:/fixture/home"},{"APPDATA","Q:/fixture/roaming"},
               {"LOCALAPPDATA","Q:/fixture/local"},{"XDG_DATA_HOME","Q:/fixture/data"},
               {"XDG_CONFIG_HOME","Q:/fixture/config"},{"XDG_CACHE_HOME","Q:/fixture/cache"},
               {"XDG_DATA_DIRS","/usr/one::/usr/two:/usr/one:"},{"XDG_CONFIG_DIRS",":/etc/config:"}],
    Default = [{K,false} || {K,_} <- tl(Initial)],
    Cases = [scenario(portable,[],portable()), scenario(windows,Initial,windows()),
             scenario(directories,[],directories()), scenario(defaults,Default,directories()),
             scenario(empty,[{K,[]}||{K,_}<-Default],directories()),
             scenario(errors,Initial,errors())],
    Exports = lists:sort([{F,A} || {F,A} <- filename:module_info(exports),F=/=module_info]),
    All = lists:append([Rows || {_,_,Rows} <- Cases]),
    Exports = lists:usort([{F,length(A)} || {F,A,{ok,_}} <- All]),
    Bad = [Reason || {_,_,{error,Reason,_}} <- All],
    io:format("~p signatures, ~p scenarios, ~p results, ~p exceptions~n",
        [length(Exports),length(Cases),length(All)-length(Bad),length(Bad)]),
    ok = file:write_file(Output,term_to_binary({Exports,Cases},[deterministic]),[exclusive]).

scenario(Name,Environment,Calls) ->
    lists:foreach(fun({Key,false}) -> os:unsetenv(Key);
                     ({Key,Value}) -> os:putenv(Key,Value) end,Environment),
    {Name,Environment,[{F,Args,observe(F,Args)} || {F,Args} <- Calls]}.

observe(F,Args) ->
    try apply(filename,F,Args) of Value -> {ok,Value}
    catch error:_ ->
        {Pid,Ref} = spawn_monitor(filename,F,Args),
        receive
            {'DOWN',Ref,process,Pid,{Reason,[_|_]=Stack}} -> {error,Reason,Stack};
            {'DOWN',Ref,process,Pid,Other} -> error({unexpected_exit,F,Args,Other})
        after 5000 -> error({timeout,F})
        end
    end.

single(Names) ->
    [{F,[Name]} || Name <- Names, F <- [basename,dirname,extension,flatten,nativename,
                                         pathtype,rootname,split,validate]]
    ++ [{join,[[Name]]} || Name <- Names].

pairs(Names) ->
    [{F,[A,B]} || {A,B} <- Names,
                   F <- [basename,rootname,join,append,absname_join,absname]].

both(Names) ->
    Names ++ [list_to_binary(Name) || Name <- Names].

mix(Pairs) ->
    lists:append([[{A,B},{list_to_binary(A),B},{A,list_to_binary(B)},
                   {list_to_binary(A),list_to_binary(B)}] || {A,B} <- Pairs]).

portable() ->
    Singles = single(both([[], ".", "..", ".hidden", ".hidden.tar.gz", "a.b.c", "a.", "a..",
        "path//file/", "path///", "path/./child", "a/.hidden", "a/.file.txt", "a/b/../c",
        "a///b//c/d", [0,46,97], [255,47,254,46,253]]))
    ++ single([foo, 'a.b', [ab,[$/,[cd]],".txt"], [16#3bb,47,16#4e2d,46,98]]),
    [{F,Args} || {F,Args} <- Singles,F=/=nativename]
    ++ [{nativename,["item"]},{nativename,[<<"item">>]}]
    ++ pairs(mix([{"alpha","beta"},{"a.b",".b"},{"x/abc","abc"},{"a/b/","b"},
        {"f.ext",""},{"path",".hidden"},{"long.name",".longer.name"},{"foo/./","bar"}]))
    ++ [{join,[["a","b",c,<<"d">>]]},{join,[[one,[two],["three"]]]},
        {append,[[],atom]},{append,["foo",atom]},{join,[one,two]},
        {rootname,[<<"abc.xyz">>,'.xyz']},{basename,["x.erl",'.erl']},
        {validate,[[1|2]]},{validate,[['',[]]]},{validate,[<<0,2>>]},
        {validate,[<<255>>]},{validate,[[16#110000]]},{validate,[[-1]]},
        {basedir,[site_data,"demo",#{os=>windows}]},
        {basedir,[site_config,<<"demo">>,#{os=>windows}]}].

windows() ->
    single(both(["/", "//", "///", "////", "////host", "/.file", "./", "/a/.b", "/a/.",
        "/a/..", "/a/./", "/a/.//", "/foo/bar//", "C:", "C:/", "C://", "C:\\",
        "C:Name", "c:Example\\a.ext", "D:/foo/../bar", "1:dir", "1:/dir", "?:test",
        "X:relative", "x://", "x:////server", "x:\\a/./b", "\\", "\\\\", "\\\\\\",
        "\\/host", "/\\host", "\\\\server\\share\\foo", "//srv/share/x.ext",
        "a\\foo/.bar", "a\\\\", "a\\.\\b\\.", "x:\\\\a\\\\b\\file",
        "\\a\\b.", "\\a\\.hidden", "root/private/../", "a/b\\c//d.e"]))
    ++ single([[97|bc], ['C:',"\\dir",[sub,47,leaf]], ["D",":/x"], [47,47,"host"],
        [97,"/",b], [97,':/',b], 'Z:/file', [16#d800], [16#ffff], [16#10000]])
    ++ pairs(mix([{"Q:/base","/root"},{"Q:/old","q:/new"},{"Q:/base","Q:relative"},
        {"d:/alpha/","D:/x/."},{"z:/a.b/c",".b/c"},{"Ab\\c.ext",".ext"},
        {"//server/share","//next/share"},{"1:/name","name"},{"x:\\file\\",".txt"}]))
    ++ [{split,["\\:relative"]},{split,[[$\\,[$:,[$/]],leaf]]},{split,[<<"\\:relative">>]}]
    ++ [{absname,[Name]} || Name <- ["Q:/path/./part", 'Q:/fixed', <<"Q:/path">>]]
    ++ [{absname,["/foo","Q:/base"]},{absname,[<<"\\bar">>,<<"Q:/base">>]},
        {absname,["Q:child","q:/base"]},{absname,[<<"Q:child">>,"q:/base"]},
        {absname,["\\\\server\\x","Q:/tmp"]},{absname_join,["Q:/dir","../ok"]},
        {join,["/",[]]},{join,[[],[]]},{join,[[],"abc"]},{join,[<<"x">>,"è"]},
        {append,[<<"raw">>,[16#4e2d,16#3bb]]},{rootname,[<<255,46,120>>,<<46,120>>]},
        {basename,[<<255,47,254,46,120>>,<<46,120>>]},{join,[[<<"x">>,[16#1f603],z]]}].

directories() ->
    Types = [user_data,user_config,user_cache,user_log,site_data,site_config],
    [{basedir,[Type,App]} || Type <- Types, App <- ["App",<<"App">>]]
    ++ [{basedir,[Type,App,Opts]} || Type <- Types, App <- ["Demo",<<"Demo">>],
        Opts <- [#{os=>windows},#{os=>darwin},#{os=>linux},#{os=>other},
          #{os=>windows,author=>"Vendor",version=><<"1.2">>},
          #{os=>linux,author=>"Unused",version=>"2"},
          #{os=>darwin,version=><<"2.0">>},#{author=><<"Org">>}]].

errors() ->
    [{F,[Bad]} || Bad <- [17,{bad},<<3:3>>,[97|17],[97,<<7>>,98]],
       F <- [basename,dirname,extension,flatten,join,nativename,pathtype,rootname,split,validate]]
    ++ [{F,[A,B]} || {A,B} <- [{17,17},{<<"a">>,[16#110000]},{[16#110000],<<"a">>},
        {[97,<<7>>,98],".txt"},{"a",[97|17]},{<<"x">>,foo},{foo,<<"x">>}],
        F <- [basename,rootname,join,append,absname_join,absname]]
    ++ [{absname,[17]},{join,[[]]},{join,[[a|bad]]},{join,[[a,b|bad]]},
        {absname,["q:","Q:/"]},{absname,["/name",[]]},
        {basedir,[17,"app"]},{basedir,[user_data,atom]},{basedir,[user_data,<<"app">>,[]]},
        {basedir,[other,"app"]},{basedir,[other,"app",#{os=>linux}]},
        {basedir,[other,"app",#{os=>darwin}]},{basedir,[user_data,"app",#{version=>1}]},
        {append,[a,"b"]},{flatten,[[1,2,[3,4|17],5,6]]},{join,[["stack/",[17|3],"a"]]}].
