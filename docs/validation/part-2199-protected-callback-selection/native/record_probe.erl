-module(record_probe).
-export([run/5, send/2, unchecked/1]).
-record(frame,{id,inner}).
-record(box,{peer,opts,seen=false,ready=false}).
-record(packet,{text,lang}).

run(Event,Inner,User,Method,S) ->
    _ = S#frame.inner,
    D = stage(Event,Inner,User,Method,S),
    {D,interval(D),idle(D)}.

stage(Event,Inner,User,Method,S) ->
    D = #frame{inner=Child} = submit(Event,S#frame{inner=Inner}),
    observe(mark,D),
    callback(User,Method,D),
    D#frame{id=User,inner=Child#box{ready=true}}.
submit(reject,_) -> other;
submit(interrupt,D) -> D#frame{id=stop,inner=wrong};
submit(_,D) -> D.
observe(mark,#frame{id=stop}) -> throw(early);
observe(_,_) -> ok.

callback(A,B,#frame{inner=#box{peer={_,Peer}}}=D) ->
    catch (query(scope,hook,(D#frame.inner)#box.opts,context,7))(A,Peer,B).

interval(#frame{inner=#box{opts=Options}}) ->
    {_Count,I} = begin
        #{count:=X,tick:=Y} = query(scope,active,Options,context,8),
        {X,Y}
    end,
    {{clock,tick},I,none}.
idle(#frame{inner=#box{opts=Options}}) ->
    {{clock,idle},query(scope,idle,Options,context,9),none}.
unchecked(#frame{inner=#box{opts=Options}}) ->
    {{clock,idle},query(scope,idle,Options,context,9),none}.

query(scope,active,V,context,_) -> V;
query(scope,idle,_,context,_) -> 42;
query(scope,hook,_,context,_) -> fun hook/3;
query(scope,format,_,context,_) -> fun echo/1.
hook(_,_,_) -> throw(ignored).
echo(V) -> V.

send(Outer=#frame{inner=#box{seen=false}=Child},Value) ->
    F = query(scope,format,Child#box.opts,context,10),
    case F(Value) of
        Text when is_binary(Text), byte_size(Text)>0 ->
            Msg = #packet{text=Text,lang= <<>>},
            D = Outer#frame{inner=Child#box{seen=true}},
            deliver(Msg,D);
        _ -> Outer
    end;
send(D,_) -> D.
deliver(Msg,D) -> {Msg,D}.
