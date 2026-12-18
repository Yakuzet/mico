using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace Mico.App.Screen;

/// <summary>
/// The tube on the GPU: Crt.hlsl (the crt.js fragment shader) as a WPF pixel shader effect on a ScreenView.
/// The picture comes from Crt.Atlas (the frame and its mip chain), not from the element. Needs pixel shader 3.0
/// in hardware; where that is missing (software rendering, RenderTargetBitmap for --shot) Crt.Render draws
/// the same tube on the CPU.
/// </summary>
public sealed class CrtEffect : ShaderEffect
{
    static PixelShader? shader;
    static bool failed;

    /// <summary>Pixel shader 3.0 runs in hardware here, and the shader loaded.</summary>
    public static bool Available
    {
        get
        {
            if (failed) return false;
            if (RenderCapability.Tier >> 16 < 2 || !RenderCapability.IsPixelShaderVersionSupported(3, 0)) return false;
            if (shader != null) return true;
            try
            {
                var ps = new PixelShader { ShaderRenderMode = ShaderRenderMode.HardwareOnly };
                ps.SetStreamSource(new System.IO.MemoryStream(CrtShader.Bytes));
                ps.Freeze();
                shader = ps;
                PixelShader.InvalidPixelShaderEncountered += (_, _) => failed = true;
                return true;
            }
            catch { failed = true; return false; }
        }
    }

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(CrtEffect), 0);
    public static readonly DependencyProperty AtlasProperty = RegisterPixelShaderSamplerProperty("Atlas", typeof(CrtEffect), 1, SamplingMode.Bilinear);
    public static readonly DependencyProperty C0Property = Reg("C0", 0);   // uOut.xy, uSub, uBeam
    public static readonly DependencyProperty C1Property = Reg("C1", 1);   // uScale.xy, uGain, uDegauss
    public static readonly DependencyProperty C2Property = Reg("C2", 2);   // uTime, uGlass
    public static readonly DependencyProperty C3Property = Reg("C3", 3);   // curvature x / y, zoom, mask
    public static readonly DependencyProperty C4Property = Reg("C4", 4);   // scanlines, glow, vignette, brightness
    public static readonly DependencyProperty C5Property = Reg("C5", 5);   // chroma sigma
    static DependencyProperty Reg(string n, int r) =>
        DependencyProperty.Register(n, typeof(Point4D), typeof(CrtEffect), new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(r)));

    public CrtEffect(Brush atlas)
    {
        PixelShader = shader;
        SetValue(AtlasProperty, atlas);
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(AtlasProperty);
        UpdateShaderValue(C0Property); UpdateShaderValue(C1Property); UpdateShaderValue(C2Property);
        UpdateShaderValue(C3Property); UpdateShaderValue(C4Property); UpdateShaderValue(C5Property);
    }

    Point4D c0, c1, c2, c3, c4, c5;
    int settingsVersion = -1;
    /// <summary>Sets the uniforms; only changed values reach the GPU (and only then does WPF redraw).</summary>
    public void Set(Point4D a, Point4D b, Point4D c)
    {
        if (a != c0) SetValue(C0Property, c0 = a);
        if (b != c1) SetValue(C1Property, c1 = b);
        if (c != c2) SetValue(C2Property, c2 = c);
        if (settingsVersion != CrtSettings.Version)
        {
            settingsVersion = CrtSettings.Version;
            var (curv, zoom, mask, scan, glow, vig, bright, chroma) = Crt.Look();
            Point4D d = new(0.030 * curv, 0.042 * curv, zoom, mask), e = new(scan, glow, vig, bright), f = new(chroma, 0, 0, 0);
            if (d != c3) SetValue(C3Property, c3 = d);
            if (e != c4) SetValue(C4Property, c4 = e);
            if (f != c5) SetValue(C5Property, c5 = f);
        }
    }
}
