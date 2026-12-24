using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace VitanCut.WinUI.Controls;

internal sealed partial class SeasonalBackground
{
    private SnowCap? floor;
    internal enum Scene { Plow, Sled, Wind, Tree, Dog, Chase }
    private double nextPlow = 300, nextWind = 600;
    private Scene NextScene(double time)
    {
        if (time >= nextPlow) { nextPlow += 300; return Scene.Plow; }
        if (time >= nextWind) { nextWind += 600; return Scene.Wind; }
        nextStart = time + SceneInterval;
        int roll = Random.Shared.Next(10);
        if (roll < 3) return Scene.Dog;
        if (roll < 5) return Scene.Chase;
        return Random.Shared.Next(3) == 0 ? Scene.Tree : Scene.Sled;
    }

    private readonly List<Line> paws = [];
    private readonly HashSet<FirStop> marked = [];
    private Line? tail, stream;
    private double? dogStop;

    private const double DogScale = .85;
    private void BuildDog(Canvas dog)
    {
        var pose = (CompositeTransform)dog.RenderTransform;
        pose.ScaleX = direction * DogScale;
        pose.ScaleY = DogScale;
        const int fur = 0xc47632;
        for (int i = 0; i < 4; i++)
        {
            double hip = i < 2 ? -9 : 7;
            paws.Add(Stroke(dog, i % 2 == 0 ? 0x713918 : fur, hip, -9, hip, -2, 3));
        }
        tail = Stroke(dog, fur, -12, -13, -20, -20, 3);
        Box(dog, fur, -14, -17, 26, 11, 5);
        Box(dog, 0xffe6bd, 4, -15, 7, 9, 3);
        Box(dog, 0xdd3933, 5, -17, 7, 3);
        Box(dog, fur, 6, -25, 12, 10, 4);
        Box(dog, 0x653519, 5, -25, 5, 9, 2);
        Box(dog, 0xffe6bd, 13, -20, 9, 5, 2);
        Box(dog, 0x221912, 19, -21, 4, 3);
        Box(dog, 0x221912, 13, -23, 2, 2);
        stream = Stroke(dog, 0xffdf71, -8, -8, -14, -2, 1);
        stream.Opacity = 0;
    }

    private void DrawDog(double time, double width)
    {
        const double duration = 2.4;
        if (dogStop is double stop && time - stop >= duration)
        {
            started += duration;
            dogStop = null;
        }
        double travel = ((dogStop ?? time) - started) * 70;
        double x = direction > 0 ? travel - 40 : width + 40 - travel;
        if (travel > width + 70) { EndScene(); return; }
        if (dogStop == null)
            foreach (var fir in planted)
            {
                double past = (x - Canvas.GetLeft(fir.Fir)) * direction;
                if (fir.Fallen || past < 12 * DogScale || past > 24 * DogScale || !marked.Add(fir)) continue;
                dogStop = time;
                stream!.X2 = -past / DogScale;
                stream.Y2 = (Surface(Canvas.GetLeft(fir.Fir)) - Surface(x)) / DogScale - 2;
                break;
            }
        double t = time - (dogStop ?? time);
        double lift = Ease(t, .12, .5) - Ease(t, 1.94, 2.32);
        double run = dogStop == null ? 1 : 0;
        double phase = travel * .31;
        Canvas.SetLeft(actor!, x);
        Canvas.SetTop(actor!, Surface(x) - run * Math.Abs(Math.Sin(phase)));
        tail!.X2 = -21 + 3 * Math.Sin(time * 16);
        tail.Y2 = -19 - 5 * Math.Sin(time * 16);
        for (int i = 0; i < paws.Count; i++)
        {
            var paw = paws[i];
            double stride = run * (i is 0 or 3 ? 1 : -1);
            paw.X2 = paw.X1 + stride * 5 * Math.Sin(phase) - (i == 1 ? 7 * lift : 0);
            paw.Y2 = -1.5 - Math.Max(0, stride * 4 * Math.Cos(phase)) - (i == 1 ? 10 * lift : 0);
        }
        stream!.Opacity = .8 * (Ease(t, .52, .66) - Ease(t, 1.78, 1.92));
    }
    private Canvas? tree;
    private bool plantTree;
    private double ResumeAt => current != Scene.Tree ? 2.48 : plantTree ? 4.85 : 3.85;
    private sealed record FirStop(Canvas Fir, double Fraction)
    {
        internal bool Lit { get; set; }
        internal Canvas? Lights;
        internal int FallDirection;
        internal double FallStart;
        internal bool Fallen => FallDirection != 0;
    }
    private readonly List<FirStop> planted = [];
    private FirStop? visiting;
    private double visitStart, stoppedAge;
    private Canvas? child;
    private Line? childFoot, otherFoot, childArm;
    private const double VisitDuration = 3.8;
    private double winterTime;
    private FirStop? repairing;
    private const double RepairDuration = 2.15;

