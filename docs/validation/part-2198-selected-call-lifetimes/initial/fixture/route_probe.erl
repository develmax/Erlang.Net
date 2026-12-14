-module(route_probe).
-export([route_sample/2]).
inspect_sample(X) -> X.
mark_on(X) -> put(sample,{on,X}).
mark_off(X) -> put(sample,{off,X}).
finish_sample(X) -> put(sample,{closed,X}).
convert_sample(invalid) -> throw(not_convertible);
convert_sample(X) -> {converted,X}.
validate_sample(missing) -> absent;
validate_sample(_) -> [pass].
route_sample({packet,_,stop},{box,_,_,_,_,_,Ctl,_,_}) ->
    finish_sample(Ctl), stopped;
route_sample({packet,{signal,edit},_},{box,Text,_,special,_,Button,_,_,_}) ->
    Value = inspect_sample(Text),
    mark_off(Button),
    {changed,convert_sample(Value)};
route_sample({packet,{signal,edit},_},{box,Text,_,_,_,Button,_,Check,_}) ->
    Value = inspect_sample(Text),
    case validate_sample(Check) of
        absent -> mark_off(Button);
        _Other when Value =/= [] -> mark_on(Button);
        _ -> mark_off(Button)
    end,
    ignored;
route_sample({packet,{signal,select_item},_},{box,_,_,special,Sel,Button,_,_,_}) ->
    case inspect_sample(Sel) of
        {Count,_} when Count > 2 -> mark_on(Button);
        _ -> mark_off(Button)
    end,
    ignored;
route_sample({packet,{signal,Kind},Id},{box,Text,Items,special,Sel,_,Ctl,_,_})
    when Id =:= commit; Kind =:= chosen ->
    Token = inspect_sample(Text),
    {_,Indices} = inspect_sample(Sel),
    Matches = [[convert_sample(Token)|lists:nth(Index+2,Items)] || Index <- Indices],
    finish_sample(Ctl),
    {picked,Matches,active};
route_sample({packet,_,commit},{box,Text,_,_,_,_,Ctl,Check,Mode}) ->
    Token = inspect_sample(Text),
    Status = validate_sample(Check),
    Setting = inspect_sample(Mode),
    finish_sample(Ctl),
    {picked,[[convert_sample(Token)|Status]],Setting};
route_sample(_,_) -> ignored.
