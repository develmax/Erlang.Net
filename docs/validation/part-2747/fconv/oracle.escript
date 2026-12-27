#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    Source=filename:join(Dir,"float_conversion"),
    {module,float_conversion}=code:load_abs(Source),
    {beam_file,float_conversion,_,_,_,Functions}=beam_disasm:file(Source++".beam"),
    [{convert,1,1},{ratio,2,2}]=[{Name,N,length([ok||{fconv,_,_}<-Ops])}
        || {function,Name,N,_,Ops}<-Functions,Name=/=module_info],
    Big=1 bsl 120,
    Top=1 bsl 1024,
    Last=Top-(1 bsl 971),
    Threshold=Top-(1 bsl 970),
    Direct=[0,1,2,3,1.0,0.0,-0.0,bad,{},[],<<1>>],
    Small=[(1 bsl 53)+Offset||Offset<-lists:seq(-4,9)],
    Large=[(1 bsl P)+(K bsl (P-53))+Extra
        ||P<-[54,55,58,59,60,63,64,65,80,119,120,127,128,129,250,511,512,1000,1022,1023],
          K<-[1,3,5,7],Extra<-[-1,0,1]],
    Limits=[Value+D || Value<-[Last,Threshold,Top,(1 bsl 1100)],D<-[-1,0,1]],
    Terms=Direct++[Sign*N||N<-Small++Large++Limits,Sign<-[-1,1]],
    Singles=[{convert,[Input]}||Input<-Terms],
    Pairs=[{ratio,[A,B]} || {A,B}<-
        [{Big+19,Big-17},{Big-17,Big+19},{1,0},{1,0.0},{1,-0.0},{0,-2},{-0.0,-2},{0.0,2},
         {a,2},{1,b},{Last,1},{Threshold,1},{Last,0.5},{1,-Threshold},{0,Top},{Top,Top},
         {-Big-19,Big-17},{Big+19,-Big+17},{-Big-19,-Big+17},
         {1.0e308,0.25},{-1.0e308,0.25},{1.0e-310,-99}]],
    Rows=[{Name,Args,call(Name,Args)}||{Name,Args}<-Singles++Pairs],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp single=~B pair=~B errors=~B~n",
        [length(Singles),length(Pairs),length([error||{_,_,{error,_,_}}<-Rows])]).

call(Name,Args) ->
    try apply(float_conversion,Name,Args) of
        Value when is_float(Value) -> {return,Value}
    catch error:badarith ->
        {Pid,M}=spawn_monitor(float_conversion,Name,Args),
        receive
            {'DOWN',M,process,Pid,{badarith,Trace}} -> {error,badarith,Trace};
            {'DOWN',M,process,Pid,Reason} -> error({unexpected,Reason})
        after 1000 -> error(timed_out)
        end
    end.