    private void PackSnow(double x)
    {
        var cap = floor!;
        double bin = x / cap.Bounds.Width * (cap.Height.Length - 1);
        for (int i = Math.Max(0, (int)bin - 2); i <= Math.Min(cap.Height.Length - 1, (int)bin + 2); i++)
            cap.Target[i] = Math.Max(cap.Target[i], 6 * Math.Exp(-Math.Pow(i - bin, 2) / 2));
        cap.HasSnow = true;
    }

    private void DislodgeFir(double x, double radius, double dx)
    {
        foreach (var stop in planted)
        {
            if (stop.Fallen || Math.Abs(Canvas.GetLeft(stop.Fir) - x) > radius) continue;
            stop.FallDirection = dx < 0 ? -1 : 1;
            stop.FallStart = winterTime;
            stop.Lit = false;
            if (stop.Lights != null) stop.Lights.Visibility = Visibility.Collapsed;
        }
    }

    private (double BaseY, double Slope) TreeSupport(double x)
    {
        // Sample the rendered contour across the trunk, including fractional bins.
        const double radius = 3;
        double slope = Math.Atan2(Surface(x + radius) - Surface(x - radius), 2 * radius);
        double top = Surface(x);
        double depth = Math.Min(2.5, (floor!.Bounds.Top - top) * .6);
        return (top + depth, slope * 180 / Math.PI);
    }

    private void AnimateTrees(double time)
    {
        winterTime = time;
        foreach (var stop in planted)
        {
            double x = Canvas.GetLeft(stop.Fir);
            var (baseY, slope) = TreeSupport(x);
            double age = time - stop.FallStart;
            double tilt = Math.Pow(Math.Clamp(age / .56, 0, 1), 2)
                - .08 * (Ease(age, .56, .66) - Ease(age, .66, .8));
            if (!stop.Fallen) tilt = 0;
            if (stop == repairing) tilt *= 1 - Ease(time - visitStart, .58, 1.64);
            var pose = (CompositeTransform)stop.Fir.RenderTransform;
            pose.Rotation = pose.ScaleX * 90 + slope * (1 - tilt) + stop.FallDirection * 80 * tilt;
            Canvas.SetTop(stop.Fir, baseY + (Surface(x) - 6 - baseY) * tilt);
            if (stop == repairing && time - visitStart >= 1.64)
            {
                stop.FallDirection = 0;
                PackSnow(Canvas.GetLeft(stop.Fir));
            }
        }
    }
    private readonly List<(Canvas Fir, double Start)> pushed = [];
    private const double SceneInterval = 30;
    private const double PlantTreeChance = .70;
    private double nextStart = SceneInterval, started, previousX, slipAt;
    private int direction;
    private Canvas? actor, sled;
    private Line? rope, leftLeg, rightLeg, leftShin, rightShin, pullingArm, freeArm;
    private CompositeTransform? torso;
    private sealed record Spindrift(Ellipse Shape, double Offset, double Lift, double Phase, double Rate, double Alpha);
    private readonly List<Spindrift> gusts = [];
    private Scene current;

    private static double SmoothedHeight(SnowCap cap, int i) =>
        (cap.Height[Math.Max(0, i - 1)] + 2 * cap.Height[i] +
         cap.Height[Math.Min(cap.Height.Length - 1, i + 1)]) / 4;

    private void UpdateFloor(double width, double height)
    {
        if (floor == null)
        {
            var shape = new Polygon { Fill = Paint(0xeff8ff), Stroke = Paint(0xc8ddea), StrokeThickness = .5 };
            floor = new SnowCap(shape, Math.Clamp((int)(width / 6), 120, 640));
            for (int i = 0; i < floor.Limit.Length; i++)
                floor.Limit[i] = 9 + 2 * Math.Sin(i * .15) + Math.Cos(i * .39);
            Canvas.SetZIndex(shape, 1);
            overlay.Children.Add(shape);
        }
        // Surface scans rebuild the sorted list, but the window edge persists.
        if (orderedCaps.Count == 0 || orderedCaps[^1] != floor) orderedCaps.Add(floor);
        var bounds = new Rect(0, height, width, 0);
        if (!floor.Bounds.Equals(bounds))
        {
            floor.Dirty = true;
            foreach (var (fir, fraction) in planted)
            {
                Canvas.SetLeft(fir, fraction * width);
            }
        }
        floor.Bounds = bounds;
    }

