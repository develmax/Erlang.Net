-module(beam_event_columns).
-record(box,{payload}).
-export([relay/3, transition/3, version/1, unchecked/1, trusted/1, untrusted/1]).

relay(arrive,_,State) -> {keep,State};
relay(info,Event,State) -> pass(Event,relay,State);
relay(Kind,Event,State) -> forward(relay,Kind,Event,State).

transition(arrive,_,State) -> {keep,State};
transition(info,Event,State) -> pass(Event,transition,State);
transition({request,From},{replace,Payload},#box{payload=Map}=State) ->
    {next,active,State#box{payload = Map#{field=>Payload}},[{later,{request,From},repeat}]};
transition(Kind,Event,State) -> forward(transition,Kind,Event,State).

version(#{items := [_|_] = List}) -> singleton(List).
singleton([Item]) -> case inspect(Item) of {7,8} -> accepted; _ -> ignored end;
singleton(_) -> ignored.

unchecked([Item]) -> case inspect(Item) of {7,8} -> accepted; _ -> ignored end;
unchecked(_) -> ignored.

trusted(#box{}=State) -> inner(State).
inner(#box{payload=#{kind:=enabled,value:=Value}}) -> pair(self(),Value);
inner(_) -> ignored.

untrusted(#box{payload=#{kind:=enabled,value:=Value}}) -> pair(self(),Value);
untrusted(_) -> ignored.

pair(A,B) -> {A,B}.
inspect(Item) -> Item.
pass(Event,Action,State) -> {Event,Action,State}.
forward(Action,Kind,Event,State) -> {Action,Kind,Event,State}.
