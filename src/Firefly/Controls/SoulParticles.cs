using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Firefly.Controls;

/// <summary>Soft drifting "soul" motes for the background. Cheap: ~50 ellipses at 30 fps.</summary>
public sealed class SoulParticles : Control
{
    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<SoulParticles, bool>(nameof(IsAnimated), true);

    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<SoulParticles, Color>(nameof(Color), Colors.White);

    public static readonly StyledProperty<int> CountProperty =
        AvaloniaProperty.Register<SoulParticles, int>(nameof(Count), 48);

    private readonly DispatcherTimer _timer;
    private readonly Random _rng = new(1337);
    private Mote[] _motes = [];
    private DateTime _last = DateTime.UtcNow;

    private struct Mote
    {
        public double X, Y, Vx, Vy, Size, Phase, Speed;
    }

    static SoulParticles()
    {
        AffectsRender<SoulParticles>(ColorProperty, IsAnimatedProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<SoulParticles>(false);
    }

    public SoulParticles()
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => Tick());
    }

    public bool IsAnimated { get => GetValue(IsAnimatedProperty); set => SetValue(IsAnimatedProperty, value); }
    public Color Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Seed();
        UpdateTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsAnimatedProperty) UpdateTimer();
        if (change.Property == CountProperty) Seed();
    }

    private void UpdateTimer()
    {
        if (IsAnimated && VisualRoot is not null) { _last = DateTime.UtcNow; _timer.Start(); }
        else _timer.Stop();
    }

    private void Seed()
    {
        _motes = new Mote[Math.Max(0, Count)];
        for (var i = 0; i < _motes.Length; i++)
            _motes[i] = NewMote(randomY: true);
    }

    private Mote NewMote(bool randomY) => new()
    {
        X = _rng.NextDouble(),
        Y = randomY ? _rng.NextDouble() : 1.05,
        Vx = (_rng.NextDouble() - 0.5) * 0.01,
        Vy = -(0.008 + _rng.NextDouble() * 0.02),
        Size = 1 + _rng.NextDouble() * 2.6,
        Phase = _rng.NextDouble() * Math.PI * 2,
        Speed = 0.5 + _rng.NextDouble() * 1.5,
    };

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;

        for (var i = 0; i < _motes.Length; i++)
        {
            ref var m = ref _motes[i];
            m.Phase += dt * m.Speed;
            m.X += (m.Vx + Math.Sin(m.Phase) * 0.004) * dt;
            m.Y += m.Vy * dt;
            if (m.Y < -0.05 || m.X < -0.05 || m.X > 1.05)
                m = NewMote(randomY: false);
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        foreach (var m in _motes)
        {
            var twinkle = 0.35 + 0.35 * (1 + Math.Sin(m.Phase * 2)) / 2;
            var fade = Math.Clamp(Math.Min(m.Y, 1 - m.Y) * 6, 0, 1);
            var alpha = (byte)(255 * twinkle * fade);
            var center = new Point(m.X * w, m.Y * h);

            var glow = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb((byte)(alpha / 3), Color.R, Color.G, Color.B), 0),
                    new GradientStop(Color.FromArgb(0, Color.R, Color.G, Color.B), 1),
                },
            };
            context.DrawEllipse(glow, null, center, m.Size * 4, m.Size * 4);
            context.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B)), null, center, m.Size / 2, m.Size / 2);
        }
    }
}
