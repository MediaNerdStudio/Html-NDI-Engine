using CefSharp;
using CefSharp.OffScreen;
using HtmlNdiEngine.Models;
using NewTek;

namespace HtmlNdiEngine.Engine;

public class CefWrapper : IDisposable
{
    private bool _disposedValue;
    private ChromiumWebBrowser? _browser;
    private readonly Func<nint> _senderPtr;
    private readonly int _frameRateN;
    private readonly int _frameRateD;
    private readonly double _minFrameIntervalMs;
    private DateTime _lastPaint = DateTime.MinValue;
    private DateTime _lastSentFrame = DateTime.MinValue;
    private readonly Thread _renderWatchdog;

    public int Width { get; }
    public int Height { get; }
    public string? Url { get; private set; }

    public CefWrapper(int width, int height, string initialUrl, ConverterConfig config, Func<nint> senderPtr)
    {
        Width = width;
        Height = height;
        Url = initialUrl;
        _senderPtr = senderPtr;
        (_frameRateN, _frameRateD) = config.FrameRateRational;
        _minFrameIntervalMs = 1000.0 / config.FrameRate;

        _browser = new ChromiumWebBrowser(initialUrl)
        {
            AudioHandler = new CustomAudioHandler(senderPtr),
        };

        _browser.Size = new System.Drawing.Size(Width, Height);
        _renderWatchdog = new Thread(RenderWatchDogThread) { IsBackground = true };
    }

    private void RenderWatchDogThread()
    {
        while (!_disposedValue)
        {
            if (DateTime.Now.Subtract(_lastPaint).TotalSeconds >= 1.0)
            {
                _browser?.GetBrowser()?.GetHost()?.Invalidate(PaintElementType.View);
            }

            Thread.Sleep(1000);
        }
    }

    public async Task InitializeWrapperAsync()
    {
        if (_browser is null)
        {
            return;
        }

        await _browser.WaitForInitialLoadAsync();

        _browser.GetBrowserHost().WindowlessFrameRate = Math.Max(1, _frameRateN / _frameRateD);
        _browser.ToggleAudioMute();

        _browser.Paint += OnBrowserPaint;
        _renderWatchdog.Start();
    }

    private void OnBrowserPaint(object? sender, OnPaintEventArgs e)
    {
        var senderPtr = _senderPtr();
        if (senderPtr == nint.Zero || sender is not ChromiumWebBrowser)
        {
            return;
        }

        _lastPaint = DateTime.Now;

        // Throttle to the configured frame rate (CEF may deliver more often than requested).
        if (_lastSentFrame != DateTime.MinValue &&
            (_lastPaint - _lastSentFrame).TotalMilliseconds < _minFrameIntervalMs - 0.5)
        {
            return;
        }

        _lastSentFrame = _lastPaint;

        var videoFrame = new NDIlib.video_frame_v2_t
        {
            FourCC = NDIlib.FourCC_type_e.FourCC_type_BGRA,
            frame_rate_N = _frameRateN,
            frame_rate_D = _frameRateD,
            frame_format_type = NDIlib.frame_format_type_e.frame_format_type_progressive,
            line_stride_in_bytes = e.Width * 4,
            picture_aspect_ratio = (float)e.Width / e.Height,
            p_data = e.BufferHandle,
            timecode = NDIlib.send_timecode_synthesize,
            xres = e.Width,
            yres = e.Height,
        };

        NDIlib.send_send_video_v2(senderPtr, ref videoFrame);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing && _browser is not null)
            {
                _browser.Paint -= OnBrowserPaint;
                _browser.Dispose();
            }

            _browser = null;
            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public void SetUrl(string url)
    {
        Url = url;
        _browser?.Load(url);
    }

    public void ScrollBy(int increment)
    {
        _browser?.SendMouseWheelEvent(0, 0, 0, increment, CefEventFlags.None);
    }

    public void Click(int x, int y)
    {
        var host = _browser?.GetBrowser()?.GetHost();
        if (host is null)
        {
            return;
        }

        host.SendMouseClickEvent(x, y, MouseButtonType.Left, false, 1, CefEventFlags.None);
        Thread.Sleep(100);
        host.SendMouseClickEvent(x, y, MouseButtonType.Left, true, 1, CefEventFlags.None);
    }

    public void SendKeystrokes(SendKeystrokeModel model)
    {
        var host = _browser?.GetBrowser()?.GetHost();
        if (host is null)
        {
            return;
        }

        foreach (var c in model.ToSend)
        {
            host.SendKeyEvent(new KeyEvent
            {
                Type = KeyEventType.KeyDown,
                NativeKeyCode = Convert.ToInt32(c),
            });
        }
    }

    public void RefreshPage()
    {
        _browser?.Reload();
    }
}
