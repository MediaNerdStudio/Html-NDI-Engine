using CefSharp;
using CefSharp.Enums;
using CefSharp.Structs;
using NewTek;
using System.Runtime.InteropServices;

namespace HtmlNdiEngine.Engine;

public class CustomAudioHandler : IAudioHandler
{
    public static readonly Dictionary<ChannelLayout, int> ChannelLayoutToChannelCount = new()
    {
        { ChannelLayout.LayoutNone, 0 },
        { ChannelLayout.LayoutUnsupported, 0 },
        { ChannelLayout.LayoutMono, 1 },
        { ChannelLayout.LayoutStereo, 2 },
        { ChannelLayout.Layout2_1, 3 },
        { ChannelLayout.LayoutSurround, 4 },
        { ChannelLayout.Layout4_0, 4 },
        { ChannelLayout.Layout2_2, 4 },
        { ChannelLayout.LayoutQuad, 4 },
        { ChannelLayout.Layout5_0, 5 },
        { ChannelLayout.Layout5_1, 6 },
        { ChannelLayout.Layout5_0Back, 5 },
        { ChannelLayout.Layout5_1Back, 6 },
        { ChannelLayout.Layout7_0, 7 },
        { ChannelLayout.Layout7_1, 8 },
        { ChannelLayout.Layout7_1Wide, 8 },
        { ChannelLayout.LayoutStereoDownMix, 2 },
        { ChannelLayout.Layout2Point1, 3 },
        { ChannelLayout.Layout3_1, 4 },
        { ChannelLayout.Layout4_1, 5 },
        { ChannelLayout.Layout6_0, 6 },
        { ChannelLayout.Layout6_0Front, 6 },
        { ChannelLayout.Layout7_0Front, 7 },
        { ChannelLayout.Layout7_1Wide, 7 },
        { ChannelLayout.Layout7_1WideBack, 8 },
        { ChannelLayout.LayoutOctagonal, 8 },
        { ChannelLayout.LayoutStereoKeyboardAndMic, 2 },
        { ChannelLayout.Layout4_1QuadSize, 5 },
        { ChannelLayout.Layout5_1_4DownMix, 6 },
    };

    private readonly Func<nint> _senderPtr;
    private AudioParameters _audioParameters;
    private nint _audioBufferPtr;
    private int _audioBufferLengthInBytes;
    private int _channelCount;

    public CustomAudioHandler(Func<nint> senderPtr)
    {
        _senderPtr = senderPtr;
    }

    public void Dispose()
    {
        if (_audioBufferPtr != nint.Zero)
        {
            Marshal.FreeHGlobal(_audioBufferPtr);
            _audioBufferPtr = nint.Zero;
        }
    }

    public bool GetAudioParameters(IWebBrowser chromiumWebBrowser, IBrowser browser, ref AudioParameters parameters)
    {
        _audioParameters = parameters;

        if (_audioBufferPtr != nint.Zero)
        {
            Marshal.FreeHGlobal(_audioBufferPtr);
            _audioBufferPtr = nint.Zero;
            _audioBufferLengthInBytes = 0;
        }

        _channelCount = 0;

        if (!ChannelLayoutToChannelCount.TryGetValue(parameters.ChannelLayout, out var count))
        {
            return false;
        }

        _channelCount = count;
        _audioBufferLengthInBytes = parameters.SampleRate * _channelCount * sizeof(float);
        _audioBufferPtr = Marshal.AllocHGlobal(_audioBufferLengthInBytes);

        return true;
    }

    public void OnAudioStreamError(IWebBrowser chromiumWebBrowser, IBrowser browser, string errorMessage)
    {
    }

    public unsafe void OnAudioStreamPacket(IWebBrowser chromiumWebBrowser, IBrowser browser, nint data, int noOfFrames, long pts)
    {
        var sender = _senderPtr();
        if (_audioBufferPtr == nint.Zero || sender == nint.Zero)
        {
            return;
        }

        var dataPtr = (float**)data;

        for (var c = 0; c < _channelCount; c++)
        {
            Buffer.MemoryCopy(
                dataPtr[c],
                nint.Add(_audioBufferPtr, sizeof(float) * c * noOfFrames).ToPointer(),
                sizeof(float) * noOfFrames,
                sizeof(float) * noOfFrames);
        }

        var audioFrame = new NDIlib.audio_frame_v2_t
        {
            channel_stride_in_bytes = sizeof(float) * noOfFrames,
            p_data = _audioBufferPtr,
            no_channels = _channelCount,
            no_samples = noOfFrames,
            sample_rate = _audioParameters.SampleRate,
            timecode = pts,
        };

        NDIlib.send_send_audio_v2(sender, ref audioFrame);
    }

    public void OnAudioStreamStarted(IWebBrowser chromiumWebBrowser, IBrowser browser, AudioParameters parameters, int channels)
    {
        _audioParameters = parameters;
    }

    public void OnAudioStreamStopped(IWebBrowser chromiumWebBrowser, IBrowser browser)
    {
    }
}
