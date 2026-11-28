-module(wxFileDialog).
-export([new/2, showModal/1, getPath/1, destroy/1]).
new(_Window, Options) -> put(dialog, Options), Options.
showModal(_) -> 0.
getPath(Options) -> proplists:get_value(defaultDir, Options).
destroy(_) -> ok.
