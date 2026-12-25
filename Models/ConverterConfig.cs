using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace HtmlNdiEngine.Models;

public class ConverterConfig : INotifyPropertyChanged
{
    private string _name = "HTML5";
    private string _url = "https://testpattern.tractusevents.com/";
    private int _width = 1920;
    private int _height = 1080;
    private double _frameRate = 60;
    private int _port; // 0 = auto-assign
    private bool _autoStart;

    public string Name { get => _name; set => SetField(ref _name, value); }
    public string Url { get => _url; set => SetField(ref _url, value); }
    public int Width { get => _width; set => SetField(ref _width, value); }
    public int Height { get => _height; set => SetField(ref _height, value); }
    public double FrameRate { get => _frameRate; set => SetField(ref _frameRate, value); }
    public int Port { get => _port; set => SetField(ref _port, value); }
    public bool AutoStart { get => _autoStart; set => SetField(ref _autoStart, value); }

    /// <summary>Frame rate numerator/denominator for NDI (e.g. 30000/1001 for 29.97).</summary>
    public (int N, int D) FrameRateRational => FrameRate switch
    {
        29.97 => (30000, 1001),
        59.94 => (60000, 1001),
        23.976 => (24000, 1001),
        var f => ((int)Math.Round(f), 1),
    };

    /// <summary>CEF windowless frame rate (integer, ceiling of target).</summary>
    public int CefFrameRate => Math.Max(1, (int)Math.Ceiling(FrameRate));

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
