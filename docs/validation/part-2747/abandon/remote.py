"""Demonstrate pending and completed OTP spawn_request outcomes on a private loopback pair."""
import argparse
import os
from pathlib import Path
import secrets
import socket
import threading
import subprocess
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("erl", type=Path)
    parser.add_argument("--root",type=Path,default=Path.cwd())
    parser.add_argument("--count",type=int,choices=(1,2),default=1)
    parser.add_argument("--tries",type=int,choices=range(1,17),default=1)
    opts = parser.parse_args()
    erl = opts.erl.resolve(strict=True)
    erlc = erl.with_name("erlc" + erl.suffix)
    if (erl.parent.parent / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
        raise SystemExit("Expected OTP 29.2.1")
    root = opts.root.resolve(strict=True)
    source = Path(__file__).resolve().parent
    (root / "artifacts").mkdir(exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="abandon-loopback-", dir=root / "artifacts"))
    print("Logs", work, flush=True)
    env = dict(os.environ, TEMP=str(work), TMP=str(work), TMPDIR=str(work))
    for key in ("ERL_LIBS", "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_ROOTDIR", "ERLANG_HOME",
                "ERL_EPMD_PORT", "ERL_EPMD_ADDRESS", "ERL_INETRC"):
        env.pop(key, None)
    env.update(ERL_FLAGS=f"+S {opts.count}:{opts.count} +SDcpu 1:1 +SDio 1 +A 1",
               ERL_CRASH_DUMP_SECONDS="0")
    subprocess.run([erlc, "-o", work, source / "abandon_epmd.erl", source / "abandon_remote.erl"],
                   env=env,cwd=work,timeout=60,check=True)
    for index in range(opts.tries):
        run_pair(erl,work,env,index)


def run_pair(erl,work,env,index):
    peer = "receiver" + secrets.token_hex(6)
    origin = "caller" + secrets.token_hex(6)
    cookie = "K" + secrets.token_hex(24)
    flags = env["ERL_FLAGS"] + " -setcookie " + cookie
    options = dict(cwd=work, stdin=subprocess.DEVNULL, stderr=subprocess.STDOUT,
                   stdout=subprocess.PIPE,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    marker = work / f"{index}.held"
    def launch(name,role,port=0):
        variables = dict(env, ERL_FLAGS=flags, TEST_PEER=peer, TEST_PORT=str(port), TEST_GATE=str(marker))
        args = [erl,"-noshell","-noinput","-pa",work,"-no_epmd","-proto_dist","inet_tcp","-epmd_module","abandon_epmd",
                "-kernel","inet_dist_use_interface","{127,0,0,1}","logger_level","emergency",
                "-name",name+"@127.0.0.1","-s","abandon_remote",role,"-s","init","stop"]
        return subprocess.Popen(args,env=variables,**options)

    def save(role,output):
        clean = output.replace(cookie.encode(),b"[redacted]")
        (work / f"{index}-{role}.log").write_bytes(clean)
        return clean.decode(errors="replace").strip()

    def finish(process):
        try:
            return process.communicate(timeout=30)[0]
        except subprocess.TimeoutExpired:
            process.kill()
            process.communicate()
            raise RuntimeError("A private test VM did not shut down") from None

    installed = b""
    server = launch(peer,"server")
    ready = server.stdout.readline()
    try:
        if not ready.startswith(b"ready "):
            raise RuntimeError(save("startup",ready))
        port = int(ready.split()[1])
        # Both test VMs run the stock OTP protocol. Forward the pair's
        # byte streams unchanged and hold replies until the linked child
        # has installed trap_exit. No distribution bytes enter the logs.
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
            listener.bind(("127.0.0.1",0))
            listener.listen(1)
            listener.settimeout(12)
            client = launch(origin,"client",listener.getsockname()[1])
            gate = threading.Event()
            gate.set()
            prefix = b""
            try:
                incoming, _ = listener.accept()
                with incoming, socket.create_connection(("127.0.0.1",port),timeout=12) as outgoing:
                    incoming.settimeout(12)
                    def forward(src,dst,hold):
                        try:
                            while data := src.recv(16384):
                                if hold and not gate.wait(12):
                                    raise TimeoutError("Output gate timed out")
                                dst.sendall(data)
                        except OSError:
                            pass
                        finally:
                            try:
                                dst.shutdown(socket.SHUT_WR)
                            except OSError:
                                pass
                    threads = [threading.Thread(target=forward,args=(incoming,outgoing,False)),
                               threading.Thread(target=forward,args=(outgoing,incoming,True))]
                    for thread in threads:
                        thread.start()
                    prefix = client.stdout.readline()
                    if prefix.strip()!=b"connected":
                        raise RuntimeError(save("handshake",prefix))
                    gate.clear()
                    marker.write_bytes(b"held")
                    signal = client.stdout.readline()
                    prefix += signal
                    if signal.strip()!=b"abandoned":
                        raise RuntimeError(save("abandon",prefix))
                    installed = server.stdout.readline()
                    if installed.strip()!=b"installed":
                        raise RuntimeError(save("install",installed))
                    gate.set()
                    result = save("client",prefix+finish(client)).splitlines()[-1]
                for thread in threads:
                    thread.join(15)
                    if thread.is_alive():
                        raise RuntimeError("Unclosed test connection")
            finally:
                gate.set()
                if client.poll() is None:
                    save("client",prefix+finish(client))
        expected = "ok pending=true unlinked=true duplicate=false foreign=false exit=abandoned completed=false"
        if client.returncode or result != expected:
            raise RuntimeError(result[-1500:])
        print(result,flush=True)
    finally:
        status = save("server",ready + installed + finish(server))
        if server.returncode or status.splitlines()[-1:] != ["stopped"]:
            print("Private peer exit",server.returncode,status[-500:],flush=True)
            raise RuntimeError("Peer did not confirm shutdown")


if __name__ == "__main__":
    main()