    private double Surface(double x)
    {
        var cap = floor!;
        int last = cap.Height.Length - 1;
        double index = Math.Clamp(x / cap.Bounds.Width, 0, 1) * last;
        int i = Math.Min((int)index, last - 1);
        return cap.Bounds.Top - (SmoothedHeight(cap, i) * (1 - index + i) + SmoothedHeight(cap, i + 1) * (index - i));
    }

    private static SolidColorBrush Paint(int rgb) =>
        new(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static void Box(Canvas parent, int color, double x, double y, double w, double h, double radius = 1)
    {
        var box = new Rectangle { Width = w, Height = h, RadiusX = radius, RadiusY = radius, Fill = Paint(color) };
        Canvas.SetLeft(box, x);
        Canvas.SetTop(box, y);
        parent.Children.Add(box);
    }

    private static Line Stroke(Canvas parent, int color, double x, double y, double endX, double endY, double size)
    {
        var line = new Line { X1 = x, Y1 = y, X2 = endX, Y2 = endY, Stroke = Paint(color),
            StrokeThickness = size, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        parent.Children.Add(line);
        return line;
    }

    private Canvas Sprite()
    {
        var canvas = new Canvas { IsHitTestVisible = false, RenderTransform = new CompositeTransform { ScaleX = direction } };
        Canvas.SetZIndex(canvas, 2);
        overlay.Children.Add(canvas);
        return canvas;
    }

    private const double BladeTip = 24;
    private double sweptArea;
    private ScaleTransform? snowLoad;

    private void BuildPlow(Canvas body)
    {
        const int steel = 0x263645, gold = 0xffc124;
        void Panel(Canvas target, int color, params Point[] corners)
        {
            var panel = new Polygon { Fill = Paint(color) };
            foreach (var corner in corners) panel.Points.Add(corner);
            target.Children.Add(panel);
        }

        // Track frame, sprockets and raised tread pads.
        Box(body, steel, -21, -9, 34, 9, 4.5);
        for (int i = -17; i <= 8; i += 5)
        {
            Box(body, 0x8497a4, i - 2.4, -7, 4.8, 4.8, 2.4);
            Box(body, steel, i - 1, -5.6, 2, 2);
            Box(body, 0x556779, i - 1.5, -1.4, 3, 1.4);
        }
        Panel(body, gold, new(-21,-10), new(-19,-16), new(4,-16), new(12,-14), new(13,-9), new(-19,-8));
        Box(body, 0xdc8208, -20, -10, 32, 2);
        for (int i = 3; i <= 8; i += 2) Box(body, steel, i, -14, 1, 3);
        Box(body, 0xfff6bf, 10, -13, 2, 2);
        Box(body, steel, 5, -22, 2, 6);
        Stroke(body, steel, 6, -22, 8, -23, 1.6);

        Panel(body, gold, new(-17,-15), new(-15,-26), new(-4,-26), new(0,-15));
        Panel(body, steel, new(-15,-16), new(-14,-25), new(-5,-25), new(-2,-16));
        Panel(body, 0x8dd3ec, new(-9,-17), new(-9,-24), new(-6,-24), new(-4,-17));
        Box(body, 0x54849a, -13, -24, 3, 7);
        Box(body, gold, -17, -27, 15, 2);
        Box(body, 0xff7412, -15, -30, 4, 3);
        Stroke(body, 0xc97400, 4, -7, 17, -5, 3);
        Stroke(body, 0xbfcbd2, 10, -12, 18, -8, 1.6);

        // Scale the drift about the cutting edge, underneath the curved blade.
        sweptArea = 0;
        snowLoad = new ScaleTransform { ScaleX = 0, ScaleY = 0 };
        var pile = new Canvas { RenderTransform = snowLoad };
        Canvas.SetLeft(pile, BladeTip);
        body.Children.Add(pile);
        Panel(pile, 0xc4ddec, new(-6,0), new(-6,-12), new(-2,-16), new(3,-17), new(10,-13),
            new(14,-12), new(21,-5), new(30,0));
        Panel(pile, 0xf6fcff, new(-6,-8), new(-6,-14), new(-3,-17), new(1,-18), new(5,-17),
            new(9,-14), new(14,-13), new(18,-10), new(22,-6), new(27,-3), new(30,0),
            new(20,-2), new(13,-7), new(8,-7), new(4,-10), new(-1,-9));
        Panel(body, gold, new(18,-15), new(21,-15), new(20,-10), new(21,-6), new(24,-2),
            new(19,-2), new(16,-8), new(16,-12));
        Box(body, 0x8296a7, 18, -2, 7, 2);
    }

    private Canvas BuildTree()
    {
        var fir = Sprite();
        Canvas.SetZIndex(fir, 1);
        Stroke(fir, 0x865129, 1, 0, -39, 0, 3);
        Stroke(fir, 0xd69550, 0, -1, -12, -1, 1);
        for (int tier = 0; tier < 5; tier++)
        {
            double tip = -44 + tier * 5;
            double radius = 4 + tier * 1.65;
            foreach (int side in new[] { -1, 1 })
            {
                var branch = new Polygon
                {
                    Fill = Paint(side < 0 ? 0x218362 : 0x104735),
                    Points = new PointCollection
                    {
                        new(tip, 0), new(tip + 16, side * radius), new(tip + 14, side * radius * .55),
                        new(tip + 17, side * radius * .5), new(tip + 14, 0)
                    }
                };
                fir.Children.Add(branch);
            }
            Stroke(fir, 0x83c7a2, tip + 4, -1, tip + 13, -radius * .68, 1);
            Stroke(fir, 0xe7f7ff, tip + 10, -radius * .65, tip + 15, -radius * .95, 1.5);
        }
        return fir;
    }

    private void DragTree(double t, double x, double y, Line hand, double phase)
    {
        if (tree == null)
        {
            double letGo = Ease(t, 4.58, 4.95);
            hand.X2 = -11 + letGo * (11 - 4 * Math.Sin(phase));
            var support = TreeSupport(x - direction * 11);
            double radians = direction * support.Slope * Math.PI / 180;
            hand.X2 += 10 * Math.Sin(radians) * (1 - letGo);
            hand.Y2 = (support.BaseY - y - 10 * Math.Cos(radians)) * (1 - letGo) - 10 * letGo;
            return;
        }
        // Keep the trunk on the snow independently of the falling walker until pickup.
        double released = t < 3.28 ? Ease(t, .08, .42) : 0;
        double reach = Ease(t, 2.78, 3.28) * (1 - Ease(t, 3.28, 3.8));
        double grip = x - direction * 11;
        double groundY = Surface(grip) - 1.5;
        hand.X2 += (-11 - hand.X2) * reach;
        hand.Y2 += (groundY - y - hand.Y2) * reach;
        double tx = x + direction * hand.X2;
        double ty = y + hand.Y2;
        // Once grasped, the tree follows the hand throughout the lift.
        tx += (grip - tx) * released;
        ty += (groundY - ty) * released;
        double crownY = Surface(tx - direction * 14) - 10;
        double angle = Math.Atan2(ty - crownY, 14) * 180 / Math.PI;
        double raise = plantTree ? Ease(t, 3.55, 4.32) : 0;
        if (raise > 0)
        {
            double press = Ease(t, 4.38, 4.54);
            double lift = 3 + 4 * Ease(t, 4.18, 4.38);
            double baseY = Surface(grip) - lift;
            var support = TreeSupport(grip);
            baseY += (support.BaseY - baseY) * press;
            if (t >= 4.38) Canvas.SetZIndex(tree, 0);
            tx += (grip - tx) * raise;
            ty += (baseY - ty) * raise;
            angle += (90 + direction * support.Slope - angle) * raise;
            // Slide the mitten up the trunk before pressing the base into the drift.
            hand.X2 = direction * (tx - x) - 10 * raise * Math.Cos(angle * Math.PI / 180);
            hand.Y2 = ty - y - 10 * raise * Math.Sin(angle * Math.PI / 180);
        }
        Canvas.SetLeft(tree, tx);
        Canvas.SetTop(tree, ty);
        ((CompositeTransform)tree.RenderTransform).Rotation = direction * angle;
        if (plantTree && t >= 4.58)
        {
            PackSnow(tx);
            planted.Add(new FirStop(tree, tx / floor!.Bounds.Width));
            tree = null;
        }
    }

    private void PushTrees(double blade, double width, double height)
    {
        for (int i = planted.Count - 1; i >= 0; i--)
        {
            var (fir, fraction) = planted[i];
            if (direction * (blade - fraction * width) < 0) continue;
            planted.RemoveAt(i);
            pushed.Add((fir, blade));
        }
        foreach (var (fir, start) in pushed)
        {
            var transform = (CompositeTransform)fir.RenderTransform;
            double travel = Math.Abs(blade - start);
            double tilt = Ease(travel, 0, 25);
            transform.Rotation = transform.ScaleX * 90 + direction * 76 * tilt;
            Canvas.SetLeft(fir, blade + direction * 5 * tilt);
            Canvas.SetTop(fir, height - 2 - 7 * tilt);
        }
    }

    private void BeginScene(double time, double width, Scene? forced = null)
    {
        current = forced ?? NextScene(time);
        started = time;
        direction = Random.Shared.Next(2) == 0 ? 1 : -1;
        previousX = direction > 0 ? -40 : width + 40;
        actor = Sprite();
        const int navy = 0x203347, yellow = 0xffc124, red = 0xe84135;
        switch (current)
        {
            case Scene.Chase:
                BuildChase();
                break;
            case Scene.Dog:
                BuildDog(actor);
                break;
            case Scene.Plow:
                BuildPlow(actor);
                break;
            case Scene.Tree:
            case Scene.Sled:
                slipAt = Random.Shared.NextDouble() < .50 ? (40 + width * (.25 + Random.Shared.NextDouble() * .5)) / 50 : double.PositiveInfinity;
                plantTree = current == Scene.Tree && double.IsFinite(slipAt) && Random.Shared.NextDouble() < PlantTreeChance;
                leftLeg = Stroke(actor, navy, 0, 0, 0, 0, 3.5);
                rightLeg = Stroke(actor, navy, 0, 0, 0, 0, 3.5);
                leftShin = Stroke(actor, navy, 0, 0, 0, 0, 3.5);
                rightShin = Stroke(actor, navy, 0, 0, 0, 0, 3.5);
                pullingArm = Stroke(actor, 0xad2430, 0, 0, 0, 0, 4);
                torso = new CompositeTransform { CenterY = -10 };
                var coat = new Canvas { RenderTransform = torso };
                actor.Children.Add(coat);
                Box(coat, red, -5, -21, 11, 13, 4);
                Box(coat, 0xffd0a1, -3, -27, 9, 8, 4);
                Box(coat, navy, -5, -30, 11, 6, 3);
                Box(coat, red, -3, -33, 4, 4, 2);
                Box(coat, 0xffc124, -5, -22, 11, 3);
                freeArm = Stroke(actor, 0xc52c26, 0, 0, 0, 0, 3.5);
                if (current == Scene.Tree)
                {
                    tree = BuildTree();
                    break;
                }
                rope = Stroke(overlay, 0xad7844, 0, 0, 0, 0, 1.4);
                Canvas.SetZIndex(rope, 1);
                sled = Sprite();
                Stroke(sled, navy, -12, -1, 10, -1, 2);
                Stroke(sled, navy, 10, -1, 13, -4, 2);
                Box(sled, 0xc47632, -10, -6, 20, 4);
                child = Sprite();
                Canvas.SetZIndex(child, 3);
                childFoot = Stroke(child, navy, -2, -9, 7, -7, 3);
                otherFoot = Stroke(child, navy, -2, -9, 7, -7, 3);
                Box(child, 0x249ae2, -7, -16, 10, 10, 4);
                Box(child, 0xffd0a1, -6, -21, 8, 7, 3);
                Box(child, yellow, -8, -24, 11, 6, 3);
                Box(child, red, -5, -26, 4, 4, 2);
                childArm = Stroke(child, 0x1264ad, -2, -13, 3, -9, 3);
                break;
            case Scene.Wind:
                var ice = Paint(0xf5fbff);
                var streak = new LinearGradientBrush
                {
                    StartPoint = new Point(0, .5), EndPoint = new Point(1, .5),
                    GradientStops =
                    {
                        new GradientStop { Offset = 0, Color = Color.FromArgb(0, 213, 237, 255) },
                        new GradientStop { Offset = .78, Color = Color.FromArgb(220, 236, 249, 255) },
                        new GradientStop { Offset = 1, Color = Color.FromArgb(0, 255, 255, 255) }
                    }
                };
                for (int i = 0; i < 64; i++)
                {
                    var r = Random.Shared;
                    bool trail = i < 10;
                    double size = 1 + r.NextDouble() * 1.8;
                    var grain = new Ellipse
                    {
                        Width = trail ? r.Next(25, 82) : size * (1 + r.NextDouble() * 2),
                        Height = trail ? 1.4 : size,
                        Fill = trail ? streak : ice
                    };
                    actor.Children.Add(grain);
                    gusts.Add(new Spindrift(grain, -r.Next(0, 108), 6 + 58 * Math.Pow(r.NextDouble(), 2),
                        r.NextDouble(), .95 + r.NextDouble() * 1.25, trail ? .52 : .85));
                }
                break;
        }
    }

    private static double Ease(double time, double start, double end)
    {
        var t = Math.Clamp((time - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void LightFir(FirStop stop)
    {
        if (stop.Lights != null)
        {
            stop.Lights.Visibility = Visibility.Visible;
            stop.Lit = true;
            return;
        }
        var bulbs = stop.Lights = new Canvas();
        stop.Fir.Children.Add(bulbs);
        // Tree sprites are drawn horizontally and rotated upright at planting.
        int[] colors = [0xff4040, 0xffdc42, 0x49edff, 0xff65cd, 0x9dff65];
        int bulb = 0;
        for (int row = 0; row < 4; row++)
        {
            double span = 2 + row * 1.65;
            for (int i = 0; i <= row + 1; i++)
            {
                double lateral = span * (2.0 * i / (row + 1) - 1);
                double along = -37 + row * 8 + 1.7 * Math.Cos(lateral / span * Math.PI / 2);
                int color = colors[bulb++ % colors.Length];
                Box(bulbs, color, along - 3.5, lateral - 3.5, 7, 7, 3.5);
                bulbs.Children.Last().Opacity = .28;
                Box(bulbs, color, along - 1.5, lateral - 1.5, 3, 3, 1.5);
                Box(bulbs, 0xffffff, along - .5, lateral - .5, 1, 1);
            }
        }
        stop.Lit = true;
    }

    private void DrawChild(double time, double sx, double sy, double slope)
    {
        double seconds = visiting == null || repairing != null ? 0 : time - visitStart;
        double down = Ease(seconds, 0, .48) - Ease(seconds, 3.26, 3.78);
        double trip = Ease(seconds, .12, 1.39) - Ease(seconds, 2.4, 3.68);
        double reach = Ease(seconds, 1.36, 1.65) - Ease(seconds, 2, 2.33);
        double target = visiting == null ? sx : Canvas.GetLeft(visiting.Fir) + direction * 11;
        double x = sx + (target - sx) * trip;
        double step = Math.Sin(trip * Math.Tau * 2);
        double y = sy + (Surface(x) - sy - 1.5) * down - 3 * Math.Sin(Math.PI * down) - Math.Abs(step);
        Canvas.SetLeft(child!, x);
        Canvas.SetTop(child!, y);
        var pose = (CompositeTransform)child!.RenderTransform;
        pose.Rotation = slope * (1 - down);
        pose.ScaleX = direction * (seconds is > .2 and < 2.38 ? -1 : 1);
        childFoot!.X2 = 7 + (-9 + 3 * step) * down;
        otherFoot!.X2 = 7 + (-9 - 3 * step) * down;
        childFoot.Y2 = -7 + 7 * down - Math.Max(0, step) * 2;
        otherFoot.Y2 = -7 + 7 * down + Math.Min(0, step) * 2;
        childArm!.X2 = 3 + 5 * reach;
        childArm.Y2 = -9 - 6 * reach;
        if (visiting is { Lit: false, Fallen: false } stop && seconds >= 1.65) LightFir(stop);
    }

    private void PoseWalker(double t, double distance, double x)
    {
        // Separate the skid, impact, seated pause, crouch and push back to standing.
        double skid = Ease(t, 0, .28);
        double impact = Ease(t, .14, .49);
        double bounce = Ease(t, .49, .6) - Ease(t, .6, .76);
        double sit = Ease(t, .93, 1.48);
        double tuck = Ease(t, 1.32, 1.97);
        double stand = Ease(t, 1.92, 2.67);
        double walk = 1 - skid + Ease(t, ResumeAt, ResumeAt + .47);
        if (visiting != null) walk = 0;
        double bend = current == Scene.Tree ? Ease(t, 2.78, 3.28) - Ease(t, 3.28, 3.8) : 0;
        double repairTime = winterTime - visitStart;
        if (repairing != null) bend = Ease(repairTime, 0, .55) - Ease(repairTime, .65, 1.6);
        double phase = distance * .25;
        double hip = 10 - 6 * impact + bounce + 2 * tuck + 4 * stand + .55 * walk * Math.Cos(2 * phase) - 5 * bend;
        double degrees = 6 - 24 * skid - 61 * impact + 9 * bounce + 60 * sit + 49 * tuck - 24 * stand - 39 * bend;
        torso!.Rotation = degrees;
        torso.TranslateY = 10 - hip;
        double angle = degrees * Math.PI / 180;
        double shoulderX = 8 * Math.Sin(angle);
        double shoulderY = -hip - 8 * Math.Cos(angle);
        double y = Surface(x);
        Canvas.SetTop(actor!, y);

        void Leg(Line thigh, Line shin, double side)
        {
            double foot = side * 4.5 * Math.Sin(phase) * walk + (10 + side * 2) * (skid - tuck)
                + side * 3 * (tuck - stand);
            double lift = Math.Max(0, side * Math.Cos(phase)) * 2 * walk
                + (5 + side * 3) * (skid - Ease(t, .36, .69));
            double bottom = Surface(x + direction * foot) - y - 1.8 - lift;
            thigh.Y1 = -hip;
            thigh.X2 = shin.X1 = foot * .5 + 4 * (tuck - stand + bend) + lift * .3;
            thigh.Y2 = shin.Y1 = (bottom - hip) * .5 - 2 * (sit - tuck);
            shin.X2 = foot;
            shin.Y2 = bottom;
        }
        Leg(leftLeg!, leftShin!, 1);
        Leg(rightLeg!, rightShin!, -1);
        var pull = pullingArm!;
        var arm = freeArm!;
        arm.X1 = pull.X1 = shoulderX;
        arm.Y1 = pull.Y1 = shoulderY;
        pull.X2 = shoulderX - 8;
        pull.Y2 = Math.Min(-2, shoulderY + 6);
        if (current == Scene.Tree) DragTree(t, x, y, pull, phase);
        else
        {
            rope!.X1 = x + direction * pull.X2;
            rope.Y1 = y + pull.Y2;
        }
        double brace = impact - tuck;
        arm.X2 = shoulderX + walk * 4 * Math.Sin(phase) + 8 * (skid - impact) - 7 * brace + 6 * (tuck - stand);
        arm.Y2 = Math.Min(-1.8, shoulderY + 8 - 13 * (skid - impact));
        if (repairing != null)
        {
            double reach = Ease(repairTime, 0, .55) - Ease(repairTime, 1.65, 2.1);
            var pose = (CompositeTransform)repairing.Fir.RenderTransform;
            double radians = pose.Rotation * Math.PI / 180;
            double gripX = Canvas.GetLeft(repairing.Fir) - pose.ScaleX * 6 * Math.Cos(radians);
            double gripY = Canvas.GetTop(repairing.Fir) - pose.ScaleX * 6 * Math.Sin(radians);
            arm.X2 += (direction * (gripX - x) - arm.X2) * reach;
            arm.Y2 += (gripY - y - arm.Y2) * reach;
        }
    }

    private void DrawWinterScene(double time, double width, double height)
    {
        AnimateTrees(time);
        if (actor == null && time >= Math.Min(nextStart, Math.Min(nextPlow, nextWind))) BeginScene(time, width);
        if (actor == null) return;
        if (current == Scene.Dog) { DrawDog(time, width); return; }
        if (current == Scene.Chase) { DrawChase(time - started, width); return; }
        // Freeze both the gait and the slip timer until the child is seated again.
        double duration = repairing == null ? VisitDuration : RepairDuration;
        if (visiting != null && time - visitStart >= duration)
        {
            started += duration;
            repairing = null;
            visiting = null;
        }
        var age = visiting == null ? time - started : stoppedAge;
        double t = current is Scene.Sled or Scene.Tree ? Math.Max(0, age - slipAt) : 0;
        // Integrate a short coast to rest and a gradual restart.
        double brake = Math.Min(t, .48);
        double restart = Math.Clamp(t - ResumeAt, 0, .47);
        double pause = Math.Min(t, ResumeAt + .47) - brake * (1 - brake / .96) - restart * restart / .94;
        var speed = current switch { Scene.Plow => 100, Scene.Sled or Scene.Tree => 50, _ => 330 };
        var distance = (age - pause) * speed;
        var x = direction > 0 ? distance - 40 : width + 40 - distance;
        if (current == Scene.Sled && visiting == null && (t == 0 || t >= 3.14))
        {
            // The adult stops at the trunk; the child gets off farther along the path.
            foreach (var stop in planted)
            {
                double past = (x - Canvas.GetLeft(stop.Fir)) * direction;
                if (stop.Fallen)
                {
                    if (past < 9 || past > 26) continue;
                    repairing = stop;
                }
                else if (stop.Lit || past < 77 || past > 130) continue;
                visiting = stop;
                visitStart = time;
                stoppedAge = age;
                break;
            }
        }
        Canvas.SetLeft(actor, x);
        Canvas.SetTop(actor, height);
        if (current is Scene.Sled or Scene.Tree) PoseWalker(t, distance, x);
        if (current == Scene.Sled)
        {
            double coast = 7 * (Ease(t, .25, .86) - Ease(t, 2.48, 3.14));
            var sx = x - direction * (45 - coast);
            var sy = (Surface(sx - 10) + Surface(sx + 10)) / 2;
            Canvas.SetLeft(sled!, sx);
            Canvas.SetTop(sled!, sy);
            double slope = Math.Atan2(Surface(sx + 10) - Surface(sx - 10), 20) * 180 / Math.PI;
            ((CompositeTransform)sled!.RenderTransform).Rotation = slope;
            DrawChild(time, sx, sy, slope);
            rope!.X2 = sx + direction * 11;
            rope.Y2 = sy - 4;
        }
        else if (current != Scene.Tree)
        {
            var wind = current == Scene.Wind;
            foreach (var grain in gusts)
            {
                // Stagger the lift and fade so individual grains peel away from the snow.
                double phase = (age * grain.Rate + grain.Phase) % 1;
                double arc = Math.Sin(Math.PI * phase);
                Canvas.SetLeft(grain.Shape, grain.Offset + phase * 90 - grain.Shape.Width);
                Canvas.SetTop(grain.Shape, -3 - grain.Lift * arc * (1 + .18 * Math.Sin(age * 7 + grain.Phase * 5)));
                grain.Shape.Opacity = grain.Alpha * arc;
            }
            var offset = wind ? 0 : direction * BladeTip;
            if (wind)
                DislodgeFir((previousX + x) / 2, Math.Abs(x - previousX) / 2, direction);
            else
                PushTrees(x + offset, width, height);
            foreach (var cap in orderedCaps)
            {
                if (!cap.HasSnow || (cap != floor && (!wind || height - cap.Bounds.Top > 82))) continue;
                var step = cap.Bounds.Width / (cap.Height.Length - 1);
                var first = Math.Max(0, (int)Math.Ceiling((Math.Min(previousX, x) + offset - cap.Bounds.Left) / step));
                var last = Math.Min(cap.Height.Length - 1, (int)Math.Floor((Math.Max(previousX, x) + offset - cap.Bounds.Left) / step));
                for (int i = first; i <= last; i++)
                {
                    if (!wind) sweptArea += cap.Height[i] * step;
                    else if (cap.Height[i] > .2)
                        ShedFlake(cap.Bounds.Left + i * step, cap.Bounds.Top - cap.Height[i], direction * 28, 150);
                    cap.Height[i] = cap.Target[i] = 0;
                    cap.Dirty = true;
                }
            }
            if (!wind && snowLoad != null)
            {
                // Compact the snow as it builds up, keeping the cab visible.
                double size = Math.Sqrt(sweptArea / (sweptArea + 170));
                snowLoad.ScaleX = size;
                snowLoad.ScaleY = size;
            }
        }
        previousX = x;
        if (distance < width + 260) return;
        EndScene();
    }
#if VITANCUT_SEASON_PREVIEW
    internal void Preview(Scene scene, double time, double width, bool forceFall)
    {
        EndScene();
        BeginScene(time, width, scene);
        if (forceFall && scene == Scene.Tree)
        {
            slipAt = (40 + Math.Min(width * .5, 180)) / 50;
            plantTree = Random.Shared.NextDouble() < PlantTreeChance;
        }
    }
#endif

    private void EndScene()
    {
        if (actor == null) return;
        overlay.Children.Remove(actor);
        paws.Clear();
        marked.Clear();
        foreach (var kid in runners) overlay.Children.Remove(kid.Layer);
        runners.Clear();
        litOnArrival.Clear();
        tail = stream = null;
        dogStop = null;
        if (rope != null) overlay.Children.Remove(rope);
        if (sled != null) overlay.Children.Remove(sled);
        if (child != null) overlay.Children.Remove(child);
        child = null;
        childFoot = otherFoot = childArm = null;
        visiting = repairing = null;
        foreach (var (fir, _) in pushed) overlay.Children.Remove(fir);
        pushed.Clear();
        if (tree != null) overlay.Children.Remove(tree);
        tree = null;
        actor = sled = null;
        rope = leftLeg = rightLeg = leftShin = rightShin = pullingArm = freeArm = null;
        torso = null;
        snowLoad = null;
        gusts.Clear();
    }
}
