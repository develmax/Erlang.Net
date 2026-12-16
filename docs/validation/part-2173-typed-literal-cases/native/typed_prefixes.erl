-module(typed_prefixes).
-export([plain/2, field/3, loose/2]).
plain(Kind,Key) when is_atom(Kind) -> choose(Kind,Key).
field(Tag,Name,Key) when is_atom(Tag) -> choose({Tag,Name},Key).
choose(item,K) ->
    case K of "ab" -> [0,1]; "ac" -> [0,2]; "d" -> [0,3] end;
choose({detail,Name},K) ->
    case Name of
        "ab" -> case K of "abc" -> [0,1]; "a" -> [0,2] end;
        "b" -> case K of "at" -> [0,3]; "ax" -> [0,4] end
    end;
choose({info,Name},K) ->
    case Name of "b" -> case K of "c" -> [0,1] end end.
loose({a,X},Y) -> case X of "x" -> case Y of "a" -> ok end end;
loose({b,X},Y) -> case X of "y" -> case Y of "b" -> no end end;
loose(c,Y) -> case Y of "c" -> got end.
