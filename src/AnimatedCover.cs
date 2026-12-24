using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;

namespace Reframed;

sealed class AnimatedCover
{
    const long LargestFrame = 2_000_000;
    readonly byte[] _file;
    readonly Image _image;
    readonly Bitmap _still;
    readonly DispatcherTimer _timer = new();
    SKData? _data;
    SKCodec? _codec;
    SKBitmap? _buffer;
    WriteableBitmap? _screen;
    byte[] _pixels = [];
    int _frame;

    public AnimatedCover(byte[] file, Image image, Bitmap still)
    {
        _file = file;
        _image = image;
        _still = still;
        _timer.Tick += (_, _) => Show((_frame + 1) % _codec!.FrameCount);
        image.DetachedFromVisualTree += (_, _) => Stop();
    }

    public static bool IsAnimated(byte[] file)
    {
        using var data = SKData.CreateCopy(file);
        using var codec = SKCodec.Create(data);
        return codec is not null && codec.FrameCount > 1
            && (long)codec.Info.Width * codec.Info.Height <= LargestFrame;
    }

    public void Play()
    {
        if (_timer.IsEnabled) return;
        _data = SKData.CreateCopy(_file);
        _codec = SKCodec.Create(_data);
        if (_codec is null) return;
        var info = new SKImageInfo(_codec.Info.Width, _codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        _buffer = new SKBitmap(info);
        _pixels = new byte[info.BytesSize];
        _screen = new WriteableBitmap(new PixelSize(info.Width, info.Height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        _frame = -1;
        if (!Show(0)) return;
        _image.Source = _screen;
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _image.Source = _still;
        _codec?.Dispose();
        _data?.Dispose();
        _buffer?.Dispose();
        _screen?.Dispose();
        _codec = null;
        _data = null;
        _buffer = null;
        _screen = null;
    }

    bool Show(int next)
    {
        var frames = _codec!.FrameInfo;
        var follows = _frame >= 0 && next == _frame + 1 && frames[next].RequiredFrame >= 0
            && frames[_frame].DisposalMethod != SKCodecAnimationDisposalMethod.RestorePrevious;
        var options = new SKCodecOptions(next, follows ? _frame : -1);
        var result = _codec.GetPixels(_buffer!.Info, _buffer.GetPixels(), options);
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            Stop();
            return false;
        }
        _frame = next;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(20, frames[next].Duration));

        Marshal.Copy(_buffer.GetPixels(), _pixels, 0, _pixels.Length);
        using (var locked = _screen!.Lock())
        {
            var row = _buffer.Info.RowBytes;
            for (var y = 0; y < _buffer.Height; y++)
                Marshal.Copy(_pixels, y * row, locked.Address + y * locked.RowBytes, row);
        }
        _image.InvalidateVisual();
        return true;
    }
}
