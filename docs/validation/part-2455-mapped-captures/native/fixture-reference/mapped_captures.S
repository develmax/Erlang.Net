{module, mapped_captures}.  %% version = 0

{exports, [{dynamic,4},
           {module_info,0},
           {module_info,1},
           {other,3},
           {run,3},
           {via,3},
           {via_alt,3},
           {wide,4}]}.

{attributes, []}.

{labels, 45}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     3}]}.
    {func_info,{atom,mapped_captures},{atom,run},3}.
  {label,2}.
    {call_only,3,{f,42}}. % '-run/3-lc$^0/1-0-'/3


{function, wide, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     4}]}.
    {func_info,{atom,mapped_captures},{atom,wide},4}.
  {label,4}.
    {call_only,4,{f,38}}. % '-wide/4-lc$^0/1-0-'/4


{function, other, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     5}]}.
    {func_info,{atom,mapped_captures},{atom,other},3}.
  {label,6}.
    {call_only,3,{f,34}}. % '-other/3-lc$^0/1-0-'/3


{function, combine, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     6}]}.
    {func_info,{atom,mapped_captures},{atom,combine},3}.
  {label,8}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,seen},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{y,2},{y,1},{y,0}]}}.
    {deallocate,3}.
    return.


{function, combine, 4, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     7}]}.
    {func_info,{atom,mapped_captures},{atom,combine},4}.
  {label,10}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, via, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     8}]}.
    {func_info,{atom,mapped_captures},{atom,via},3}.
  {label,12}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,8},0,0,{x,3},{list,[]}}.
    {'%',{var_info,{x,3},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {swap,{x,2},{x,3}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,18}}. % apply_all/4


{function, via_alt, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     9}]}.
    {func_info,{atom,mapped_captures},{atom,via_alt},3}.
  {label,14}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,16},0,0,{x,3},{list,[]}}.
    {'%',{var_info,{x,3},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {swap,{x,2},{x,3}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,18}}. % apply_all/4


{function, reverse, 3, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     10}]}.
    {func_info,{atom,mapped_captures},{atom,reverse},3}.
  {label,16}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1},{x,0}]}}.
    return.


{function, apply_all, 4, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     11}]}.
    {func_info,{atom,mapped_captures},{atom,apply_all},4}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_fun,3,any,{t_tuple,3,true,#{}}}}]}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,30}}. % '-apply_all/4-lc$^0/1-0-'/4


{function, dynamic, 4, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     12}]}.
    {func_info,{atom,mapped_captures},{atom,dynamic},4}.
  {label,20}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,26}}. % '-dynamic/4-lc$^0/1-0-'/4


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,mapped_captures},{atom,module_info},0}.
  {label,22}.
    {move,{atom,mapped_captures},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,mapped_captures},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,mapped_captures},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-dynamic/4-lc$^0/1-0-', 4, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     12}]}.
    {func_info,{atom,mapped_captures},{atom,'-dynamic/4-lc$^0/1-0-'},4}.
  {label,26}.
    {test,is_nonempty_list,{f,27},[{x,0}]}.
    {allocate,4,4}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_fun,3}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,26}}. % '-dynamic/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    {test,is_nil,{f,28},[{x,0}]}.
    return.
  {label,28}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-apply_all/4-lc$^0/1-0-', 4, 30}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     11}]}.
    {func_info,{atom,mapped_captures},{atom,'-apply_all/4-lc$^0/1-0-'},4}.
  {label,30}.
    {'%',{var_info,{x,1},[{type,{t_fun,3,any,{t_tuple,3,true,#{}}}}]}}.
    {test,is_nonempty_list,{f,31},[{x,0}]}.
    {allocate,4,4}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_fun2,{atom,safe},3,{tr,{x,3},{t_fun,3,any,{t_tuple,3,true,#{}}}}}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,30}}. % '-apply_all/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,31}.
    {test,is_nil,{f,32},[{x,0}]}.
    return.
  {label,32}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-other/3-lc$^0/1-0-', 3, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     5}]}.
    {func_info,{atom,mapped_captures},{atom,'-other/3-lc$^0/1-0-'},3}.
  {label,34}.
    {test,is_nonempty_list,{f,35},[{x,0}]}.
    {get_list,{x,0},{x,3},{x,0}}.
    {bif,element,{f,0},[{integer,2},{x,3}],{x,3}}.
    {allocate,3,4}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {swap,{x,2},{x,1}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,8}}. % combine/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,34}}. % '-other/3-lc$^0/1-0-'/3
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,35}.
    {test,is_nil,{f,36},[{x,0}]}.
    return.
  {label,36}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-wide/4-lc$^0/1-0-', 4, 38}.
  {label,37}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     4}]}.
    {func_info,{atom,mapped_captures},{atom,'-wide/4-lc$^0/1-0-'},4}.
  {label,38}.
    {test,is_nonempty_list,{f,39},[{x,0}]}.
    {get_list,{x,0},{x,4},{x,0}}.
    {bif,element,{f,0},[{integer,1},{x,4}],{x,4}}.
    {allocate,4,5}.
    {move,{x,0},{y,0}}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,4},{x,0}}.
    {call,4,{f,10}}. % combine/4
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,38}}. % '-wide/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,4,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,39}.
    {test,is_nil,{f,40},[{x,0}]}.
    return.
  {label,40}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/3-lc$^0/1-0-', 3, 42}.
  {label,41}.
    {line,[{location,"artifacts/beam-local/part-2455/next-probe-two/mapped_captures.erl",
                     3}]}.
    {func_info,{atom,mapped_captures},{atom,'-run/3-lc$^0/1-0-'},3}.
  {label,42}.
    {test,is_nonempty_list,{f,43},[{x,0}]}.
    {get_list,{x,0},{x,3},{x,0}}.
    {bif,element,{f,0},[{integer,2},{x,3}],{x,3}}.
    {allocate,3,4}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,8}}. % combine/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,42}}. % '-run/3-lc$^0/1-0-'/3
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,43}.
    {test,is_nil,{f,44},[{x,0}]}.
    return.
  {label,44}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
