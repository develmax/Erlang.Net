-module(record_select).
-compile({parse_transform, diameter_exprecs}).
-record(point, {x=0,y=1,z=2}).
-record(edge, {start,finish}).
-export_records([point,edge]).
-export([zero/0]).
-file("geometry.hrl", 35).
zero() -> #point{}.
