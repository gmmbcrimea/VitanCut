using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace VitanCut.WinUI.Controls;

internal sealed class SeasonalBackground : IDisposable
{
    internal const string SnowDismissalTag = "snow-dismissal";
    private readonly string season;
    private readonly Canvas background;
    private readonly Canvas overlay;
    private readonly Image? ground;
    internal SpringMeadow? Meadow { get; }
    private readonly Polyline? wire;
    private readonly List<Bulb> lights = [];
    private sealed record Bulb(Canvas Body, CompositeTransform Swing, Ellipse Glow);
    private readonly List<Particle> particles = [];
    private readonly Dictionary<(FrameworkElement Owner, bool Bottom), SnowCap> caps = [];
    private readonly List<Track> tracks = [];
    private readonly List<SnowCap> orderedCaps = [];
    private readonly HashSet<ScrollViewer> observedScrolls = [];
    private readonly HashSet<ScrollViewer> movingScrolls = [];
    private readonly List<(Ellipse Flake, double X, double Y, double Born, double Drift)> looseSnow = [];
    private Point? previousPointer;

    internal void ResetSnowBrush() => previousPointer = null;

    private void SnowViewportChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (sender is not ScrollViewer scroll) return;
        if (args.IsIntermediate)
        {
            if (!movingScrolls.Add(scroll)) return;
        }
        else movingScrolls.Remove(scroll);

