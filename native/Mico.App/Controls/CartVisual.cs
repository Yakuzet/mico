using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using Mico.App.Library;

namespace Mico.App.Controls;

/// <summary>
/// A pose (ui.js): centre (X, Y) in the parent canvas's pixels, depth Z, turn Ry / Rx in degrees, scale S.
/// Flat: no perspective of its own (a very far eye).
/// </summary>
public readonly record struct CartPose(double X, double Y, double Z, double Ry, double Rx, double S, bool Flat = false)
{
    public static CartPose Lerp(CartPose a, CartPose b, double t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t,
        a.Ry + (b.Ry - a.Ry) * t, a.Rx + (b.Rx - a.Rx) * t, a.S + (b.S - a.S) * t, b.Flat);
}

/// <summary>
/// The 3D cartridge of index.html (.cart3d, 210 x 236 x 30) as one element of a Canvas. Like the page,
/// every cartridge carries its own perspective (1600 px) with the eye straight in front of its centre:
/// tf(p) = translate(x - CW/2, y - CH/2) perspective(1600) translateZ(z) rotateY(ry) rotateX(rx) scale(s).
/// The model is the Library's CartModel (same faces as the boxes). Put it in a Canvas and set Pose.
/// </summary>
public sealed class CartVisual : Viewport3D
{
    public const double CW = CartModel.CW, CH = CartModel.CH, THICK = CartModel.THICK, PERSP = 1600;
    public GameInfo Info { get; }
    readonly ModelVisual3D model;
    readonly MatrixTransform3D xf = new();
    CartPose pose;

    public CartVisual(GameInfo info)
    {
        Info = info;
        ClipToBounds = false;
        IsHitTestVisible = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        var g = Css3D.Lit();
        var cart = CartModel.Build(info);
        cart.Transform = xf;
        g.Children.Add(cart);
        this.cart = cart;
        model = new ModelVisual3D { Content = g };
        Children.Add(model);
        Pose = new CartPose(CW / 2, CH / 2, 0, 0, 0, 1);
    }

    readonly Model3DGroup cart;
    List<EmissiveMaterial>? glow;

    /// <summary>.rackItem.flash .cart3d: brightness(1.6) at 30 %, back over .9 s. An emissive copy of every face's
    /// picture adds 0.6 x its colour (diffuse light in WPF is clamped at white, so a brighter light would not do).</summary>
    public void Flash()
    {
        if (glow == null)
        {
            glow = [];
            foreach (var m in cart.Children.OfType<GeometryModel3D>())
                if (m.Material is DiffuseMaterial d)
                {
                    var e = new EmissiveMaterial(d.Brush) { Color = Colors.Black };
                    glow.Add(e);
                    m.Material = new MaterialGroup { Children = { d, e } };
                }
        }
        var a = new ColorAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900) };
        a.KeyFrames.Add(new EasingColorKeyFrame(Color.FromRgb(153, 153, 153), KeyTime.FromPercent(0.3), new SineEase { EasingMode = EasingMode.EaseInOut }));
        a.KeyFrames.Add(new EasingColorKeyFrame(Colors.Black, KeyTime.FromPercent(1), new SineEase { EasingMode = EasingMode.EaseInOut }));
        foreach (var e in glow) e.BeginAnimation(EmissiveMaterial.ColorProperty, a);
    }

    public CartPose Pose
    {
        get => pose;
        set { pose = value; Apply(); }
    }

    void Apply()
    {
        var p = pose;
        var d = p.Flat ? 100000 : PERSP;
        // the box this cartridge can cover (turned any way, brought forward by z)
        var near = Math.Max(0, p.Z) + CH * p.S;
        var side = Math.Max(24, Math.Sqrt(CW * CW + CH * CH) * p.S * 1.15 * d / Math.Max(d * 0.15, d - near));
        Width = side; Height = side;
        Canvas.SetLeft(this, p.X - side / 2);
        Canvas.SetTop(this, p.Y - side / 2);
        Camera = Css3D.Camera(0, 0, d, side);
        var css = Css3D.Css(Css3D.TranslateZ(p.Z), Css3D.RotateY(Nudge(p.Ry)), Css3D.RotateX(Nudge(p.Rx)), Css3D.Scale(p.S));
        xf.Matrix = Css3D.FlipY * css * Css3D.FlipY;
    }

    /// <summary>WPF draws the cartridge as a flat block of its shell colour when a turn is exactly a multiple of
    /// 90 degrees (a face exactly edge-on): a hundredth of a degree off avoids that and cannot be seen.</summary>
    static double Nudge(double a) => Math.Abs(a / 90 - Math.Round(a / 90)) < 1e-6 ? a + 0.01 : a;

    // ---------- animation ----------
    EventHandler? anim;
    TaskCompletionSource? animDone;

    /// <summary>Stops any running animation (the pose stays where it is).</summary>
    public void Stop()
    {
        if (anim != null) CompositionTarget.Rendering -= anim;
        anim = null;
        animDone?.TrySetResult();
        animDone = null;
    }

    /// <summary>Runs f(progress 0..1 after easing) for ms milliseconds (one per cartridge: a new one stops the last).</summary>
    public Task Animate(double ms, Func<double, double> ease, Func<double, CartPose> at, Action<double>? extra = null)
    {
        Stop();
        var tcs = animDone = new TaskCompletionSource();
        var start = DateTime.UtcNow;
        Pose = at(ease(0));
        extra?.Invoke(0);
        EventHandler? h = null;
        h = (_, _) =>
        {
            var t = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / ms);
            Pose = at(ease(t));
            extra?.Invoke(t);
            if (t >= 1) { CompositionTarget.Rendering -= h; if (anim == h) anim = null; tcs.TrySetResult(); }
        };
        anim = h;
        CompositionTarget.Rendering += h;
        return tcs.Task;
    }

    /// <summary>A CSS transition to this pose.</summary>
    public Task GlideTo(CartPose to, double ms, Func<double, double> ease)
    {
        var from = pose;
        return Animate(ms, ease, t => CartPose.Lerp(from, to, t));
    }
}
