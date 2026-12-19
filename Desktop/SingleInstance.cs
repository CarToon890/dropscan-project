using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace DropScan.Desktop;

// Keeps one DropScan window per Windows user session. Later launches forward their paths over a pipe that only this user can open.
public sealed class SingleInstance : IDisposable
{
    const string Header = "DROPSCAN-OPEN-1";
    const int MaxPathLength = 32768;
    readonly Mutex mutex;
    readonly CancellationTokenSource stop = new();
    Task? listener;

    public string PipeName { get; }
    public bool IsPrimary { get; }
    public event Action<IReadOnlyList<string>>? Received;

    public SingleInstance(string? name = null)
    {
        name ??= "DropScan-" + (WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);
        PipeName = name + "-open";
        mutex = new Mutex(true, @"Local\" + name, out bool created);
        IsPrimary = created;
    }

    public void StartListening()
    {
        if (!IsPrimary || listener != null) return;
        listener = Task.Run(() => ListenAsync(stop.Token));
    }

    async Task ListenAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                var paths = await ReadAsync(pipe, token);
                if (paths != null) Received?.Invoke(paths);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                try { await Task.Delay(200, token); } catch (OperationCanceledException) { break; }
            }
        }
    }

    static async Task<IReadOnlyList<string>?> ReadAsync(Stream pipe, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
            if (await reader.ReadLineAsync(timeout.Token) != Header) return null;
            var paths = new List<string>();
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                if (paths.Count >= StartupArgs.MaxPaths) return null;
                if (line.Length is 0 or > MaxPathLength) return null;
                paths.Add(line);
            }
            return paths;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (IOException) { return null; }
    }

    // An empty path list only asks the running window to come to the front.
    public static async Task<bool> SendAsync(string pipeName, IEnumerable<string> paths, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        var lines = paths.ToArray();
        while (true)
        {
            try
            {
                using var cts = new CancellationTokenSource(timeout);
                await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync(cts.Token).ConfigureAwait(false);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { NewLine = "\n" };
                await writer.WriteLineAsync(Header).ConfigureAwait(false);
                foreach (var path in lines) await writer.WriteLineAsync(path).ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= deadline) return false;
                await Task.Delay(100).ConfigureAwait(false);
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        try { listener?.Wait(1000); } catch (AggregateException) { }
        if (IsPrimary) { try { mutex.ReleaseMutex(); } catch (ApplicationException) { } }
        mutex.Dispose();
        stop.Dispose();
    }
}
