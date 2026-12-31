using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CaptureSMX.Services
{
    public sealed class SingleInstance : IDisposable
    {
        readonly Mutex _mutex;
        readonly bool _ownsMutex;
        readonly string _pipeName;
        readonly CancellationTokenSource _cts = new();
        Task _serverTask;

        public bool IsFirstInstance { get; }
        public event Action<string> CommandReceived;

        public SingleInstance()
        {
            string user = Regex.Replace(Environment.UserName ?? "user", "[^A-Za-z0-9_.-]", "_");
            string key = $"{Process.GetCurrentProcess().SessionId}_{user}";
            _pipeName = "CaptureSMX.Pipe." + key;
            _mutex = new Mutex(true, "Local\\CaptureSMX.Instance." + key, out bool createdNew);
            IsFirstInstance = createdNew;
            _ownsMutex = createdNew;
        }

        public void StartServer()
        {
            if (!IsFirstInstance) return;
            _serverTask = Task.Run(ServerLoopAsync);
        }

        async Task ServerLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                    using var reader = new StreamReader(server, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                    string line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(line)) CommandReceived?.Invoke(line.Trim());
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception)
                {
                    try { await Task.Delay(150, _cts.Token).ConfigureAwait(false); } catch { break; }
                }
            }
        }

        public bool SendToExisting(string commandLine, int timeoutMs = 2500)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
                client.Connect(timeoutMs);
                using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
                writer.WriteLine(commandLine ?? "");
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { }
            try { _cts.Dispose(); } catch { }
            if (_ownsMutex)
            {
                try { _mutex.ReleaseMutex(); } catch { }
            }
            try { _mutex.Dispose(); } catch { }
        }
    }
}
