using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace VitanCut.WinUI.Controls;

internal sealed class SpringMeadow
{
    private const int W = 384, H = 224;
    private const string Asset = "Assets/season-grass.png";
    private sealed record Texture(int Width, int Height, byte[] Pixels);
    private static readonly Lazy<Task<Texture>> Source = new(DecodeAsync);
    private readonly Image ground = new() { Stretch = Stretch.Fill };
    private readonly Image patch = new() { Stretch = Stretch.Fill, Opacity = 0 };
    private readonly WriteableBitmap frame = new(W, H);
    private readonly byte[] pixels = new byte[W * H * 4];
    private readonly float[] mask = new float[W * H];
    private readonly Canvas scene = new();
    private double start = -10, centerX, centerY, direction, duration;
    internal Task Ready { get; }
    internal bool WindVisible => patch.Opacity > 0;
    internal bool SoftEdges => mask[0] == 0 && mask[W * H / 2 + W / 2] == 1 && mask.Any(a => a is > 0 and < 1);

    internal SpringMeadow(Canvas field)
    {
        field.Background = null;
        Ready = LoadGroundAsync();
        patch.Source = frame;
        scene.Children.Add(ground);
        scene.Children.Add(patch);
        field.Children.Add(scene);
    }

    private async Task LoadGroundAsync()
    {
        var texture = await Source.Value;
        var bitmap = new WriteableBitmap(texture.Width, texture.Height);
        using var buffer = bitmap.PixelBuffer.AsStream();
        buffer.Write(texture.Pixels);
        bitmap.Invalidate();
        ground.Source = bitmap;
    }

    private static async Task<Texture> DecodeAsync()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, Asset));
        using var stream = file.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new Texture((int)decoder.PixelWidth, (int)decoder.PixelHeight, data.DetachPixelData());
    }

    internal void SetTheme(bool dark) => scene.Opacity = dark ? .55 : .8;

    private void NewGust(double time)
    {
        start = time;
        var random = Random.Shared;
        duration = 3 + random.NextDouble() * 1.6;
        centerX = .3 + random.NextDouble() * .4;
        centerY = .25 + random.NextDouble() * .5;
        direction = random.Next(2) == 0 ? -1 : 1;
        var a = random.NextDouble() * Math.Tau;
        var b = random.NextDouble() * Math.Tau;
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            var u = 2.0 * x / (W - 1) - 1;
            var v = 2.0 * y / (H - 1) - 1;
            var angle = Math.Atan2(v, u);
            var radius = .78 + .11 * Math.Sin(3 * angle + a) + .07 * Math.Sin(5 * angle + b) + .035 * Math.Cos(9 * angle + a);
            var t = Math.Clamp((radius - Math.Sqrt(u * u + v * v)) / .38, 0, 1);
            mask[y * W + x] = (float)(t * t * (3 - 2 * t));
        }
    }

    internal void Draw(double time, double width, double height)
    {
        if (!Ready.IsCompletedSuccessfully)
        {
            ground.Width = width;
            ground.Height = height;
            ground.Stretch = Stretch.UniformToFill;
            return;
        }
        ground.Stretch = Stretch.Fill;
        var texture = Source.Value.Result;
        var scale = Math.Max(width / texture.Width, height / texture.Height);
        var cropX = (texture.Width * scale - width) / 2;
        var cropY = (texture.Height * scale - height) / 2;
        ground.Width = texture.Width * scale;
        ground.Height = texture.Height * scale;
        Canvas.SetLeft(ground, -cropX);
        Canvas.SetTop(ground, -cropY);
        if (time >= start + duration + .45) NewGust(time);
        var phase = Math.Clamp((time - start) / duration, 0, 1);
        var strength = phase == 1 ? 0 : Math.Sin(phase * Math.PI);
        patch.Opacity = strength;
        if (strength == 0) return;

        // Move the feathered window, not the underlying painting. Both layers share source coordinates.
        var left = (int)Math.Round((cropX + width * (centerX + direction * (phase - .5) * .32)) / scale) - W / 2;
        var top = (int)Math.Round((cropY + height * (centerY + .045 * Math.Sin(phase * Math.Tau))) / scale) - H / 2;
        Canvas.SetLeft(patch, left * scale - cropX);
        Canvas.SetTop(patch, top * scale - cropY);
        patch.Width = W * scale;
        patch.Height = H * scale;
        Paint(texture, left, top, phase, strength);
    }

    private void Paint(Texture texture, int left, int top, double phase, double strength)
    {
        // Stagger the wave across rows and columns so blades lean and recover in succession.
        Span<float> wave = stackalloc float[W];
        for (var x = 0; x < W; x++)
            wave[x] = (float)Math.Sin((left + x) * .045 - direction * phase * 25);
        for (var y = 0; y < H; y++)
        {
            var sway = Math.Sin((top + y) * .16 + phase * 15);
            for (var x = 0; x < W; x++)
            {
                var i = y * W + x;
                var alpha = mask[i];
                if (alpha == 0) { pixels[i * 4 + 3] = pixels[i * 4 + 2] = pixels[i * 4 + 1] = pixels[i * 4] = 0; continue; }
                var bend = strength * alpha * (direction * (7 + 7 * wave[x]) + 5 * sway);
                var sx = Math.Clamp(left + x - (int)Math.Round(bend), 0, texture.Width - 1);
                var sy = Math.Clamp(top + y + (int)Math.Round(bend * .28), 0, texture.Height - 1);
                var src = (sy * texture.Width + sx) * 4;
                var light = 1 + strength * alpha * (.14 + .12 * wave[x]);
                for (var channel = 0; channel < 3; channel++)
                    pixels[i * 4 + channel] = (byte)(alpha * Math.Min(255, texture.Pixels[src + channel] * light));
                pixels[i * 4 + 3] = (byte)(alpha * 255);
            }
        }
        using var stream = frame.PixelBuffer.AsStream();
        stream.Write(pixels);
        frame.Invalidate();
    }
}
