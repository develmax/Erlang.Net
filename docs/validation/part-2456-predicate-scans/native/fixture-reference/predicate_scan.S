{module, predicate_scan}.  %% version = 0

{exports, [{check,1},
           {many,3},
           {module_info,0},
           {module_info,1},
           {one,2},
           {open,3},
           {replace,2}]}.

{attributes, []}.

{labels, 48}.


{function, many, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     3}]}.
    {func_info,{atom,predicate_scan},{atom,many},3}.
  {label,2}.
    {select_val,{x,1},{f,1},{list,[{atom,false},{f,4},{atom,true},{f,3}]}}.
  {label,3}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,22},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {call_only,3,{f,6}}. % scan_many/3
  {label,4}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,24},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {call_only,3,{f,6}}. % scan_many/3


{function, scan_many, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     5}]}.
    {func_info,{atom,predicate_scan},{atom,scan_many},3}.
  {label,6}.
    {'%',{var_info,{x,1},[{type,{t_fun,1,any,{t_atom,[false,true]}}}]}}.
    {call_only,3,{f,45}}. % '-scan_many/3-lc$^0/1-0-'/3


{function, one, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     6}]}.
    {func_info,{atom,predicate_scan},{atom,one},2}.
  {label,8}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,22},0,0,{x,2},{list,[]}}.
    {'%',{var_info,{x,2},[{fun_type,{t_atom,[false,true]}}]}}.
    {swap,{x,1},{x,2}}.
    {call_only,3,{f,10}}. % seek/3


{function, seek, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     7}]}.
    {func_info,{atom,predicate_scan},{atom,seek},3}.
  {label,10}.
    {'%',{var_info,{x,1},[{type,{t_fun,1,any,{t_atom,[false,true]}}}]}}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {allocate,4,3}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     8}]}.
    {call_fun2,{atom,safe},1,{tr,{x,1},{t_fun,1,any,{t_atom,[false,true]}}}}.
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,true}]}.
    {move,{y,1},{x,0}}.
    {deallocate,4}.
    return.
  {label,11}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,10},4}. % seek/3
  {label,12}.
    {test,is_nil,{f,9},[{x,0}]}.
    {move,{x,2},{x,0}}.
    return.


{function, replace, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     13}]}.
    {func_info,{atom,predicate_scan},{atom,replace},2}.
  {label,14}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,22},0,0,{x,2},{list,[]}}.
    {'%',{var_info,{x,2},[{fun_type,{t_atom,[false,true]}}]}}.
    {call_only,3,{f,16}}. % change/3


{function, change, 3, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     14}]}.
    {func_info,{atom,predicate_scan},{atom,change},3}.
  {label,16}.
    {'%',{var_info,{x,2},
                   [{type,{t_fun,1,{atom_key,1},{t_atom,[false,true]}}}]}}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,43},0,0,{x,1},{list,[{x,1},{x,2}]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_cons,any,any}}]}}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,lists,map,2}}.


{function, edit, 3, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     15}]}.
    {func_info,{atom,predicate_scan},{atom,edit},3}.
  {label,18}.
    {'%',{var_info,{x,2},
                   [{type,{t_fun,1,{atom_key,1},{t_atom,[false,true]}}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {allocate,4,3}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     16}]}.
    {call,1,{f,22}}. % atom_key/1
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,19},[{x,0},{atom,true}]}.
    {test_heap,2,0}.
    {put_list,{y,3},{y,0},{x,0}}.
    {deallocate,4}.
    return.
  {label,19}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,0},{x,0}}.
    {move,{y,1},{y,3}}.
    {trim,3,1}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     18}]}.
    {call,3,{f,18}}. % edit/3
    {'%',{var_info,{x,0},[{type,{t_cons,any,any}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    {test,is_nil,{f,17},[{x,0}]}.
    {test_heap,2,2}.
    {put_list,{x,1},nil,{x,0}}.
    return.


{function, atom_key, 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     21}]}.
    {func_info,{atom,predicate_scan},{atom,atom_key},1}.
  {label,22}.
    {bif,is_atom,{f,0},[{x,0}],{x,0}}.
    return.


{function, list_key, 1, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     23}]}.
    {func_info,{atom,predicate_scan},{atom,list_key},1}.
  {label,24}.
    {bif,is_list,{f,0},[{x,0}],{x,0}}.
    return.


