using Erlang;

namespace Erlang.Tests;

internal static class NativeDistributionChecks
{
    internal static async Task Run()
    {
        object wake = NativeDistributionAccess.NewWake();
        NativeDistributionAccess.Wake(wake);
        Task beforeCheck = NativeDistributionAccess.Capture(wake);
        Require(!beforeCheck.IsCompleted);
        var queue = new System.Collections.Concurrent.ConcurrentQueue<int>();
        await Task.Run(() => Produce(queue, wake, 1));
        Require(queue.TryDequeue(out int first) && first == 1);
        await beforeCheck.WaitAsync(NativeDistributionNames.Timeout);
        Task afterEmpty = NativeDistributionAccess.Capture(wake);
        Require(!queue.TryDequeue(out _) && !afterEmpty.IsCompleted);
        await Task.Run(() => Produce(queue, wake, 2));
        await afterEmpty.WaitAsync(NativeDistributionNames.Timeout);
        Require(queue.TryDequeue(out int second) && second == 2);
        Task shared = NativeDistributionAccess.Capture(wake);
        Require(ReferenceEquals(shared, NativeDistributionAccess.Capture(wake)));
        NativeDistributionAccess.Wake(wake);
        await shared.WaitAsync(NativeDistributionNames.Timeout);
        Require(NativeDistributionAccess.Copy(NativeDistributionNames.Bytes, [255], [1, 10, 2, 10, 3])
            .AsSpan().SequenceEqual(new byte[] { 255, 1, 10, 2, 10, 3 }));
        Require(NativeDistributionAccess.Copy(
            NativeDistributionNames.Vector,
            [255],
            [],
            [[1, 10], [], [2, 10, 3]]
        )
            .AsSpan().SequenceEqual(new byte[] { 255, 1, 10, 2, 10, 3 }));
        Require(NativeDistributionAccess.Copy(NativeDistributionNames.Bytes, [], []).Length == 0);
        Refuses(NativeDistributionNames.Invalid, [], []);
        Refuses(NativeDistributionNames.Vector, [], []);
        Refuses(
            NativeDistributionNames.Vector,
            [],
            [1],
            [[2]]
        );
        Refuses(
            NativeDistributionNames.Bytes,
            [],
            [],
            [[1]]
        );
    }

    private static void Produce(System.Collections.Concurrent.ConcurrentQueue<int> queue, object wake, int value)
    {
        queue.Enqueue(value);
        NativeDistributionAccess.Wake(wake);
    }

    private static void Refuses(
        string kind,
        byte[] header,
        byte[] body,
        byte[][]? segments = null
    )
    {
        bool refused = false;
        try
        {
            _ = NativeDistributionAccess.Copy(
                kind,
                header,
                body,
                segments
            );
        }
        catch (InvalidDataException)
        {
            refused = true;
        }
        Require(refused);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(NativeDistributionNames.Failure);
    }
}
