using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;

namespace EnsembleRoot.Ui.Controls;

/// <summary>The Lua logo, without the white behind it, whose moon orbits once before it rests.</summary>
public sealed class LuaLogo : Image
{
	private const string ResourceName = "EnsembleRoot.Ui.LuaLogo.gif";

	// The animation names no delay, for which browsers use this one
	private static readonly TimeSpan FrameDelay = TimeSpan.FromMilliseconds(100);

	// In pixels: smaller leaves a white rim around the logo, and larger only takes longer to clear
	private static readonly PixelSize FrameSize = new(128, 128);
	private static readonly Vector Dpi = new(96, 96);

	private readonly Task<Bitmap[]> _frames = Task.Run(DecodeFrames);
	private readonly DispatcherTimer _timer = new() { Interval = FrameDelay };

	private int _nextFrame;

	public LuaLogo()
	{
		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
		_timer.Tick += OnTimerTick;
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		_timer.Start();
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		_timer.Stop();
	}

	private void OnTimerTick(object? sender, EventArgs e)
	{
		if (!_frames.IsCompleted)
			return;

		var frames = _frames.Result;

		if (_nextFrame < frames.Length)
			Source = frames[_nextFrame++];
		else
			_timer.Stop();
	}

	private static Bitmap[] DecodeFrames()
	{
		using var stream =
			typeof(LuaLogo).Assembly.GetManifestResourceStream(ResourceName) ??
			throw new InvalidOperationException($"Embedded resource {ResourceName} not found.");

		using var codec = SKCodec.Create(stream);
		var info = codec.Info.WithColorType(SKColorType.Rgba8888).WithAlphaType(SKAlphaType.Premul);
		using var frame = new SKBitmap(info);

		var frames = new Bitmap[codec.FrameCount];

		for (var i = 0; i < frames.Length; i++)
		{
			codec.GetPixels(info, frame.GetPixels(), new SKCodecOptions(i));

			using var scaled = frame.Resize(
				info.WithSize(FrameSize.Width, FrameSize.Height),
				new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

			ClearBackground(scaled);

			frames[i] = new Bitmap(
				PixelFormat.Rgba8888, AlphaFormat.Premul, scaled.GetPixels(), FrameSize, Dpi, scaled.RowBytes);
		}

		return frames;
	}

	// Only the white reachable from the corner, as the logo itself has white in it
	private static void ClearBackground(SKBitmap frame)
	{
		var pixels = MemoryMarshal.Cast<byte, uint>(frame.GetPixelSpan());
		var pending = new Stack<int>([0]);

		while (pending.TryPop(out var i))
		{
			if ((uint)i >= pixels.Length || pixels[i] is not uint.MaxValue)
				continue;

			pixels[i] = 0;

			pending.Push(i - 1);
			pending.Push(i + 1);
			pending.Push(i - frame.Width);
			pending.Push(i + frame.Width);
		}
	}
}
