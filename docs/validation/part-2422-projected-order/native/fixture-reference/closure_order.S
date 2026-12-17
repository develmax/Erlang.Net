{module, closure_order}.  %% version = 0

{exports, [{each,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 33}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     3}]}.
    {func_info,{atom,closure_order},{atom,run},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,22},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_list,{t_list,any,nil},nil}}]}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     4}]}.
    {call_ext_only,2,{extfunc,lists,map,2}}.


{function, each, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     7}]}.
    {func_info,{atom,closure_order},{atom,each},1}.
  {label,4}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,10},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_list,any,nil}}]}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     8}]}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,closure_order},{atom,module_info},0}.
  {label,6}.
    {move,{atom,closure_order},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,closure_order},{atom,module_info},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{atom,closure_order},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-each/1-fun-2-', 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     8}]}.
    {func_info,{atom,closure_order},{atom,'-each/1-fun-2-'},1}.
  {label,10}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,test_arity,{f,9},[{x,0},2]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,1,{f,12}}. % '-each/1-lc$^0/1-1-'/1


{function, '-each/1-lc$^0/1-1-', 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     9}]}.
    {func_info,{atom,closure_order},{atom,'-each/1-lc$^0/1-1-'},1}.
  {label,12}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,17}}. % '-each/1-lc$^1/1-2-'/2
  {label,13}.
    {call_only,1,{f,12}}. % '-each/1-lc$^0/1-1-'/1
  {label,14}.
    {test,is_nil,{f,15},[{x,0}]}.
    return.
  {label,15}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-each/1-lc$^1/1-2-', 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     9}]}.
    {func_info,{atom,closure_order},{atom,'-each/1-lc$^1/1-2-'},2}.
  {label,17}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tuple,{f,18},[{x,2}]}.
    {test,test_arity,{f,18},[{x,2},2]}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {get_tuple_element,{x,2},1,{x,0}}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,17}}. % '-each/1-lc$^1/1-2-'/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    {call_only,2,{f,17}}. % '-each/1-lc$^1/1-2-'/2
  {label,19}.
    {test,is_nil,{f,20},[{x,0}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,12}}. % '-each/1-lc$^0/1-1-'/1
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-fun-2-', 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     4}]}.
    {func_info,{atom,closure_order},{atom,'-run/1-fun-2-'},1}.
  {label,22}.
    {test,is_tuple,{f,21},[{x,0}]}.
    {test,test_arity,{f,21},[{x,0},2]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,1,{f,24}}. % '-run/1-lc$^0/1-1-'/1


{function, '-run/1-lc$^0/1-1-', 1, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     5}]}.
    {func_info,{atom,closure_order},{atom,'-run/1-lc$^0/1-1-'},1}.
  {label,24}.
    {test,is_nonempty_list,{f,26},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,25},[{x,1}]}.
    {test,test_arity,{f,25},[{x,1},2]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_tuple,{f,25},[{x,1}]}.
    {test,test_arity,{f,25},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,1}}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,29}}. % '-run/1-lc$^1/1-2-'/2
  {label,25}.
    {call_only,1,{f,24}}. % '-run/1-lc$^0/1-1-'/1
  {label,26}.
    {test,is_nil,{f,27},[{x,0}]}.
    return.
  {label,27}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^1/1-2-', 2, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2422/order-probe/closure_order.erl",
                     5}]}.
    {func_info,{atom,closure_order},{atom,'-run/1-lc$^1/1-2-'},2}.
  {label,29}.
    {test,is_nonempty_list,{f,31},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tuple,{f,30},[{x,2}]}.
    {test,test_arity,{f,30},[{x,2},2]}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {get_tuple_element,{x,2},0,{x,0}}.
    {call_ext,1,{extfunc,lists,flatten,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,29}}. % '-run/1-lc$^1/1-2-'/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,any,nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,30}.
    {call_only,2,{f,29}}. % '-run/1-lc$^1/1-2-'/2
  {label,31}.
    {test,is_nil,{f,32},[{x,0}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,24}}. % '-run/1-lc$^0/1-1-'/1
  {label,32}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
