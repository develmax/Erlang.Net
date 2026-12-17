{module, binary_columns}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,1},{run,1}]}.

{attributes, []}.

{labels, 29}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     3}]}.
    {func_info,{atom,binary_columns},{atom,run},1}.
  {label,2}.
    {test,is_binary,{f,1},[{x,0}]}.
    {allocate,1,1}.
    {'try',{y,0},{f,3}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     4}]}.
    {call,1,{f,6}}. % decode/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[all]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[all]},
                             2 => {t_tuple,2,true,#{1 => {t_atom,[noted]}}}}}},
                      {{2,{t_atom,[exact]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[exact]},
                             2 => {t_integer,{0,65535}}}}},
                      {{3,{t_atom,[trailing]}},
                       {t_tuple,3,true,
                           #{1 => {t_atom,[trailing]},
                             2 => {t_integer,{0,65535}},
                             3 => {t_bitstring,8,false}}}},
                      {{4,{t_atom,[single]}},
                       {t_tuple,4,true,
                           #{1 => {t_atom,[single]},
                             2 => {t_tuple,2,true,#{1 => {t_atom,[noted]}}},
                             4 => {t_atom,[done]}}}},
                      {{6,{t_atom,[row]}},
                       {t_tuple,6,true,
                           #{1 => {t_atom,[row]},
                             2 => {t_atom,[left]},
                             4 => {t_tuple,2,true,#{1 => {t_atom,[noted]}}},
                             5 => {t_tuple,2,true,#{1 => {t_atom,[noted]}}},
                             6 => {t_atom,[done]}}}}],
                     none,none}}]}}.
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,4},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,throw}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,rejected},{x,1}]}}.
    {deallocate,1}.
    return.
  {label,4}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, decode, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     5}]}.
    {func_info,{atom,binary_columns},{atom,decode},1}.
  {label,6}.
    {'%',{var_info,{x,0},
                   [{type,{t_bitstring,8,false}},accepts_match_context]}}.
    {bs_start_match4,{atom,no_fail},1,{x,0},{x,0}}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,1,{literal,[]},8,1,{x,1}}]}}.
    {select_val,{tr,{x,1},{t_integer,{0,255}}},
                {f,15},
                {list,[{integer,4},
                       {f,12},
                       {integer,7},
                       {f,11},
                       {integer,9},
                       {f,10},
                       {integer,13},
                       {f,8},
                       {integer,21},
                       {f,7}]}}.
  {label,7}.
    {allocate,0,1}.
    {bs_get_tail,{x,0},{x,0},1}.
    {move,{atom,keep},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     25}]}.
    {call,2,{f,17}}. % fields/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     26}]}.
    {call,1,{f,19}}. % note/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[noted]}}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,all},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,8}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,1,{literal,[]},8,1,{x,1}}]}}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {bs_get_tail,{x,0},{x,0},1}.
    {move,{atom,keep},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     18}]}.
    {call,2,{f,17}}. % fields/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,9},[{x,0}]}.
    {get_list,{x,0},{y,0},{x,0}}.
    {test,is_nil,{f,9},[{tr,{x,0},{t_list,any,nil}}]}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     20}]}.
    {call,1,{f,19}}. % note/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[noted]}}}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,0},{list,[{atom,single},{x,0},{y,0},{atom,done}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {move,{atom,wrong_size},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     22}]}.
    {call_ext_last,3,{extfunc,erlang,raise,3},2}.
  {label,10}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_exactly,16},
                         {integer,1,{literal,[]},16,1,{x,1}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,exact},{x,1}]}}.
    return.
  {label,11}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_at_least,16,1},
                         {integer,1,{literal,[]},16,1,{x,1}},
                         {get_tail,2,1,{x,0}}]}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,trailing},{x,1},{x,0}]}}.
    return.
  {label,12}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {bs_get_tail,{x,0},{x,0},1}.
    {move,{atom,keep},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     8}]}.
    {call,2,{f,17}}. % fields/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{y,1},{x,0}}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {get_list,{x,0},{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     10}]}.
    {call,1,{f,19}}. % note/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[noted]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     11}]}.
    {call,1,{f,19}}. % note/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[noted]}}}}]}}.
    {test_heap,7,1}.
    {put_tuple2,{x,0},
                {list,[{atom,row},{atom,left},{y,1},{x,0},{y,0},{atom,done}]}}.
    {deallocate,2}.
    return.
  {label,13}.
    {move,{atom,short},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     12}]}.
    {call_ext_last,3,{extfunc,erlang,raise,3},2}.
  {label,14}.
    {move,{atom,empty},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     13}]}.
    {call_ext_last,3,{extfunc,erlang,raise,3},2}.
  {label,15}.
    {move,{atom,invalid},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     28}]}.
    {call_ext_only,3,{extfunc,erlang,raise,3}}.


{function, fields, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     30}]}.
    {func_info,{atom,binary_columns},{atom,fields},2}.
  {label,17}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[keep]}}]}}.
    {call_ext_only,1,{extfunc,erlang,binary_to_list,1}}.


{function, note, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     31}]}.
    {func_info,{atom,binary_columns},{atom,note},1}.
  {label,19}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {bif,get,{f,0},[{atom,seen}],{x,0}}.
    {put_list,{y,0},{x,0},{x,1}}.
    {move,{atom,seen},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     32}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,noted},{y,0}]}}.
    {deallocate,1}.
    return.


{function, open, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     34}]}.
    {func_info,{atom,binary_columns},{atom,open},1}.
  {label,21}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,24},1,[{x,0}],{x,0}}.
    {bs_match,{f,24},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,1,{literal,[]},8,1,{x,1}}]}}.
    {select_val,{tr,{x,1},{t_integer,{0,255}}},
                {f,24},
                {list,[{integer,1},{f,23},{integer,3},{f,22}]}}.
  {label,22}.
    {bs_match,{f,24},
              {x,0},
              {commands,[{ensure_at_least,8,8},
                         {integer,1,{literal,[]},8,1,{x,1}},
                         {get_tail,2,8,{x,0}}]}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,trailing},{x,1},{x,0}]}}.
    return.
  {label,23}.
    {bs_match,{f,24},
              {x,0},
              {commands,[{ensure_exactly,8},
                         {integer,1,{literal,[]},8,1,{x,1}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,exact},{x,1}]}}.
    return.
  {label,24}.
    {move,{atom,invalid},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2472/next-probe/binary_columns.erl",
                     38}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,binary_columns},{atom,module_info},0}.
  {label,26}.
    {move,{atom,binary_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,binary_columns},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,binary_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
