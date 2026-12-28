-module(calendar_contract_probe).
-export([worker/3]).

%% Enter as the first call in a fresh process on OTP. This keeps every
%% exception frame observable, including the calendar caller in this module.
worker(Parent, Function, Arguments) ->
    Value = try apply(calendar, Function, Arguments) of
        Result -> {ok, Result}
    catch
        Class:Reason:Stack -> {Class, Reason, Stack}
    end,
    Parent ! Value.
