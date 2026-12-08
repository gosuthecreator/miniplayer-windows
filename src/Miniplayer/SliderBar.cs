using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Miniplayer;

/// <summary>
/// The thin bar used for both progress (brass) and volume (ink). It thickens and shows a knob
/// on hover, and reports where you click or drag. Matches Scrubber and VolumeSlider on the Mac.
/// </summary>
public sealed class SliderBar : Grid
{
    private const double Thin = 4;
    private const double Thick = 6;
    private const double KnobSize = 12;

    private readonly Border track = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border fill = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Ellipse knob = new()
    {
        Width = KnobSize,
        Height = KnobSize,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0,
        IsHitTestVisible = false,
        Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.35 },
    };

    private double fraction;

    /// <summary>While true, Fraction follows the pointer and outside updates are ignored.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>While dragging, with the fraction under the pointer.</summary>
    public event Action<double>? Dragged;
    /// <summary>When the pointer is released, with the final fraction.</summary>
    public event Action<double>? Committed;

    public SliderBar()
    {
        Height = 14;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Children.Add(track);
        Children.Add(fill);
        Children.Add(knob);
        SizeChanged += (_, _) => Layout();
        MouseEnter += (_, _) => Layout();
        MouseLeave += (_, _) => Layout();
        Layout();
    }

    public Brush FillBrush
    {
        get => fill.Background;
        set => fill.Background = value;
    }

    public Brush TrackBrush
    {
        get => track.Background;
        set => track.Background = value;
    }

    public Brush KnobBrush
    {
        get => knob.Fill;
        set => knob.Fill = value;
    }

    public double Fraction
    {
        get => fraction;
        set
        {
            if (IsDragging) return;
            fraction = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1);
            Layout();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        IsDragging = true;
        CaptureMouse();
        Follow(e);
        e.Handled = true; // Don't let the panel start a window drag.
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsDragging) Follow(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsDragging) return;
        SetFromPointer(e);
        IsDragging = false;
        ReleaseMouseCapture();
        Layout();
        Committed?.Invoke(fraction);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        IsDragging = false;
        Layout();
    }

    private void Follow(MouseEventArgs e)
    {
        SetFromPointer(e);
        Dragged?.Invoke(fraction);
    }

    private void SetFromPointer(MouseEventArgs e)
    {
        var width = Math.Max(ActualWidth, 1);
        fraction = Math.Clamp(e.GetPosition(this).X / width, 0, 1);
        Layout();
    }

    private void Layout()
    {
        var active = IsMouseOver || IsDragging;
        var height = active ? Thick : Thin;
        var radius = new CornerRadius(height / 2);
        track.Height = fill.Height = height;
        track.CornerRadius = fill.CornerRadius = radius;
        fill.Width = Math.Max(height, ActualWidth * fraction);
        knob.Margin = new Thickness(ActualWidth * fraction - KnobSize / 2, 0, 0, 0);
        knob.Opacity = active ? 1 : 0;
    }
}
