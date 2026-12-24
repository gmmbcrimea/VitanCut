using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace VitanCut.WinUI.Controls;

internal sealed partial class SeasonalBackground
{
    private sealed record Runner(Canvas Layer, CompositeTransform Pose, CompositeTransform Lean,
        Line Scarf, Line[] Thigh, Line[] Shin, Line[] Sleeve, Line[] Mitten);
    private readonly List<Runner> runners = [];

    private void BuildChase()
    {
        lastAge = 0;
        litOnArrival.Clear();
        tumbler = Random.Shared.Next(10) < 8 ? Random.Shared.Next(3) : -1;
        slipFraction = .2 + Random.Shared.NextDouble() * .38;
        for (int i = 0; i < pace.Length; i++) pace[i] = new Pace();
        const int navy = 0x203047;
        foreach (var (coat, trim, size) in new[] {
            (0xe34b42, 0xffce42, .94), (0x218abb, 0xff8250, 1.04), (0x249674, 0xffe083, .89) })
        {
            var pose = new CompositeTransform { ScaleX = size, ScaleY = size };
            var child = new Canvas { RenderTransform = pose };
            var runnerLayer = Sprite();
            runnerLayer.Children.Add(child);
            var lean = new CompositeTransform { CenterY = -9 };
            var body = new Canvas { RenderTransform = lean };
            var thigh = new Line[2];
            var shin = new Line[2];
            var sleeve = new Line[2];
            var mitten = new Line[2];
            for (int j = 0; j < 2; j++)
            {
                int pants = j == 0 ? navy : 0x40516b;
                thigh[j] = Stroke(child, pants, 0, -9, 0, -5, 3.2);
                shin[j] = Stroke(child, pants, 0, -5, 0, -2, 3);
                var layer = j == 0 ? body : child;
                sleeve[j] = Stroke(layer, coat, 0, -15, 0, -12, 3.6);
                mitten[j] = Stroke(layer, trim, 0, -12, 0, -11, 3);
                if (j == 0) child.Children.Add(body);
            }
            var scarf = Stroke(body, trim, -2, -17, -10, -16, 2.4);
            Box(body, coat, -5, -17, 10, 10, 3);
            Box(body, 0xffc898, -3, -23, 8, 7, 3);
            Box(body, navy, 3, -21, 1.3, 1.5);
            Box(body, coat, -5, -26, 10, 5, 2.5);
            Box(body, trim, -5, -23, 11, 2);
            Box(body, trim, -3, -29, 4, 4, 2);
            Box(body, trim, -5, -18, 10, 2.5);
            runners.Add(new Runner(runnerLayer, pose, lean, scarf, thigh, shin, sleeve, mitten));
        }
    }

    private enum Beat { Run, Slip, Switch, Lap }
    private sealed class Pace
    {
        internal Beat Action;
        internal double Clock, Since, Delay, Steps;
        internal FirStop? Fir;
        internal readonly HashSet<FirStop> Passed = [];
    }
    private readonly Pace[] pace = new Pace[3];
    private readonly Dictionary<FirStop, bool> litOnArrival = [];
    private int tumbler;
    private double slipFraction, lastAge;

    private static double Position(double clock, int i) =>
        150 * clock - 80 + 43 * Math.Cos(clock * 2.45 + i * Math.Tau / 3);

