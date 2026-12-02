using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace VitanCut.WinUI.Controls;

public static class RoundedScrollSurface
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(RoundedScrollSurface), new PropertyMetadata(false, Changed));
    private static readonly ConditionalWeakTable<FrameworkElement, Registration> Registrations = new();
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void Changed(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement element) return;
        if ((bool)args.NewValue) Registrations.GetValue(element, value => new Registration(value)).Enable();
        else if (Registrations.TryGetValue(element, out var registration)) registration.Disable();
    }

    private sealed class Registration(FrameworkElement element)
    {
        private CompositionRoundedRectangleGeometry? _geometry;
        private CompositionGeometricClip? _clip;
        private bool _enabled;
        private bool _ownsClip;
        private long _radiusToken;
        private DependencyProperty? RadiusProperty => element switch
        {
            Border => Border.CornerRadiusProperty,
            Control => Control.CornerRadiusProperty,
            Grid => Grid.CornerRadiusProperty,
            _ => null
        };

        internal void Enable()
        {
            if (_enabled) return;
            _enabled = true;
            element.Loaded += Loaded;
            element.Unloaded += Unloaded;
            element.SizeChanged += SizeChanged;
            if (RadiusProperty is { } property) _radiusToken = element.RegisterPropertyChangedCallback(property, RadiusChanged);
            if (element.IsLoaded) Loaded(element, new RoutedEventArgs());
            else Update();
        }

        internal void Disable()
        {
            if (!_enabled) return;
            _enabled = false;
            element.Loaded -= Loaded;
            element.Unloaded -= Unloaded;
            element.SizeChanged -= SizeChanged;
            if (RadiusProperty is { } property) element.UnregisterPropertyChangedCallback(property, _radiusToken);
            Restore();
        }

        private void Loaded(object sender, RoutedEventArgs args)
        {
            if (element is ScrollViewer or ListView or ListBox)
                for (DependencyObject? node = element; node is not null; node = VisualTreeHelper.GetParent(node))
                {
                    var radius = node switch { Border border => border.CornerRadius.TopLeft,
                        Control control => control.CornerRadius.TopLeft, Grid grid => grid.CornerRadius.TopLeft, _ => 0 };
                    if (radius > 0) SetIsEnabled(node, true);
                }
            Update();
        }
        private void Unloaded(object sender, RoutedEventArgs args) => Restore();
        private void SizeChanged(object sender, SizeChangedEventArgs args) => Update();
        private void RadiusChanged(DependencyObject sender, DependencyProperty property) => Update();

        private void Update()
        {
            if (!_enabled) return;
            var radius = RadiusProperty is { } property ? ((CornerRadius)element.GetValue(property)).TopLeft : 0;
            if (radius <= 0) { Restore(); return; }
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0) return;
            var visual = ElementCompositionPreview.GetElementVisual(element);
            // Existing clips belong to their own controls (for example drag overlays).
            if (!_ownsClip && visual.Clip is not null) return;
            _geometry ??= visual.Compositor.CreateRoundedRectangleGeometry();
            _clip ??= visual.Compositor.CreateGeometricClip(_geometry);
            _geometry.Size = new Vector2((float)element.ActualWidth, (float)element.ActualHeight);
            _geometry.CornerRadius = new Vector2((float)Math.Min(radius, Math.Min(element.ActualWidth, element.ActualHeight) / 2));
            if (!_ownsClip) { visual.Clip = _clip; _ownsClip = true; }
        }

        private void Restore()
        {
            if (!_ownsClip) return;
            var visual = ElementCompositionPreview.GetElementVisual(element);
            if (Equals(visual.Clip, _clip)) visual.Clip = null;
            _ownsClip = false;
        }
    }
}