        // The overlay does not move with native scrolling; invalidate these ledges immediately.
        ShedSnowFrom(scroll);
        if (!args.IsIntermediate) nextScan = 0;
    }

    internal void ShedSnowFrom(FrameworkElement owner)
    {
        foreach (var key in caps.Keys.Where(key => IsInside(key.Owner, owner)).ToArray())
        {
            var cap = caps[key];
            var stride = Math.Max(1, cap.Height.Length / 8);
            for (var i = 0; i < cap.Height.Length && looseSnow.Count < 48; i += stride)
                if (cap.Height[i] > .2)
                    ShedFlake(cap.Bounds.Left + cap.Bounds.Width * i / (cap.Height.Length - 1), cap.Bounds.Top - cap.Height[i], 0);
            RemoveCap(key);
        }
    }

    private static bool IsInside(DependencyObject element, DependencyObject ancestor)
    {
        for (DependencyObject? node = element; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, ancestor)) return true;
        return false;
    }

    private void RemoveCap((FrameworkElement Owner, bool Bottom) key)
    {
        if (!caps.Remove(key, out var cap)) return;
        overlay.Children.Remove(cap.Shape);
        orderedCaps.Remove(cap);
    }

    internal void RemoveHiddenSnow()
    {
        static bool Hidden(DependencyObject owner)
        {
            for (DependencyObject? node = owner; node is not null; node = VisualTreeHelper.GetParent(node))
                if (node is UIElement { Visibility: Visibility.Collapsed }) return true;
            return false;
        }

        foreach (var key in caps.Keys.Where(key => !key.Owner.IsLoaded || Hidden(key.Owner)).ToArray())
        {
            RemoveCap(key);
        }
    }

    internal void BrushSnow(Point point)
    {
        if (season != "winter") return;
        var from = previousPointer ?? point;
        previousPointer = point;
        var dx = point.X - from.X;
        var dy = point.Y - from.Y;
        if (dx * dx + dy * dy < 1) return;
        const double radius = 12;
        foreach (var cap in orderedCaps)
        {
            var rect = cap.Bounds;
            if (!cap.HasSnow || rect.Top < Math.Min(from.Y, point.Y) - radius ||
                rect.Top > Math.Max(from.Y, point.Y) + radius) continue;
            for (var i = 0; i < cap.Height.Length; i++)
            {
                if (cap.Height[i] <= .1) continue;
                var x = rect.Left + rect.Width * i / (cap.Height.Length - 1);
                var y = rect.Top - cap.Height[i];
                var t = Math.Clamp(((x - from.X) * dx + (y - from.Y) * dy) / (dx * dx + dy * dy), 0, 1);
                var sx = x - from.X - dx * t;
                var sy = y - from.Y - dy * t;
                if (sx * sx + sy * sy > radius * radius) continue;
                cap.Height[i] = cap.Target[i] = 0;
                cap.Dirty = true;
                ShedFlake(x, y, dx);
            }
        }
    }

    private void ShedFlake(double x, double y, double dx)
    {
        if (looseSnow.Count >= 48) return;
        var size = 2 + random.NextDouble() * 2;
        var flake = new Ellipse { Width = size, Height = size, Fill = new SolidColorBrush(Microsoft.UI.Colors.White) };
        Canvas.SetLeft(flake, x);
        Canvas.SetTop(flake, y);
        looseSnow.Add((flake, x, y, lastTime, Math.Clamp(dx * 3, -95, 95) + random.Next(-24, 25)));
        overlay.Children.Add(flake);
    }

    private void DrawLooseSnow(double time)
    {
        for (var i = looseSnow.Count - 1; i >= 0; i--)
        {
            var (flake, x, y, born, drift) = looseSnow[i];
            var age = time - born;
            if (age >= .65)
            {
                overlay.Children.Remove(flake);
                looseSnow.RemoveAt(i);
                continue;
            }
            Canvas.SetLeft(flake, x + drift * age);
            Canvas.SetTop(flake, y + age * (24 + 165 * age));
            flake.Opacity = Math.Min(1, (1 - age / .65) * 2);
        }
    }
    private readonly Random random = new(361);
    private readonly RectangleGeometry clip = new();
    private double lastTime, nextScan;
    private readonly Walker[] walkers = [new(0, .63), new(3, .58), new(7, .69)];
    private sealed class Walker(double start, double pace)
    {
        internal double Next = start, X, Y, Angle, Phase;
        internal readonly double Pace = pace;
        internal int Step;
    }
    private bool dark;
    private sealed class Particle(Shape shape, double x, double y, double speed)
    {
        internal Shape Shape = shape;
        internal double X = x, Y = y, Speed = speed;
    }
    private sealed class SnowCap(Polygon shape, int bins)
    {
        internal Polygon Shape = shape;
        internal Rect Bounds;
        internal double[] Height = new double[bins];
        internal double[] Target = new double[bins];
        internal bool HasSnow, Dirty;
        internal readonly double[] Limit = Enumerable.Range(0, bins).Select(_ => 2 + Random.Shared.NextDouble() * 3).ToArray();
    }
    private readonly Stack<Microsoft.UI.Xaml.Shapes.Path> spareBoots = [];
    private sealed record Track(Microsoft.UI.Xaml.Shapes.Path Shape, double X, double Y, double Born, Walker Owner);
    internal int SnowyEdges => caps.Count(pair => pair.Key.Owner is Border && pair.Value.HasSnow);
    internal int SnowyButtons => caps.Count(pair => pair.Key.Owner is Button && pair.Value.HasSnow);
    internal int LongestTrail => walkers.Max(walker => tracks.Count(track => track.Owner == walker));
    internal bool HasSurface(FrameworkElement owner) => caps.ContainsKey((owner, false));

    internal SeasonalBackground(string season, Canvas background, Canvas overlay, bool dark)
    {
        this.season = season; this.background = background; this.overlay = overlay;
        overlay.Clip = clip;
        if (season == "spring")
        {
            Meadow = new SpringMeadow(background);
            SetTheme(dark);
            return;
        }
        if (season == "winter")
        {
            ground = new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/season-snow.png")), Stretch = Stretch.UniformToFill };
            background.Children.Add(ground);
            wire = new Polyline { Stroke = new SolidColorBrush(Color.FromArgb(180, 51, 72, 81)), StrokeThickness = 1.5 };
            background.Children.Add(wire);
            Color[] colors = [Color.FromArgb(255, 255, 51, 65), Color.FromArgb(255, 255, 166, 12),
                Color.FromArgb(255, 0, 194, 113), Color.FromArgb(255, 26, 132, 255), Color.FromArgb(255, 185, 74, 246)];
            for (var i = 0; i < 20; i++)
            {
                var bulb = CreateBulb(colors[i % colors.Length]);
                lights.Add(bulb);
                background.Children.Add(bulb.Body);
            }
        }
        for (var i = 0; i < (season == "winter" ? 360 : 36); i++)
        {
            Shape shape = season == "autumn"
                ? new Polygon { Points = new PointCollection { new(0, 7), new(5, 0), new(11, 5), new(7, 12) } }
                : new Ellipse { Width = 3, Height = 3 };
            if (season == "winter") shape.Width = shape.Height = 2 + random.NextDouble() * 3.5;
            shape.RenderTransformOrigin = new Point(.5, .5);
            shape.RenderTransform = new RotateTransform { Angle = random.Next(360) };
            particles.Add(new Particle(shape, random.NextDouble(), random.NextDouble(), season == "winter" ? 44 + random.NextDouble() * 75 : 12 + random.NextDouble() * 20));
            background.Children.Add(shape);
        }
        SetTheme(dark);
    }

    private static Bulb CreateBulb(Color color)
    {
        // The socket hangs from the local origin; glass and light swing together.
        var swing = new CompositeTransform();
        var body = new Canvas { RenderTransform = swing };
        void Place(FrameworkElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            body.Children.Add(element);
        }
        Color Tint(byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
        var glow = new Ellipse
        {
            Width = 54, Height = 54,
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new() { Offset = 0, Color = color },
                    new() { Offset = .24, Color = Tint(160) },
                    new() { Offset = .52, Color = Tint(40) },
                    new() { Offset = .77, Color = Tint(8) },
                    new() { Offset = .96, Color = Tint(0) }
                }
            }
        };
        Place(glow, -27, -15);
        var socket = new SolidColorBrush(Color.FromArgb(255, 38, 63, 65));
        Place(new Rectangle { Width = 2, Height = 4, Fill = socket }, -1, -1);
        Place(new Rectangle { Width = 7, Height = 5, RadiusX = 1, RadiusY = 1, Fill = socket }, -3.5, 2);
        Place(new Rectangle { Width = 8, Height = 1.4, Fill = new SolidColorBrush(Color.FromArgb(255, 102, 122, 116)) }, -4, 5);
        var glass = new PathFigure { StartPoint = new Point(2.5, 0), IsClosed = true, IsFilled = true };
        glass.Segments.Add(new BezierSegment { Point1 = new(2, 3), Point2 = new(-1, 4), Point3 = new(.5, 9) });
        glass.Segments.Add(new BezierSegment { Point1 = new(2, 14), Point2 = new(9, 14), Point3 = new(10.5, 9) });
        glass.Segments.Add(new BezierSegment { Point1 = new(12, 4), Point2 = new(9, 3), Point3 = new(8.5, 0) });
        Place(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = new PathGeometry { Figures = { glass } },
            Fill = new RadialGradientBrush
            {
                Center = new Point(.5, .61), GradientOrigin = new Point(.5, .61),
                GradientStops =
                {
                    new() { Offset = 0, Color = Microsoft.UI.Colors.White },
                    new() { Offset = .32, Color = Color.FromArgb(255, (byte)((color.R + 510) / 3), (byte)((color.G + 510) / 3), (byte)((color.B + 510) / 3)) },
                    new() { Offset = .85, Color = color },
                    new() { Offset = 1, Color = Color.FromArgb(255, (byte)(color.R * .82), (byte)(color.G * .82), (byte)(color.B * .82)) }
                }
            }
        }, -5.5, 6.5);
        Place(new Ellipse { Width = 1.7, Height = 3.2, Fill = new SolidColorBrush(Microsoft.UI.Colors.White),
            RenderTransform = new RotateTransform { Angle = 24 }, Opacity = .86 }, -2.5, 10);
        return new Bulb(body, swing, glow);
    }

    private void DrawGarland(double time, double width)
    {
        var span = Math.Max(0, width - 390);
        var count = Math.Min(lights.Count, (int)(span / 46));
        var loops = Math.Max(1, count / 6);
        Point WirePoint(double x)
        {
            var sag = Math.Abs(Math.Sin(x * Math.PI * loops));
            var wind = time * 1.65 - x * 5;
            return new Point(230 + span * x + 12 * sag * Math.Sin(wind),
                -2 + sag * (19 + 6 * Math.Sin(wind * 1.4)));
        }
        var points = new PointCollection();
        for (var i = 0; i <= loops * 32; i++) points.Add(WirePoint(i / (loops * 32.0)));
        wire!.Points = points;
        for (var i = 0; i < lights.Count; i++)
        {
            var bulb = lights[i];
            bulb.Body.Visibility = i < count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= count) continue;
            var x = (i + .5) / count;
            var anchor = WirePoint(x);
            bulb.Swing.TranslateX = anchor.X;
            bulb.Swing.TranslateY = anchor.Y;
            bulb.Swing.Rotation = 22 * Math.Sin(time * 1.65 - x * 5 - .55) + 6 * Math.Sin(time * 2.3 + i);
            bulb.Glow.Opacity = .8 + .2 * Math.Sin(time * 2.1 + i * 1.7);
        }
    }

    internal void SetTheme(bool value)
    {
        dark = value;
        if (Meadow != null) { Meadow.SetTheme(value); return; }
        if (ground is not null) ground.Opacity = dark ? .26 : .49;
        background.Background = ground is not null && !dark
            ? new SolidColorBrush(Color.FromArgb(235, 87, 112, 137)) : null;
        var color = season switch { "summer" => Color.FromArgb(190, 250, 226, 130),
            "autumn" => Color.FromArgb(190, 226, 145, 62), _ => Color.FromArgb(220, 244, 250, 255) };
        foreach (var particle in particles) particle.Shape.Fill = new SolidColorBrush(color);
    }

    private readonly Dictionary<int, Canvas> bursts = [];
    internal int ActiveBursts => bursts.Count;
    private static readonly (double Start, double X, double Y, Color Color)[] Show =
    [
        (0, .35, .39, Color.FromArgb(255, 255, 162, 22)),
        (.72, .74, .44, Color.FromArgb(255, 245, 50, 105)),
        (1.45, .55, .28, Color.FromArgb(255, 31, 160, 255)),
        (2.24, .24, .52, Color.FromArgb(255, 21, 204, 139)),
        (3.08, .81, .32, Color.FromArgb(255, 158, 77, 255)),
        (3.5, .47, .45, Color.FromArgb(255, 255, 153, 16))
    ];

    private static Canvas CreateBurst(Color color)
    {
        var burst = new Canvas { RenderTransform = new ScaleTransform() };
        for (var i = 0; i < 48; i++)
        {
            var angle = i * Math.Tau / 48;
            var radius = (i % 2 == 0 ? 120 : 83) + 13 * Math.Sin(i * 5.3);
            var length = 22 + 7 * Math.Cos(i * 3.8);
            var spark = new Rectangle
            {
                Width = length, Height = 3.5, RadiusX = 1.75, RadiusY = 1.75,
                RenderTransform = new RotateTransform { Angle = angle * 180 / Math.PI },
                Fill = new LinearGradientBrush
                {
                    EndPoint = new Point(1, 0),
                    GradientStops =
                    {
                        new GradientStop { Offset = 0, Color = Color.FromArgb(0, color.R, color.G, color.B) },
                        new GradientStop { Offset = .58, Color = color },
                        new GradientStop { Offset = .9, Color = Microsoft.UI.Colors.White }
                    }
                }
            };
            Canvas.SetLeft(spark, (radius - length) * Math.Cos(angle));
            Canvas.SetTop(spark, (radius - length) * Math.Sin(angle));
            burst.Children.Add(spark);
        }
        return burst;
    }

    private void DrawFireworks(TimeSpan? localTime, double width, double height)
    {
        // Use the wall clock, not the user-adjustable animation speed.
        var seconds = localTime?.TotalSeconds % 3600 ?? double.PositiveInfinity;
        if (seconds >= 5 && bursts.Count == 0) return;
        for (var i = 0; i < Show.Length; i++)
        {
            var cue = Show[i];
            var progress = (seconds - cue.Start) / 1.5;
            if (progress < 0 || progress >= 1)
            {
                if (bursts.Remove(i, out var expired)) background.Children.Remove(expired);
                continue;
            }
            if (!bursts.TryGetValue(i, out var burst))
            {
                burst = CreateBurst(cue.Color);
                bursts.Add(i, burst);
                background.Children.Add(burst);
            }
            var scale = (1 - Math.Pow(1 - progress, 3)) * Math.Min(1.35, Math.Min(width, height) / 610);
            var transform = (ScaleTransform)burst.RenderTransform;
            transform.ScaleX = transform.ScaleY = scale;
            Canvas.SetLeft(burst, width * cue.X);
            Canvas.SetTop(burst, height * cue.Y + 54 * progress * progress);
            burst.Opacity = Math.Min(1, (1 - progress) * 2);
        }
    }

    internal void Draw(double time, double width, double height, TimeSpan? localTime)
    {
        if (Meadow != null) { Meadow.Draw(time, width, height); return; }
        var dt = Math.Clamp(time - lastTime, 0, .15); lastTime = time;
        clip.Rect = new Rect(0, 0, width, height);
        if (ground is not null) { ground.Width = width; ground.Height = height; }
        if (wire is not null)
        {
            DrawGarland(time, width);
            DrawLooseSnow(time);
            DrawFireworks(localTime, width, height);
            if (time >= nextScan) { ScanSurfaces(width, height); nextScan = time + .2; }
            DrawTracks(time, width, height);
        }
        foreach (var particle in particles)
        {
            var x = particle.X * width + 7 * Math.Sin(time * .5 + particle.X * 20);
            var oldY = particle.Y * height;
            var y = oldY + dt * particle.Speed;
            if (season == "winter")
            {
                foreach (var cap in orderedCaps)
                {
                    var rect = cap.Bounds;
                    if (rect.Top > y) break;
                    if (oldY >= rect.Top || x < rect.Left || x > rect.Right) continue;
                    var bin = (x - rect.Left) / rect.Width * (cap.Height.Length - 1);
                    for (var j = Math.Max(0, (int)bin - 3); j <= Math.Min(cap.Height.Length - 1, (int)bin + 3); j++)
                        cap.Target[j] = Math.Min(cap.Limit[j], cap.Target[j] + .85 * Math.Exp(-Math.Pow((j - bin) / 1.6, 2)));
                    cap.HasSnow = true;
                    // Flakes at different depths can pass the foreground ledges.
                    if (random.NextDouble() < .08) { y = -8; break; }
                }
            }
            if (y > height + 12) { y = -12; particle.X = random.NextDouble(); }
            particle.Y = y / height;
            Canvas.SetLeft(particle.Shape, x); Canvas.SetTop(particle.Shape, y);
        }
        var settle = 1 - Math.Exp(-dt * 8);
        foreach (var cap in orderedCaps)
        {
            if (cap.HasSnow && dt > 0)
                for (var i = 0; i < cap.Height.Length; i++)
                {
                    var remaining = cap.Target[i] - cap.Height[i];
                    if (remaining <= 0) continue;
                    cap.Height[i] = remaining < .015 ? cap.Target[i] : cap.Height[i] + remaining * settle;
                    cap.Dirty = true;
                }
            if (!cap.Dirty) continue;
            cap.Dirty = false;
            var rect = cap.Bounds;
            // Blend adjacent deposits and taper the mound into the ledge at both ends.
            var points = new PointCollection();
            var last = cap.Height.Length - 1;
            var taper = Math.Min(26, rect.Width * .34);
            for (var i = 0; i <= last; i++)
            {
                var x = rect.Width * i / last;
                var t = Math.Min(1, Math.Min(x, rect.Width - x) / taper);
                var h = (cap.Height[Math.Max(0, i - 1)] + 2 * cap.Height[i] + cap.Height[Math.Min(last, i + 1)]) / 4;
                points.Add(new Point(x, 5 - h * t * t * (3 - 2 * t)));
            }
            Canvas.SetLeft(cap.Shape, rect.Left);
            Canvas.SetTop(cap.Shape, rect.Top - 5);
            cap.Shape.Points = points;
        }
    }

    private void ScanSurfaces(double width, double height)
    {
        if (VisualTreeHelper.GetParent(background) is not FrameworkElement root) return;
        var visible = new HashSet<(FrameworkElement, bool)>();
        var visibleScrolls = new HashSet<ScrollViewer>();
        Rect Bounds(FrameworkElement element) => element.TransformToVisual(root)
            .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        void Add(FrameworkElement owner, Rect rect, Rect viewport, bool bottom)
        {
            var top = bottom ? rect.Bottom : rect.Top;
            var left = Math.Max(rect.Left + 5, viewport.Left);
            var right = Math.Min(rect.Right - 5, viewport.Right);
            if (top < viewport.Top || top > viewport.Bottom || right - left < 8) return;
            var key = (owner, bottom);
            visible.Add(key);
            if (!caps.TryGetValue(key, out var cap))
            {
                var shape = new Polygon
                {
                    Fill = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                        GradientStops =
                        {
                            new GradientStop { Offset = 0, Color = Color.FromArgb(250, 255, 255, 255) },
                            new GradientStop { Offset = .7, Color = Color.FromArgb(244, 230, 243, 254) },
                            new GradientStop { Offset = 1, Color = Color.FromArgb(190, 155, 181, 207) }
                        }
                    }
                };
                cap = new SnowCap(shape, Math.Clamp((int)(rect.Width / 7), 8, 320));
                caps.Add(key, cap);
                overlay.Children.Add(shape);
            }
            var line = new Rect(left, top, right - left, 0);
            if (!cap.Bounds.Equals(line)) cap.Dirty = cap.HasSnow;
            cap.Bounds = line;
        }
        void Visit(DependencyObject node, Rect viewport)
        {
            if (node == background || node == overlay || node is FrameworkElement { Tag: SnowDismissalTag } ||
                node is UIElement { Visibility: Visibility.Collapsed } or UIElement { Opacity: <= .01 }) return;
            if (node is FrameworkElement element)
            {
                if (!element.IsLoaded || element.ActualHeight <= 0 || element.ActualWidth <= 0) return;
                if (element is ScrollViewer scroll)
                {
                    visibleScrolls.Add(scroll);
                    if (observedScrolls.Add(scroll)) scroll.ViewChanged += SnowViewportChanged;
                    if (movingScrolls.Contains(scroll)) return;
                }
                if (element.Clip is RectangleGeometry geometry)
                    viewport.Intersect(element.TransformToVisual(root).TransformBounds(geometry.Rect));
                if (element is ScrollViewer or ScrollContentPresenter) viewport.Intersect(Bounds(element));
                if (viewport.IsEmpty) return;
                if (element is Button button)
                {
                    if (button.Background is SolidColorBrush { Color.A: 0 } || button.ActualWidth < 20 || button.ActualHeight < 14 || button.Tag as string == "splitter") return;
                    var rect = Bounds(button);
                    var area = rect;
                    area.Intersect(viewport);
                    if (area.IsEmpty || area.Height < 3 || area.Width < 8) return;
                    var point = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
                    var hit = VisualTreeHelper.FindElementsInHostCoordinates(point, root).FirstOrDefault();
                    while (hit != null && hit != button) hit = VisualTreeHelper.GetParent(hit) as UIElement;
                    if (hit == button) Add(button, rect, viewport, false);
                    return;
                }
                if (element is Border border && border.ActualWidth >= 40 && border.Background is not SolidColorBrush { Color.A: 0 } &&
                    (border.Style != null || border.BorderThickness.Top > 0 || border.BorderThickness.Bottom > 0 || border.Name == "WindowCardsSurface" && border.Background != null)
                    && border.Tag as string != "catalog-drop-surface")
                {
                    var rect = Bounds(border);
                    Add(border, rect, viewport, false);
                    if (rect.Height > 6) Add(border, rect, viewport, true);
                }
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i), viewport);
        }
        Visit(root, new Rect(0, 0, width, height));
        foreach (var scroll in observedScrolls.Where(scroll => !visibleScrolls.Contains(scroll)).ToArray())
        {
            scroll.ViewChanged -= SnowViewportChanged;
            observedScrolls.Remove(scroll);
            movingScrolls.Remove(scroll);
        }
        foreach (var key in caps.Keys.Where(key => !visible.Contains(key)).ToArray())
        { overlay.Children.Remove(caps[key].Shape); caps.Remove(key); }
        orderedCaps.Clear();
        orderedCaps.AddRange(caps.Values.OrderBy(cap => cap.Bounds.Top));
    }

    private void DrawTracks(double time, double width, double height)
    {
        for (var i = tracks.Count - 1; i >= 0; i--)
        {
            var track = tracks[i];
            var age = time - track.Born;
            var steps = age / track.Owner.Pace;
            if (steps >= 10 - 1e-8) { background.Children.Remove(track.Shape); spareBoots.Push(track.Shape); tracks.RemoveAt(i); continue; }
            track.Shape.Opacity = (dark ? .62 : .52) * Math.Clamp(age / .25, 0, 1) * Math.Clamp(10 - steps, 0, 1);
            Canvas.SetLeft(track.Shape, track.X * width - 10); Canvas.SetTop(track.Shape, track.Y * height - 20);
        }
        foreach (var walker in walkers)
        {
            if (time < walker.Next) continue;
            if (walker.Step == 0)
            {
                var side = random.Next(4);
                walker.X = side == 0 ? -.01 : side == 1 ? 1.01 : .15 + random.NextDouble() * .7;
                walker.Y = side == 2 ? -.01 : side == 3 ? 1.01 : .15 + random.NextDouble() * .7;
                walker.Angle = Math.Atan2((.5 - walker.Y) * height, (.5 - walker.X) * width);
                walker.Phase = random.NextDouble() * Math.Tau;
            }
            walker.Next = time + walker.Pace;
            var angle = walker.Angle + .62 * Math.Sin(walker.Phase + walker.Step * .24);
            walker.X += Math.Cos(angle) * 39 / width;
            walker.Y += Math.Sin(angle) * 39 / height;
            if (walker.X * width < -32 || walker.X * width > width + 32 || walker.Y * height < -32 || walker.Y * height > height + 32)
            {
                walker.Next += 2 + random.NextDouble() * 5;
                walker.Step = 0;
                continue;
            }
            var sideSign = walker.Step++ % 2 == 0 ? 1 : -1;
            var boot = spareBoots.TryPop(out var spare) ? spare : new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = CreateTread(), Fill = new SolidColorBrush(Color.FromArgb(255, 108, 139, 166)),
                Width = 20, Height = 40, RenderTransformOrigin = new Point(.5, .5)
            };
            boot.Opacity = 0;
            boot.RenderTransform = new CompositeTransform { ScaleX = sideSign, Rotation = angle * 180 / Math.PI + 90 + sideSign * 6 };
            tracks.Add(new Track(boot, walker.X - Math.Sin(angle) * sideSign * 11 / width, walker.Y + Math.Cos(angle) * sideSign * 11 / height, time, walker));
            background.Children.Insert(1, boot);
        }
    }

    // Shared sole with chevron lugs, separated heel and side grips.
    private static PathGeometry CreateTread()
    {
        var tread = new PathGeometry();
        void Lug(params Point[] points)
        {
            var figure = new PathFigure { StartPoint = points[0], IsClosed = true, IsFilled = true };
            foreach (var point in points.Skip(1)) figure.Segments.Add(new LineSegment { Point = point });
            tread.Figures.Add(figure);
        }
        Lug(new(3, 5), new(6, 1), new(13, 0), new(17, 4), new(10, 7));
        for (var y = 6; y <= 21; y += 5)
        {
            Lug(new(1, y), new(4, y+1), new(4, y+4), new(0, y+3));
            Lug(new(5, y+1), new(10, y+3), new(15, y+1), new(15, y+4), new(10, y+6), new(5, y+4));
            Lug(new(16, y+1), new(19, y), new(19, y+3), new(16, y+4));
        }
        Lug(new(2, 29), new(16, 29), new(17, 33), new(11, 33), new(9, 31), new(7, 33), new(2, 33));
        Lug(new(2, 35), new(17, 35), new(14, 39), new(6, 40));
        return tread;
    }

    public void Dispose()
    {
        foreach (var scroll in observedScrolls) scroll.ViewChanged -= SnowViewportChanged;
        observedScrolls.Clear();
        movingScrolls.Clear();
        overlay.Children.Clear(); looseSnow.Clear(); bursts.Clear(); caps.Clear(); orderedCaps.Clear(); tracks.Clear(); spareBoots.Clear(); particles.Clear();
    }
}
