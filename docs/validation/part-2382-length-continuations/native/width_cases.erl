-module(width_cases).
-export([left/2,right/1,fill/2]).
left(N,small) -> digits(2,integer_to_list(N));
left(N,large) -> digits(3,integer_to_list(N)).
digits(Width,Text) ->
    Count=length(Text),
    lists:duplicate(Width-Count,$*) ++ Text.
right(Text) -> suffix(5,Text,$+).
suffix(Width,Text,Pad) ->
    case string:length(Text) of
        K when K < Width -> Text ++ lists:duplicate(Width-K,Pad);
        _ -> Text
    end.
fill(Input,small) -> extend(Input,3);
fill(Input,large) -> extend(Input,5).
extend(N,Width) when is_integer(N) ->
    extend(integer_to_list(N),Width);
extend(Text,Width) when length(Text) == Width ->
    Text;
extend(Text,Width) ->
    extend([$+|Text],Width).
