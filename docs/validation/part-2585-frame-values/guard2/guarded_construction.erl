-module(guarded_construction).
-export([shape/2]).
-record(form, {tag, fields = [], kind = plain}).
shape(Fields, Tag) when is_list(Fields) ->
    #form{tag=record, fields={#form{tag=fields,fields=Fields},Tag}};
shape(N, Tag) when is_integer(N), 0 =< N, N =< 255 ->
    #form{tag=record, fields={#form{tag=fields,fields=lists:duplicate(N,empty)},Tag}}.
