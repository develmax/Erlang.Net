-module(guarded_stream).
-export([parse/4,scan/1,acc/3,invoke/3,options/2,apply_hook/2]).
-record(word,{pos,text}).
parse(D,C,S,O) ->
    US={callbacks(C),S},
    A=fun(X,Acc,State) -> {[X|Acc], State} end,
    H=fun(Entity,State) ->
          {Methods,Arg}=get_state(State),
          case Entity of
              {ignore,_,_} -> {[],State};
              _ ->
                  case ?MODULE:invoke(Entity,Methods,Arg) of
                      {failed,R} -> throw({failed,R});
                      V -> {V,put_state({Methods,V},State)}
                  end
          end
      end,
    Options=options(O,[{acc,A},{hook,H},{state,US}]),
    ?MODULE:apply_hook(D,Options).
callbacks(C) -> C.
options(O,Items) -> O++Items.
get_state(S) -> proplists:get_value(state,S).
put_state(X,_) -> X.
invoke(fail,_,_) -> {failed,expected};
invoke(X,C,A) -> {X,C,A}.
apply_hook(D,Options) ->
    F=proplists:get_value(hook,Options),F(D,Options).
scan([C|Rest]) when C==32; C==13; C=:=9 -> scan(Rest);
scan([]) -> skip;
scan(_) -> keep.
acc(X=#word{text=Text},Acc,S) ->
    case scan(Text) of
        keep -> {[X#word{text=lists:flatten(Text)}|Acc],S};
        skip -> {Acc,S}
    end;
acc(X,Acc,S) -> {[X|Acc],S}.