    private void DrawChase(double age, double width)
    {
        double dt = Math.Max(0, age - lastAge);
        lastAge = age;
        bool finished = true;
        for (int i = 0; i < runners.Count; i++)
        {
            var kid = runners[i];
            var p = pace[i];
            double along = Position(p.Clock, i);
            if (p.Action == Beat.Run)
            {
                // Repay only individual stops. A lap delays all three equally.
                double extra = Math.Min(p.Delay, dt * .64);
                p.Delay -= extra;
                double next = p.Clock + dt + extra;
                double destination = Position(next, i);
                foreach (var fir in planted)
                {
                    if (fir.Fallen || p.Passed.Contains(fir)) continue;
                    double trunk = direction > 0 ? fir.Fraction * width : (1 - fir.Fraction) * width;
                    if (destination < trunk - 11) continue;
                    if (!litOnArrival.TryGetValue(fir, out bool lit))
                        litOnArrival[fir] = lit = fir.Lit;
                    double target = lit ? trunk : trunk - 11;
                    if (destination < target) continue;
                    p.Passed.Add(fir);
                    if (along > target + 10 || (!lit && fir.Lit)) continue;
                    if (!lit && pace.Any(other => other.Fir == fir && other.Action == Beat.Switch)) continue;
                    p.Action = lit ? Beat.Lap : Beat.Switch;
                    p.Fir = fir;
                    p.Since = age;
                    next = p.Clock + (next - p.Clock) * Math.Clamp((target - along) / Math.Max(.001, destination - along), 0, 1);
                    break;
                }
                p.Clock = next;
                along = Position(next, i);
                if (i == tumbler && p.Action == Beat.Run && along >= width * slipFraction)
                {
                    tumbler = -1;
                    p.Action = Beat.Slip;
                    p.Since = age;
                }
            }

            double t = age - p.Since;
            double fall = 0, crouch = 0, reach = 0, facing = 1, run = 1;
            bool behindTree = false;
            double stride = Math.Max(0, Position(p.Clock, i) - Position(Math.Max(0, p.Clock - dt), i));
            if (p.Action == Beat.Lap)
            {
                double angle = Math.Tau * Math.Min(1, t / 2.2);
                double radius = 30 + 7 * i;
                along += radius * Math.Sin(angle);
                behindTree = Math.Cos(angle) < 0;
                facing = Math.Clamp(5 * Math.Cos(angle), -1, 1);
                stride = dt * Math.Tau / 2.2 * (radius * Math.Abs(Math.Cos(angle)) + 7);
                if (t >= 2.2 || p.Fir!.Fallen) p.Action = Beat.Run;
            }
            else if (p.Action != Beat.Run)
            {
                p.Delay += dt;
                bool slip = p.Action == Beat.Slip;
                double end = slip ? 1.65 : 1.25;
                run = 1 - Ease(t, 0, .18) + Ease(t, end - .2, end);
                stride *= run;
                if (slip)
                {
                    fall = Ease(t, .08, .45) - Ease(t, .85, 1.4);
                    crouch = Ease(t, .84, 1.23) - Ease(t, 1.24, 1.63);
                    along += 9 * (Ease(t, 0, .34) - Ease(t, .94, 1.56));
                }
                else
                {
                    reach = Ease(t, .1, .52) - Ease(t, .83, 1.2);
                    if (t >= .52 && p.Fir is { Fallen: false, Lit: false } tree) LightFir(tree);
                }
                if (t >= end) p.Action = Beat.Run;
            }
            if (along < width + 60 || p.Action != Beat.Run) finished = false;
            double x = direction > 0 ? along : width - along;
            p.Steps += stride;
            double phase = p.Steps * (.135 + .007 * i) + i * 1.9;
            double bounce = Math.Pow(Math.Sin(phase), 2) * run;
            kid.Pose.ScaleX = kid.Pose.ScaleY * facing;
            Canvas.SetZIndex(kid.Layer, behindTree ? -1 : 3 - i);
            kid.Pose.TranslateX = x;
            kid.Pose.TranslateY = Surface(x) - 1.4 * bounce + 5 * fall + 3 * crouch;
            kid.Lean.Rotation = 10 + 3 * bounce + 9 * reach - 86 * fall + 26 * crouch;
            kid.Scarf.Y2 = -17 + 1.6 * Math.Sin(phase + .5);
            for (int j = 0; j < 2; j++)
            {
                double sign = j == 0 ? 1 : -1;
                double swing = sign * Math.Sin(phase) * run;
                double fold = run * Math.Pow((1 + sign * Math.Cos(phase)) / 2, 2);
                var leg = kid.Thigh[j];
                var boot = kid.Shin[j];
                leg.X2 = boot.X1 = 1 + 3.6 * swing + 2 * fold + 4 * fall + 3 * crouch;
                leg.Y2 = boot.Y1 = -5 - 2 * fold;
                boot.X2 = 5 * swing - 4 * fold + (9 + sign) * fall;
                boot.Y2 = -1.5 - 5 * fold - 5 * fall - 3 * crouch;
                var arm = kid.Sleeve[j];
                var hand = kid.Mitten[j];
                double tag = j == 1 ? reach : 0;
                if (j == 1)
                {
                    double radians = kid.Lean.Rotation * Math.PI / 180;
                    arm.X1 = 6 * Math.Sin(radians);
                    arm.Y1 = -9 - 6 * Math.Cos(radians);
                }
                arm.X2 = hand.X1 = -3.8 * swing * (1 - tag) + 6 * tag - 9 * fall;
                arm.Y2 = hand.Y1 = -12 - 4 * tag + 4 * fall;
                hand.X2 = hand.X1 + 3 + 2 * tag - 6 * fall;
                hand.Y2 = hand.Y1 - 1 + 2 * swing * (1 - tag) + 2 * fall;
            }
        }
        if (finished) EndScene();
    }
}
