using System.IO;
using System.IO.Pipes;
using System.Text;

namespace OmniPad.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = "Local\\OmniPad_SingleInstance_v1";
    private const string PipeName = "OmniPad_IPC_v1";

    private Mutex? _mutex;
    private CancellationTokenSource? _cts;

    public event Action<string[]>? ArgumentsReceived;

    public bool TryAcquirePrimary()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }
        return true;
    }

    public static bool TryForwardArgumentsToPrimary(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(700);
            using var writer = new StreamWriter(client, Encoding.UTF8) { AutoFlush = true };
            string payload = string.Join("\t", args);
            writer.WriteLine(payload);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartListening()
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    string? line = await reader.ReadLineAsync(token);
                    var receivedArgs = string.IsNullOrEmpty(line)
                        ? Array.Empty<string>()
                        : line.Split('\t', StringSplitOptions.RemoveEmptyEntries);

                    ArgumentsReceived?.Invoke(receivedArgs);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(150, token).ConfigureAwait(false);
                }
            }
        }, token);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
