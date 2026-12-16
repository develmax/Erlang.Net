{module, retired_messages}.  %% version = 0

{exports, [{keep,4},{module_info,0},{module_info,1},{run,4}]}.

{attributes, []}.

{labels, 11}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     3}]}.
    {func_info,{atom,retired_messages},{atom,run},4}.
  {label,2}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     4}]}.
    {call,3,{f,6}}. % record_event/3
    {test_heap,4,0}.
    {put_tuple2,{x,1},{list,[{atom,validate},{y,2},{y,1}]}}.
    {move,{y,0},{x,0}}.
    {trim,3,0}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     5}]}.
    send.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, keep, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     7}]}.
    {func_info,{atom,retired_messages},{atom,keep},4}.
  {label,4}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     8}]}.
    {call,3,{f,6}}. % record_event/3
    {test_heap,4,0}.
    {put_tuple2,{x,1},{list,[{atom,validate},{y,2},{y,1}]}}.
    {move,{y,0},{x,0}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     9}]}.
    send.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, record_event, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2489/next-probe/retired_messages.erl",
                     11}]}.
    {func_info,{atom,retired_messages},{atom,record_event},3}.
  {label,6}.
    {test_heap,3,3}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,retired_messages},{atom,module_info},0}.
  {label,8}.
    {move,{atom,retired_messages},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,retired_messages},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,retired_messages},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
