{module, map_loop}.  %% version = 0

{exports, [{escape,0},
           {module_info,0},
           {module_info,1},
           {open,1},
           {start,1},
           {unsafe,2}]}.

{attributes, []}.

{labels, 30}.


{function, start, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",3}]}.
    {func_info,{atom,map_loop},{atom,start},1}.
  {label,2}.
    {move,{literal,#{count => 0,items => []}},{x,1}}.
    {call_only,2,{f,4}}. % loop/2


{function, loop, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",4}]}.
    {func_info,{atom,map_loop},{atom,loop},2}.
  {label,4}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_map,
                     {t_atom,[count,items]},
                     {t_union,none,
                         {t_list,
                             {t_number,any},
                             {t_union,none,nil,
                                 {t_integer,{0,'+inf'}},
                                 none,none,none}},
                         {t_integer,{0,'+inf'}},
                         none,none,none}}}]}}.
    {test,is_eq_exact,{f,5},[{x,0},{integer,0}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,9}}. % finish/1
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",5}]}.
    {gc_bif,'-',{f,0},2,[{x,0},{integer,1}],{x,2}}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {swap,{x,0},{x,1}}.
    {call,2,{f,7}}. % add/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[count,items]},
                     {t_union,none,
                         {t_list,
                             {t_number,any},
                             {t_union,none,nil,
                                 {t_integer,{0,'+inf'}},
                                 none,none,none}},
                         {t_integer,{0,'+inf'}},
                         none,none,none}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,4},1}. % loop/2


{function, add, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",6}]}.
    {func_info,{atom,map_loop},{atom,add},2}.
  {label,7}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[count,items]},
                     {t_union,none,
                         {t_list,
                             {t_number,any},
                             {t_union,none,nil,
                                 {t_integer,{0,'+inf'}},
                                 none,none,none}},
                         {t_integer,{0,'+inf'}},
                         none,none,none}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_number,any}}]}}.
    {get_map_elements,
        {f,6},
        {tr,{x,0},
            {t_map,
                {t_atom,[count,items]},
                {t_union,none,
                    {t_list,
                        {t_number,any},
                        {t_union,none,nil,
                            {t_integer,{0,'+inf'}},
                            none,none,none}},
                    {t_integer,{0,'+inf'}},
                    none,none,none}}},
        {list,[{atom,items},{x,3},{atom,count},{x,2}]}}.
    {gc_bif,'+',
        {f,0},
        4,
        [{tr,{x,2},
             {t_union,none,
                 {t_list,
                     {t_number,any},
                     {t_union,none,nil,{t_integer,{0,'+inf'}},none,none,none}},
                 {t_integer,{0,'+inf'}},
                 none,none,none}},
         {integer,1}],
        {x,2}}.
    {test_heap,2,4}.
    {put_list,{x,1},{x,3},{x,1}}.
    {put_map_assoc,{f,0},
                   {x,0},
                   {x,0},
                   3,
                   {list,[{atom,count},{x,2},{atom,items},{x,1}]}}.
    return.


{function, finish, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",7}]}.
    {func_info,{atom,map_loop},{atom,finish},1}.
  {label,9}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_map,
                     {t_atom,[count,items]},
                     {t_union,none,
                         {t_list,
                             {t_number,any},
                             {t_union,none,nil,
                                 {t_integer,{0,'+inf'}},
                                 none,none,none}},
                         {t_integer,{0,'+inf'}},
                         none,none,none}}}]}}.
    {get_map_elements,
        {f,8},
        {tr,{x,0},
            {t_map,
                {t_atom,[count,items]},
                {t_union,none,
                    {t_list,
                        {t_number,any},
                        {t_union,none,nil,
                            {t_integer,{0,'+inf'}},
                            none,none,none}},
                    {t_integer,{0,'+inf'}},
                    none,none,none}}},
        {list,[{atom,items},{x,2},{atom,count},{x,1}]}}.
    {allocate_heap,2,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {move,{x,2},{y,1}}.
    {make_fun3,{f,29},0,0,{y,0},{list,[]}}.
    {'%',{var_info,{y,0},[{fun_type,{t_number,{0,'+inf'}}}]}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,11}}. % seq/1
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {call_ext,2,{extfunc,lists,reverse,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,2,{extfunc,lists,foreach,2},1}.


{function, seq, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",8}]}.
    {func_info,{atom,map_loop},{atom,seq},1}.
  {label,11}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,
                     {t_list,
                         {t_number,any},
                         {t_union,none,nil,
                             {t_integer,{0,'+inf'}},
                             none,none,none}},
                     {t_integer,{0,'+inf'}},
                     none,none,none}}]}}.
    {test,is_eq_exact,
        {f,12},
        [{tr,{x,0},
             {t_union,none,
                 {t_list,
                     {t_number,any},
                     {t_union,none,nil,{t_integer,{0,'+inf'}},none,none,none}},
                 {t_integer,{0,'+inf'}},
                 none,none,none}},
         {integer,0}]}.
    {move,nil,{x,0}}.
    return.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{integer,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",9}]}.
    {call_ext_only,2,{extfunc,lists,seq,2}}.


{function, unsafe, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",10}]}.
    {func_info,{atom,map_loop},{atom,unsafe},2}.
  {label,14}.
    {test,is_eq_exact,{f,15},[{x,0},{integer,0}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,17}}. % mixed/1
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",11}]}.
    {gc_bif,'-',{f,0},1,[{x,0},{integer,1}],{x,0}}.
    {move,{literal,#{count => 0,items => []}},{x,1}}.
    {call_only,2,{f,14}}. % unsafe/2


{function, mixed, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",12}]}.
    {func_info,{atom,map_loop},{atom,mixed},1}.
  {label,17}.
    {test,is_map,{f,16},[{x,0}]}.
    {get_map_elements,{f,16},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,items},{x,2},{atom,count},{x,1}]}}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.


{function, open, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",13}]}.
    {func_info,{atom,map_loop},{atom,open},1}.
  {label,19}.
    {test,is_map,{f,18},[{x,0}]}.
    {get_map_elements,{f,18},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,items},{x,2},{atom,count},{x,1}]}}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,1},{x,2}]}}.
    return.


{function, escape, 0, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",14}]}.
    {func_info,{atom,map_loop},{atom,escape},0}.
  {label,21}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,23},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_cons,any,any}}]}}.
    return.


{function, captured, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",15}]}.
    {func_info,{atom,map_loop},{atom,captured},1}.
  {label,23}.
    {test,is_map,{f,22},[{x,0}]}.
    {get_map_elements,{f,22},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,items},{x,2},{atom,count},{x,1}]}}.
    {test_heap,2,3}.
    {put_list,{x,1},{x,2},{x,0}}.
    return.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,map_loop},{atom,module_info},0}.
  {label,25}.
    {move,{atom,map_loop},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,map_loop},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,map_loop},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-finish/1-fun-0-', 1, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2341/map_loop.erl",7}]}.
    {func_info,{atom,map_loop},{atom,'-finish/1-fun-0-'},1}.
  {label,29}.
    {gc_bif,abs,{f,0},1,[{x,0}],{x,0}}.
    return.
