using HtmlNdiEngine.Models;
using NewTek;
using NewTek.NDI;
using Serilog;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HtmlNdiEngine.Engine;

/// <summary>
/// One HTML→NDI converter: an offscreen Chromium browser, an NDI sender,
/// and an HTTP control API on its own port.
/// </summary>
public class ConverterInstance : INotifyPropertyChanged, IDisposable
{
    private CefWrapper? _wrapper;
    private nint _ndiSender;
    private Thread? _kvmThread;
    private Thread? _browserThread;
    private volatile bool _running;
    private ControlApiServer? _api;
    private string _status = "Stopped";
    private int _assignedPort;
    private string? _currentUrl;

    public ConverterConfig Config { get; }

    public string Status { get => _status; private set => SetField(ref _status, value); }
    public int AssignedPort { get => _assignedPort; private set => SetField(ref _assignedPort, value); }
    public string? CurrentUrl { get => _currentUrl; private set => SetField(ref _currentUrl, value); }
    public bool IsRunning => _running;

    public ConverterInstance(ConverterConfig config)
    {
        Config = config;
        _currentUrl = config.Url;
    }

    public void Start()
    {
        if (_running)
        {
            return;
        }

        Status = "Starting…";

        // NDI sender. The NDI runtime is an optional system install; report its
        // absence on this converter instead of taking the whole app down.
        try
        {
            var settings = new NDIlib.send_create_t
            {
                p_ndi_name = UTF.StringToUtf8(Config.Name),
            };

            _ndiSender = NDIlib.send_create(ref settings);
            if (_ndiSender == nint.Zero)
            {
                Status = "NDI sender failed";
                return;
            }

            var capabilitiesPtr = UTF.StringToUtf8("<ndi_capabilities ntk_kvm=\"true\" />" + "\0");
            var metaframe = new NDIlib.metadata_frame_t { p_data = capabilitiesPtr };
            NDIlib.send_add_connection_metadata(_ndiSender, ref metaframe);
            Marshal.FreeHGlobal(capabilitiesPtr);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[{Name}] NDI unavailable", Config.Name);
            if (_ndiSender != nint.Zero)
            {
                try { NDIlib.send_destroy(_ndiSender); } catch { }
                _ndiSender = nint.Zero;
            }

            Status = "NDI runtime missing";
            return;
        }

        // Control API
        _api = new ControlApiServer(this);
        var port = Config.Port > 0 ? Config.Port : FindFreePort();
        try
        {
            _api.Start(port);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[{Name}] Failed to bind port {Port}", Config.Name, port);
            NDIlib.send_destroy(_ndiSender);
            _ndiSender = nint.Zero;
            Status = $"Port {port} in use";
            return;
        }

        AssignedPort = port;
        _running = true;

        StartKvmThread();

        // Create the browser on a dedicated thread with a single-thread sync
        // context, as CefSharp offscreen requires (same as upstream).
        _browserThread = new Thread(() =>
        {
            try
            {
                AsyncContext.Run(async () =>
                {
                    _wrapper = new CefWrapper(
                        Config.Width, Config.Height, Config.Url, Config,
                        () => _ndiSender);
                    await _wrapper.InitializeWrapperAsync();
                });

                Status = "Running";
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[{Name}] Browser init failed", Config.Name);
                Status = "Browser failed";
            }
        })
        { IsBackground = true };
        _browserThread.Start();
    }

    private void StartKvmThread()
    {
        var width = Config.Width;
        var height = Config.Height;

        _kvmThread = new Thread(() =>
        {
            var metadata = new NDIlib.metadata_frame_t();
            float x = 0, y = 0;

            while (_running)
            {
                var result = NDIlib.send_capture(_ndiSender, ref metadata, 1000);
                if (result == NDIlib.frame_type_e.frame_type_metadata)
                {
                    var converted = UTF.Utf8ToString(metadata.p_data);
                    if (converted.StartsWith("<ndi_kvm u=\""))
                    {
                        try
                        {
                            var binary = Convert.FromBase64String(
                                converted.Replace("<ndi_kvm u=\"", "").Replace("\"/>", ""));
                            var opcode = binary[0];
                            if (opcode == 0x03)
                            {
                                x = BitConverter.ToSingle(binary, 1);
                                y = BitConverter.ToSingle(binary, 5);
                            }
                            else if (opcode == 0x04)
                            {
                                _wrapper?.Click((int)(x * width), (int)(y * height));
                            }
                        }
                        catch { }
                    }

                    NDIlib.send_free_metadata(_ndiSender, ref metadata);
                }
            }
        })
        { IsBackground = true };
        _kvmThread.Start();
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        Status = "Stopping…";

        Task.Run(() =>
        {
            try { _api?.Dispose(); } catch { }
            try { _wrapper?.Dispose(); } catch { }
            _wrapper = null;

            if (_ndiSender != nint.Zero)
            {
                NDIlib.send_destroy(_ndiSender);
                _ndiSender = nint.Zero;
            }

            Status = "Stopped";
        });
    }

    public void SetUrl(string url)
    {
        _wrapper?.SetUrl(url);
        CurrentUrl = url;
    }

    public void ScrollBy(int increment) => _wrapper?.ScrollBy(increment);
    public void Click(int x, int y) => _wrapper?.Click(x, y);
    public void SendKeystrokes(string text) =>
        _wrapper?.SendKeystrokes(new SendKeystrokeModel { ToSend = text });
    public void Refresh() => _wrapper?.RefreshPage();

    private static int FindFreePort()
    {
        // Try from 9999 upward for a port that is actually free. Probe the
        // same wildcard address the API binds; a loopback-only bind can miss
        // an existing 0.0.0.0 listener on Windows.
        for (var port = 9999; port < 10999; port++)
        {
            try
            {
                var l = new TcpListener(IPAddress.Any, port);
                l.Start();
                l.Stop();
                return port;
            }
            catch (SocketException) { }
        }

        // Fallback: let the OS pick.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var p = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return p;
    }

    public void Dispose() => Stop();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(
            () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)));
    }
}
