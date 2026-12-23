using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using VitanCut.WinUI.Services;
using Windows.System;

namespace VitanCut.WinUI.Controls;

public sealed class NumberWheelField : NumberBox
{
    private static Flyout Show(NumberWheelField field)
    {
        var parsed = field.Value;
        var value = double.IsFinite(parsed) ? Math.Clamp(parsed, field.Minimum, field.Maximum) :
            Math.Clamp(0, field.Minimum, field.Maximum);
        var step = field.SmallChange > 0 ? field.SmallChange : 1;
        const double wheelWidth = 92;
        const double rowHeight = 32;
        const double rowSpacing = 2;
        var wheel = new StackPanel { Width = wheelWidth, Spacing = rowSpacing,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var clip = new RectangleGeometry();
        var viewport = new Border { Child = wheel, Width = wheelWidth, Clip = clip };
        var translation = new TranslateTransform();
        wheel.RenderTransform = translation;
        var presenter = new Style(typeof(FlyoutPresenter));
        presenter.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6)));
        var flyout = new Flyout { Content = viewport, Placement = FlyoutPlacementMode.Bottom, FlyoutPresenterStyle = presenter,
            ShowMode = FlyoutShowMode.Transient };
        const int center = 3;
        var rows = new Button[center * 2 + 1];
        var choices = new double[rows.Length];
        var remainder = 0;
        var brushes = Application.Current.Resources;

        void Select(double selected)
        {
            if (!field.IsLoaded || !field.IsEnabled) { flyout.Hide(); return; }
            field.Value = selected;
            flyout.Hide();
        }

        for (var i = 0; i < rows.Length; i++)
        {
            var row = i;
            var distance = Math.Abs(center - i);
            var button = new Button
            {
                Height = rowHeight, MinHeight = rowHeight, Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(0),
                Background = distance == 0 ? (Brush)brushes["SoftPanelBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Opacity = distance switch { 0 => 1, 1 => .82, 2 => .62, _ => .48 },
                FontSize = distance switch { 0 => 21, 1 => 17, _ => 14 }
            };
            button.Click += (_, _) => Select(choices[row]);
            rows[i] = button;
            wheel.Children.Add(button);
        }

        void Render()
        {
            var visible = 0;
            for (var i = 0; i < rows.Length; i++)
            {
                var choice = value + (i - center) * step;
                var enabled = double.IsFinite(choice) && choice >= field.Minimum && choice <= field.Maximum;
                choices[i] = choice;
                rows[i].Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
                if (enabled) visible++;
                rows[i].IsHitTestVisible = rows[i].IsTabStop = enabled;
                rows[i].Opacity = !enabled ? 0 : Math.Abs(i - center) switch { 0 => 1, 1 => .82, 2 => .62, _ => .48 };
                rows[i].Content = enabled ? choice.ToString("G", CultureInfo.CurrentCulture) : null;
            }
            viewport.Height = visible * rowHeight + Math.Max(0, visible - 1) * rowSpacing;
            clip.Rect = new Windows.Foundation.Rect(0, 0, wheelWidth, viewport.Height);
        }

        Storyboard? motion = null;
        void SyncFromField(NumberBox sender, NumberBoxValueChangedEventArgs args) => Sync(field.Value);

        void SyncFromText(object sender, TextChangedEventArgs args) => SyncText(((TextBox)sender).Text);

        void SyncText(string text)
        {
            if (field.NumberFormatter is Windows.Globalization.NumberFormatting.INumberParser parser &&
                parser.ParseDouble(text.Trim()) is { } next)
                Sync(next);
        }

        void Sync(double next)
        {
            if (!double.IsFinite(next) || next < field.Minimum || next > field.Maximum) return;
            if (next == value) return;
            var previous = value;
            value = next;
            Render();
            var offset = Math.Sign(value - previous) * 29;
            if (!App.Preferences.Current.AnimationsEnabled || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) return;
            motion?.Stop();
            var slide = new DoubleAnimation
            {
                From = offset, To = 0, EnableDependentAnimation = true,
                Duration = new Duration(InterfaceOptions.Duration(TimeSpan.FromMilliseconds(135), App.Preferences.Current.AnimationSpeed)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(slide, translation);
            Storyboard.SetTargetProperty(slide, "Y");
            motion = new Storyboard();
            motion.Children.Add(slide);
            motion.Begin();
        }

        void Move(double count)
        {
            if (!field.IsLoaded || !field.IsEnabled) { flyout.Hide(); return; }
            var next = Math.Clamp(value + count * step, field.Minimum, field.Maximum);
            if (next != value)
            {
                field.Value = next;
                if (field.Value == next) Sync(next);
            }
        }

        wheel.AddHandler(PointerWheelChangedEvent, new PointerEventHandler((_, e) =>
        {
            remainder += e.GetCurrentPoint(wheel).Properties.MouseWheelDelta;
            var count = remainder / 120;
            remainder %= 120;
            if (count != 0) Move(count);
            e.Handled = true;
        }), true);
        wheel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Up or VirtualKey.Down)
            {
                Move(e.Key == VirtualKey.Up ? 1 : -1);
                rows[center].Focus(FocusState.Programmatic);
                e.Handled = true;
            }
        };
        field.ValueChanged += SyncFromField;
        var inputBox = field.GetTemplateChild("InputBox") as TextBox;
        if (inputBox is not null) inputBox.TextChanged += SyncFromText;
        flyout.Closed += (_, _) =>
        {
            field.ValueChanged -= SyncFromField;
            if (inputBox is not null) inputBox.TextChanged -= SyncFromText;
            motion?.Stop();
        };
        Render();
        if (inputBox is not null) SyncText(inputBox.Text);
        flyout.ShowAt(field);
        return flyout;
    }
    private Flyout? openWheel;
    public NumberWheelField()
    {
        AddHandler(PointerReleasedEvent, new PointerEventHandler((_, args) =>
        {
            var point = args.GetCurrentPoint(this);
            if (point.Properties.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased)
                OpenWheel();
        }), true);
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key != VirtualKey.F4) return;
            args.Handled = true;
            OpenWheel();
        };
        Unloaded += (_, _) => CloseWheel();
    }

    internal void CloseWheel() => openWheel?.Hide();

    private void OpenWheel()
    {
        if (openWheel is not null || !IsEnabled || !IsLoaded) return;
        openWheel = Show(this);
        openWheel.Closed += (_, _) => openWheel = null;
    }
}
