{module, unique_acc}.  %% version = 0

{exports, [{ensure,2},
           {insert,2},
           {module_info,0},
           {module_info,1},
           {start,2},
           {wrong,3}]}.

{attributes, []}.

{labels, 21}.


{function, start, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",4}]}.
    {func_info,{atom,unique_acc},{atom,start},2}.
  {label,2}.
    {test_heap,5,2}.
    {put_tuple2,{x,1},{list,[{atom,store},{x,1},nil,{atom,empty}]}}.
    {call_only,2,{f,4}}. % add/2


{function, add, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",5}]}.
    {func_info,{atom,unique_acc},{atom,add},2}.
  {label,4}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[store]},
                                     3 => nil,
                                     4 => {t_atom,[empty]}}}}]}}.
    {allocate_heap,1,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {move,{x,1},{y,0}}.
    {make_fun3,{f,19},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_map,any,any}}]}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",6}]}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {test_heap,5,1}.
    {update_record,{atom,inplace},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,
                                #{1 => {t_atom,[store]},
                                  3 => nil,
                                  4 => {t_atom,[empty]}}}},
                   {x,0},
                   {list,[2,{x,0}]}}.
    {deallocate,1}.
    return.


{function, insert, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",11}]}.
    {func_info,{atom,unique_acc},{atom,insert},2}.
  {label,6}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",12}]}.
    {call_ext,2,{extfunc,maps,is_key,2}}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,false}]}.
    {move,{atom,marker},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",13}]}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",12}]}.
    {badmatch,{x,0}}.


{function, ensure, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",14}]}.
    {func_info,{atom,unique_acc},{atom,ensure},2}.
  {label,9}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",15}]}.
    {call_ext,2,{extfunc,maps,is_key,2}}.
    {test,is_eq_exact,{f,10},[{x,0},{atom,true}]}.
    {move,{atom,changed},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",16}]}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",15}]}.
    {badmatch,{x,0}}.


{function, wrong, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",17}]}.
    {func_info,{atom,unique_acc},{atom,wrong},3}.
  {label,12}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",18}]}.
    {call_ext,2,{extfunc,maps,is_key,2}}.
    {test,is_eq_exact,{f,13},[{x,0},{atom,false}]}.
    {move,{atom,another},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",19}]}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",18}]}.
    {badmatch,{x,0}}.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,unique_acc},{atom,module_info},0}.
  {label,15}.
    {move,{atom,unique_acc},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,unique_acc},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,unique_acc},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-add/2-fun-0-', 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",6}]}.
    {func_info,{atom,unique_acc},{atom,'-add/2-fun-0-'},2}.
  {label,19}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",7}]}.
    {call_ext,2,{extfunc,maps,is_key,2}}.
    {test,is_eq_exact,{f,20},[{x,0},{atom,false}]}.
    {move,{integer,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",8}]}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2296/unique_acc.erl",7}]}.
    {badmatch,{x,0}}.
