{module, nested_mapper}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{produce,1},{run,1},{wrapped,1}]}.

{attributes, []}.

{labels, 41}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     3}]}.
    {func_info,{atom,nested_mapper},{atom,run},1}.
  {label,2}.
    {call_only,1,{f,34}}. % '-run/1-lc$^0/1-0-'/1


{function, wrapped, 1, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     4}]}.
    {func_info,{atom,nested_mapper},{atom,wrapped},1}.
  {label,4}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     7}]}.
    {call,1,{f,26}}. % '-wrapped/1-lc$^0/1-0-'/1
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_list,
         {t_tuple,2,true,
          #{1 => {t_atom,[packed]},
            2 =>
             {t_list,
              {t_union,none,none,none,
               [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}},
                {{2,{t_atom,[packed]}},
                 {t_tuple,2,true,
                  #{1 => {t_atom,[packed]},2 => {t_list,any,any}}}}],
               none,none},
              nil}}},
         nil}}]}}.
    {call_last,1,{f,13},0}. % pack/1


{function, produce, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     8}]}.
    {func_info,{atom,nested_mapper},{atom,produce},1}.
  {label,6}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     9}]}.
    {call,1,{f,8}}. % rows/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {call,1,{f,19}}. % '-produce/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},nil},
                     nil}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.


{function, rows, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     11}]}.
    {func_info,{atom,nested_mapper},{atom,rows},1}.
  {label,8}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,is_tagged_tuple,{f,7},[{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,a}]}.
    {test_heap,2,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    return.
  {label,9}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,b}]}.
    {move,nil,{x,0}}.
    return.


{function, item, 1, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     13}]}.
    {func_info,{atom,nested_mapper},{atom,item},1}.
  {label,11}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {bif,get,{f,0},[{atom,seen}],{x,0}}.
    {put_list,{y,0},{x,0},{x,1}}.
    {move,{atom,seen},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,item},{y,0}]}}.
    {deallocate,1}.
    return.


{function, pack, 1, 13}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     14}]}.
    {func_info,{atom,nested_mapper},{atom,pack},1}.
  {label,13}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_list,
         {t_union,none,none,none,
          [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}},
           {{2,{t_atom,[packed]}},
            {t_tuple,2,true,
             #{1 => {t_atom,[packed]},
               2 =>
                {t_list,
                 {t_union,none,none,none,
                  [{{2,{t_atom,[item]}},
                    {t_tuple,2,true,#{1 => {t_atom,[item]}}}},
                   {{2,{t_atom,[packed]}},
                    {t_tuple,2,true,
                     #{1 => {t_atom,[packed]},2 => {t_list,any,any}}}}],
                  none,none},
                 nil}}}}],
          none,none},
         nil}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,packed},{x,0}]}}.
    return.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,nested_mapper},{atom,module_info},0}.
  {label,15}.
    {move,{atom,nested_mapper},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,nested_mapper},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_mapper},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-produce/1-lc$^0/1-0-', 1, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     9}]}.
    {func_info,{atom,nested_mapper},{atom,'-produce/1-lc$^0/1-0-'},1}.
  {label,19}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,22}}. % '-produce/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,19}}. % '-produce/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},nil},
                     nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    return.


{function, '-produce/1-lc$^1/1-1-', 1, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     9}]}.
    {func_info,{atom,nested_mapper},{atom,'-produce/1-lc$^1/1-1-'},1}.
  {label,22}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,11}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,22}}. % '-produce/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,23}.
    {test,is_nil,{f,24},[{x,0}]}.
    return.
  {label,24}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-wrapped/1-lc$^0/1-0-', 1, 26}.
  {label,25}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     7}]}.
    {func_info,{atom,nested_mapper},{atom,'-wrapped/1-lc$^0/1-0-'},1}.
  {label,26}.
    {test,is_nonempty_list,{f,27},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     6}]}.
    {call,1,{f,30}}. % '-wrapped/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     5}]}.
    {call,1,{f,13}}. % pack/1
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_atom,[packed]},
           2 =>
            {t_list,
             {t_union,none,none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}},
               {{2,{t_atom,[packed]}},
                {t_tuple,2,true,
                 #{1 => {t_atom,[packed]},
                   2 => {t_list,{t_tuple,2,false,#{}},nil}}}}],
              none,none},
             nil}}}}]}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     7}]}.
    {call,1,{f,26}}. % '-wrapped/1-lc$^0/1-0-'/1
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_list,
         {t_tuple,2,true,
          #{1 => {t_atom,[packed]},
            2 =>
             {t_list,
              {t_union,none,none,none,
               [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}},
                {{2,{t_atom,[packed]}},
                 {t_tuple,2,true,
                  #{1 => {t_atom,[packed]},2 => {t_list,any,any}}}}],
               none,none},
              nil}}},
         nil}}]}}.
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


{function, '-wrapped/1-lc$^1/1-1-', 1, 30}.
  {label,29}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     6}]}.
    {func_info,{atom,nested_mapper},{atom,'-wrapped/1-lc$^1/1-1-'},1}.
  {label,30}.
    {test,is_nonempty_list,{f,31},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     5}]}.
    {call,1,{f,11}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     6}]}.
    {call,1,{f,30}}. % '-wrapped/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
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


{function, '-run/1-lc$^0/1-0-', 1, 34}.
  {label,33}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     3}]}.
    {func_info,{atom,nested_mapper},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,34}.
    {test,is_nonempty_list,{f,35},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,38}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,34}}. % '-run/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},nil},
                     nil}}]}}.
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


{function, '-run/1-lc$^1/1-1-', 1, 38}.
  {label,37}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2521/next-probe/nested_mapper.erl",
                     3}]}.
    {func_info,{atom,nested_mapper},{atom,'-run/1-lc$^1/1-1-'},1}.
  {label,38}.
    {test,is_nonempty_list,{f,39},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,11}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[item]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,38}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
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
