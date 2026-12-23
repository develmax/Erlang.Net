"""Launch a real DAP server for each engine, from the built DebugDemo folder."""
import json
import subprocess
import threading
import sys
from pathlib import Path
root=Path.cwd()
def run(engine):
    local = 'Clr' if engine == 'Mixed' else engine
    library = 'Beam' if engine == 'Mixed' else engine
    p=subprocess.Popen(['dotnet','bin/erlang-debug/Debug/net10.0/DebugDemo.dll'],stdin=subprocess.PIPE,stdout=subprocess.PIPE)
    timer=threading.Timer(90,p.kill)
    timer.start()
    seq=0
    events=[]
    output=[]
    def read():
        header=p.stdout.readline()
        assert header.startswith(b'Content-Length: '), (header,events,output)
        assert p.stdout.readline()==b'\r\n'
        msg=json.loads(p.stdout.read(int(header.split()[1])))
        if msg['type']=='event':
            events.append(msg)
            if msg['event']=='output': output.append(msg['body']['output'])
        return msg
    def event(name):
        while True:
            for e in events:
                if e['event']==name:
                    events.remove(e)
                    return e['body']
                assert e['event']!='terminated',(events,output)
            read()
    def send(command,**args):
        nonlocal seq
        seq+=1
        data=json.dumps(dict(seq=seq,type='request',command=command,arguments=args),ensure_ascii=False).encode()
        p.stdin.write(b'Content-Length: %d\r\n\r\n'%len(data)+data)
        p.stdin.flush()
        while True:
            r=read()
            if r['type']=='response':
                assert r['request_seq']==seq and r['success'],r
                return r.get('body')
    def stack(line):
        stop=event('stopped')
        tid=stop['threadId']
        assert any(t['id']==tid for t in send('threads')['threads'])
        frames=send('stackTrace',threadId=tid)['stackFrames']
        assert frames[0]['line']==line,frames
        return tid,frames
    def variables(handle):
        return {v['name']:v for v in send('variables',variablesReference=handle)['variables']}
    def locals_of(frame):
        scope=send('scopes',frameId=frame['id'])['scopes'][0]
        return variables(scope['variablesReference'])
    def expanded():
        send('launch', backend=local, args=['fail'])
        event('initialized')
        source = dict(path=str(root/'include/steps.hrl'))
        demo = dict(path=str(root/'src/demo.erl'))
        send('setExceptionBreakpoints', filters=['caught', 'uncaught'])
        assert len(send('loadedSources')['sources']) == 2
        checks = [dict(line=3), dict(line=9, condition='Missing =:= 2'),
                  dict(line=10, condition='Next =:= 1 andalso Acc > 100')]
        entries = send('setBreakpoints', source=source, breakpoints=checks)['breakpoints']
        assert [point['verified'] for point in entries] == [False, False, True], entries
        points = send('setBreakpoints', source=demo, breakpoints=[
            dict(line=8, condition='os:cmd(bad)'), dict(line=9, condition='Sum == 20001')])['breakpoints']
        assert [point['verified'] for point in points] == [False, True], points
        send('configurationDone')
        tid, frames = stack(10)
        assert len(frames) == 2 and Path(frames[0]['source']['path']) == root/'include/steps.hrl', frames
        scope = locals_of(frames[0])
        assert scope['Acc']['value'] == '19998' and scope['Next']['value'] == '1', scope
        print('PASS', engine, 'expanded header, inactive form omitted, conditional stop after 19998 tail calls, depth 2')
        send('continue', threadId=tid)
        tid, frames = stack(9)
        scope = locals_of(frames[0])
        assert scope['Total']['value'] == '20000' and scope['Inc']['value'] == '1'
        print('PASS', engine, 'closure scope, captured variable and macro result')
        send('continue', threadId=tid)
        tid, frames = stack(14)
        assert send('exceptionInfo', threadId=tid)['exceptionId'] == 'caught'
        assert locals_of(frames[0])['Why']['value'] == 'trapped'
        print('PASS', engine, 'caught exception and reason')
        send('continue', threadId=tid)
        tid, frames = stack(18)
        error = send('exceptionInfo', threadId=tid)
        assert error['exceptionId'] == 'error' and error['description'] == 'unhandled', error
        assert 'Why' not in locals_of(frames[0])
        send('continue', threadId=tid)
        assert event('exited')['exitCode'] == 1
        event('terminated')
        send('disconnect')
        assert p.wait(timeout=5) == 1
        print('PASS', engine, 'unhandled exception, scope exit and failure status')

    try:
        features = send('initialize',adapterID='erlang-net')
        assert features['supportsConditionalBreakpoints'] and features['supportsExceptionInfoRequest']
        if (root/'include/steps.hrl').is_file():
            return expanded()
        send('launch', backend=local, args=['ёж'], stopOnEntry=True)
        event('initialized')
        source=dict(path=str(root/'src/demo.erl'))
        points=send('setBreakpoints',source=source,breakpoints=[dict(line=3),dict(line=7)])['breakpoints']
        assert [point['verified'] for point in points]==[False,True],points
        assert len(send('loadedSources')['sources'])==2
        locations = send('breakpointLocations',source=source,line=4,endLine=8)
        assert [b['line'] for b in locations['breakpoints']]==[5,6,7,8]
        send('configurationDone')
        tid,frames=stack(5)
        assert locals_of(frames[0]).keys() == {'Args'}
        send('continue',threadId=tid)
        tid,frames=stack(7)
        assert frames[0]['name']=='demo:main/1 ['+local+']',frames
        values=locals_of(frames[0])
        assert values['Base']['value']=='40' and 'Total' not in values,values
        repeated = send('stackTrace',threadId=tid,levels=1)['stackFrames'][0]
        assert repeated['id'] == frames[0]['id']
        watch = send('evaluate',frameId=repeated['id'],expression='Order',context='hover')
        assert watch['indexedVariables']==3 and watch['variablesReference']==values['Order']['variablesReference']
        page = send('variables',variablesReference=watch['variablesReference'],start=1,count=1)['variables']
        assert len(page)==1 and page[0]['name'] in ('[2]', '[2] base') and page[0]['value']=='40'
        print('PASS',engine,'stable frames, hover and tuple paging')
        order=variables(values['Order']['variablesReference'])
        if 'Packet' in values:
            assert order['[2] base']['value']=='40', order
            packet = variables(values['Packet']['variablesReference'])
            payload = packet['payload']
            assert payload['value']=='<<255,5:3>>', payload
            parts = variables(payload['variablesReference'])
            assert parts['[0]']['value']=='255' and parts['[1]:3']['value']=='5'
            print('PASS',engine,'record fields and nested map, binary and partial byte')
        assert variables(order.get('[3] fees',order.get('[3]'))['variablesReference'])['[1]']['value']=='2'
        print('PASS',engine,'verified breakpoint, arguments, tuple and list children')
        send('stepIn',threadId=tid)
        tid,frames=stack(5)
        assert len(frames)==2 and frames[0]['source']['path'].endswith('price.erl'),frames
        assert frames[0]['name']=='price:add/1 ['+library+']',frames
        if engine=='Mixed':
            assert Path(frames[0]['source']['path'])==root/'library/src/price.erl'
        assert locals_of(frames[1])['Base']['value']=='40'
        assert locals_of(frames[0])['Fee']['value']=='2'
        print('PASS',engine,'step in, nested stack and caller scope')
        send('next',threadId=tid)
        tid,frames=stack(6)
        assert send('evaluate',frameId=frames[0]['id'],expression='Result')['result']=='42'
        print('PASS',engine,'step over and watch Result=42')
        send('next',threadId=tid)
        tid,frames=stack(8)
        scoped=locals_of(frames[0])
        assert scoped['Amount']['value']=='42' and 'Summary' not in scoped
        send('next',threadId=tid)
        tid,frames=stack(9)
        assert locals_of(frames[0])['Summary']['value']=='{42,[3]}'
        print('PASS',engine,'case branch pattern and local bindings')
        send('stepOut',threadId=tid)
        tid,frames=stack(8)
        assert len(frames)==1 and locals_of(frames[0])['Total']['value']=='{42,[3]}'
        send('continue',threadId=tid)
        assert event('exited')['exitCode']==0,output
        event('terminated')
        send('disconnect')
        assert p.wait(timeout=5)==0 and '42' in ''.join(output)
        print('PASS',engine,'step out, continue, output and exit')
    finally:
        timer.cancel()
        if p.poll() is None:
            p.kill()
        p.wait()
for engine in sys.argv[1:] or ['Clr','Beam']:
    run(engine)
