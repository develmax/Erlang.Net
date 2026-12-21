using System.Runtime.ExceptionServices;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    private const string ProcessAtomDOWN = "DOWN";
    private const string ProcessAtomKilled = "killed";
    private const string ProcessAtomNoproc = "noproc";
    private const string ProcessAtomNormal = "normal";
    private const string ProcessAtomProcess = "process";

    // The source preprocessor and its client are independent processes. An
    // exit sends DOWN after the last reply, even when the monitor was created
    // after the request. The compiler owns, joins and releases both processes.
    internal sealed class ProcessMonitor(Session observer, Session target)
    {
        internal readonly Session Observer = observer;
        internal readonly Session Target = target;

        internal void Notify(object reason) =>
            Observer.Inbox.Post(new object[] { ProcessAtomDOWN, this, ProcessAtomProcess, Target, reason });
    }

    internal sealed class PassMailbox
    {
        private readonly object gate = new();
        private readonly List<object> messages = new();
        private readonly HashSet<ProcessMonitor> monitors = new();
        private bool cancelled;
        private object? exitReason;
        private ExceptionDispatchInfo? workerFailure;

        public void Post(object message)
        {
            lock (gate)
            {
                if (exitReason is not null || cancelled)
                {
                    return;
                }

                messages.Add(message);
                Monitor.PulseAll(gate);
            }
        }

        public Func<object>? Select(Func<object, Func<object>?> match, long? timeout)
        {
            long start = Environment.TickCount64;
            int position = 0;
            lock (gate)
            {
                while (true)
                {
                    workerFailure?.Throw();
                    if (cancelled)
                    {
                        throw new OperationCanceledException();
                    }

                    // Only the owner receives. An unmatched message retains
                    // its place across new arrivals and the next receive.
                    while (position < messages.Count)
                    {
                        var result = match(messages[position]);
                        if (result is not null)
                        {
                            messages.RemoveAt(position);

                            return result;
                        }

                        position++;
                    }

                    if (timeout is not long milliseconds)
                    {
                        Monitor.Wait(gate);
                        continue;
                    }

                    long remaining = milliseconds - (Environment.TickCount64 - start);
                    if (remaining <= 0)
                    {
                        return null;
                    }

                    Monitor.Wait(gate, (int)Math.Min(remaining, int.MaxValue));
                }
            }
        }

        public ProcessMonitor MonitorProcess(Session observer, Session target)
        {
            var monitor = new ProcessMonitor(observer, target);
            lock (gate)
            {
                if (exitReason is null)
                {
                    monitors.Add(monitor);

                    return monitor;
                }
            }

            monitor.Notify(ProcessAtomNoproc);

            return monitor;
        }

        public bool Demonitor(ProcessMonitor monitor, bool flush)
        {
            lock (gate)
            {
                monitors.Remove(monitor);
            }

            if (flush)
            {
                var observer = monitor.Observer.Inbox;
                lock (observer.gate)
                {
                    observer.messages.RemoveAll(item => item is object[] { Length: 5 } down
                        && down[0] is ProcessAtomDOWN && down[1] == monitor);
                }
            }

            return true;
        }

        public void Complete(object reason)
        {
            lock (gate)
            {
                exitReason = reason;
                foreach (ProcessMonitor monitor in monitors)
                {
                    monitor.Notify(reason);
                }

                monitors.Clear();
            }
        }

        public void Stop(Exception? failure = null)
        {
            lock (gate)
            {
                if (failure is not null)
                {
                    workerFailure = ExceptionDispatchInfo.Capture(failure);
                }

                cancelled = true;
                Monitor.PulseAll(gate);
            }
        }
    }

    private static void Send(object target, object message)
    {
        if (target is not Session process)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        process.Inbox.Post(message);
    }

    private static object Spawn(object body, bool monitor = false)
    {
        if (body is not Closure { Arity: 0 })
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        Session owner = Local;
        var child = new Session
        {
            WorkingDirectory = owner.WorkingDirectory,
            Files = owner.Files,
            Asn1 = owner.Asn1
        };
        var worker = new Thread(
            () =>
        {
            Current = child;
            object reason = ProcessAtomNormal;
            try
            {
                Apply(body, []);
            }
            catch (Fault exit) when (exit.Kind == ErlangExceptionClasses.Exit)
            {
                reason = exit.Reason;
            }
            catch (OperationCanceledException)
            {
                reason = ProcessAtomKilled;
            }
            catch (Exception error)
            {
                owner.Inbox.Stop(error);
            }
            finally
            {
                JoinChildren(child);
                child.Inbox.Complete(reason);
                Current = null;
            }
        },
            BeamPassCompiler.CompilerStackBytes
        )
        { IsBackground = true };
        // Install the monitor before the child can send a reply or exit.
        object result = monitor
            ? new object[] { child, child.Inbox.MonitorProcess(owner, child) }
            : child;
        owner.Children.Add((child, worker));
        worker.Start();

        return result;
    }

    internal static void JoinChildren(Session owner)
    {
        foreach (var (child, worker) in owner.Children)
        {
            child.Inbox.Stop();
            worker.Join();
        }

        owner.Children.Clear();
    }
}
