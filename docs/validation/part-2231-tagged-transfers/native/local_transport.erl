-module(local_transport).
-export([send_message/2,send_message/3,resend_message/2,encode_message/3]).
send_message(H,B) -> put(event,{normal,H,B}), ok.
send_message(H,B,F) -> put(event,{extra,H,B,F}), ok.
resend_message(H,B) -> put(event,{retry,H,B}), ok.
encode_message(_,_,_) -> {ok,<<42>>}.