{function, open, 3, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     25}]}.
    {func_info,{atom,predicate_scan},{atom,open},3}.
  {label,26}.
    {test,is_nonempty_list,{f,29},[{x,0}]}.
    {allocate,4,3}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     26}]}.
    {call_fun,1}.
    {select_val,{x,0},{f,30},{list,[{atom,false},{f,28},{atom,true},{f,27}]}}.
  {label,27}.
    {move,{y,1},{x,0}}.
    {deallocate,4}.
    return.
  {label,28}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,26},4}. % open/3
  {label,29}.
    {test,is_nil,{f,25},[{x,0}]}.
    {move,{x,2},{x,0}}.
    return.
  {label,30}.
    {case_end,{x,0}}.


{function, check, 1, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     31}]}.
    {func_info,{atom,predicate_scan},{atom,check},1}.
  {label,32}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,34},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[unknown]}}]}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,36}}. % unproved/3


{function, nonbool, 1, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     32}]}.
    {func_info,{atom,predicate_scan},{atom,nonbool},1}.
  {label,34}.
    {move,{atom,unknown},{x,0}}.
    return.


{function, unproved, 3, 36}.
  {label,35}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     33}]}.
    {func_info,{atom,predicate_scan},{atom,unproved},3}.
  {label,36}.
    {'%',{var_info,{x,1},[{type,{t_fun,1,{nonbool,1},{t_atom,[unknown]}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_atom,[none]}}]}}.
    {test,is_nonempty_list,{f,37},[{x,0}]}.
    {allocate,0,1}.
    {get_hd,{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     34}]}.
    {call,1,{f,34}}. % nonbool/1
    {'%',{var_info,{x,0},[{type,{t_atom,[unknown]}}]}}.
    {case_end,{atom,unknown}}.
  {label,37}.
    {test,is_nil,{f,35},[{x,0}]}.
    {move,{x,2},{x,0}}.
    return.


{function, module_info, 0, 39}.
  {label,38}.
    {line,[]}.
    {func_info,{atom,predicate_scan},{atom,module_info},0}.
  {label,39}.
    {move,{atom,predicate_scan},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 41}.
  {label,40}.
    {line,[]}.
    {func_info,{atom,predicate_scan},{atom,module_info},1}.
  {label,41}.
    {move,{x,0},{x,1}}.
    {move,{atom,predicate_scan},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-change/3-fun-0-', 3, 43}.
  {label,42}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     14}]}.
    {func_info,{atom,predicate_scan},{atom,'-change/3-fun-0-'},3}.
  {label,43}.
    {'%',{var_info,{x,2},
                   [{type,{t_fun,1,{atom_key,1},{t_atom,[false,true]}}}]}}.
    {call_only,3,{f,18}}. % edit/3


{function, '-scan_many/3-lc$^0/1-0-', 3, 45}.
  {label,44}.
    {line,[{location,"artifacts/beam-local/part-2456/next-probe/predicate_scan.erl",
                     5}]}.
    {func_info,{atom,predicate_scan},{atom,'-scan_many/3-lc$^0/1-0-'},3}.
  {label,45}.
    {'%',{var_info,{x,1},[{type,{t_fun,1,any,{t_atom,[false,true]}}}]}}.
    {test,is_nonempty_list,{f,46},[{x,0}]}.
    {get_list,{x,0},{x,3},{x,0}}.
    {bif,element,{f,0},[{integer,2},{x,3}],{x,3}}.
    {allocate,3,4}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,10}}. % seek/3
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,45}}. % '-scan_many/3-lc$^0/1-0-'/3
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,46}.
    {test,is_nil,{f,47},[{x,0}]}.
    return.
  {label,47}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
