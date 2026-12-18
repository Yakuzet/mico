// =====================================================================
//  The crt.js fragment shader as a WPF pixel shader (ps_3_0): the simulated picture tube on the GPU.
//  Build: Screen/build-shader.ps1 compiles this with fxc and writes the bytecode into CrtShader.g.cs.
//  Differences from crt.js are only in how the frame gets here: WPF has no texelFetch or mipmaps for an
//  effect input, so the frame and its mip chain arrive in one atlas (Crt.cs BuildAtlas):
//    x 0..191:   level 0, the 192 x 160 frame (sRGB)
//    x 192..287: levels 1..7 stacked, level l at y = 160 - floor(160 / 2^(l-1))
//  and are sampled bilinearly at the right texel centres, so it reads the same values crt.js reads.
// =====================================================================
sampler2D input : register(s0);   // the element itself (unused: the picture comes from the atlas)
sampler2D atlas : register(s1);

float4 c0 : register(c0);   // uOut.xy (device pixels), uSub, uBeam
float4 c1 : register(c1);   // uScale.xy, uGain, uDegauss
float4 c2 : register(c2);   // uTime, uGlass
float4 c3 : register(c3);   // Settings › CRT: curvature x / y, raster zoom (fit), mask amount
float4 c4 : register(c4);   // scanlines, glow, vignette, brightness
float4 c5 : register(c5);   // chroma sigma (colour bleed)

#define SW 192.0
#define SH 160.0
#define AW 288.0

float3 toLin(float3 c) { return pow(max(c, 1e-6), 2.2); }

// texelFetch of the frame; the signal outside the picture is black
float3 px(float x, float y, float inY)
{
    float inside = inY * step(0.0, x) * step(x, SW - 1.0);
    return tex2Dlod(atlas, float4((x + 0.5) / AW, (y + 0.5) / SH, 0, 0)).rgb * inside;
}

// one mip level, bilinear, CLAMP_TO_EDGE
float3 level(float2 uv, float l)
{
    float2 size = l < 0.5 ? float2(SW, SH) : floor(float2(SW, SH) / exp2(l));
    float2 org = l < 0.5 ? float2(0, 0) : float2(SW, SH - floor(SH / exp2(l - 1.0)));
    float2 t = clamp(uv * size, 0.5, size - 0.5) + org;
    return tex2Dlod(atlas, float4(t / float2(AW, SH), 0, 0)).rgb;
}
// textureLod with LINEAR_MIPMAP_LINEAR
float3 texLod(float2 uv, float lod)
{
    lod = clamp(lod, 0.0, 7.0);
    float l0 = floor(lod), l1 = min(7.0, l0 + 1.0);
    return lerp(level(uv, l0), level(uv, l1), lod - l0);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 uOut = c0.xy;
    float uSub = c0.z, uBeam = c0.w;
    float2 uScale = c1.xy;
    float uGain = c1.z, uDegauss = c1.w;
    float uTime = c2.x, uGlass = c2.y;
    float2 curv = c3.xy;
    float zoom = c3.z, maskAmt = c3.w, scan = c4.x, glow = c4.y, vigAmt = c4.z, bright = c4.w, chromaS = c5.x;

    float2 pix = floor(uv * uOut + 0.25);                            // this device pixel, from the top left
    float2 f = pix + 0.5;
    float2 p = f / uOut;                                              // 0..1 across the picture
    float2 c = p * 2.0 - 1.0;
    c *= 1.0 + curv * (c.yx * c.yx);                                 // the curved face of the tube (crt.js .030, .042)
    float2 cg = c / uScale;                                           // the glass, raster size (power on / off)
    float2 cs = cg * zoom;                                            // the raster (zoom > 1: inside the glass edge)
    float2 suv = cs * 0.5 + 0.5;
    float linePx = uOut.y / SH * uScale.y;                            // display pixels per scan line

    // ---- the beam: Gaussian spots of the lines above and below this pixel ----
    float3 col;
    [branch] if (linePx < 1.5)
    {                                                                 // squeezed raster: lines merge
        col = toLin(texLod(suv, log2(max(1.0, 1.5 / linePx))));
    }
    else
    {
        float sy = suv.y * SH, sx = suv.x * SW;
        float i = floor(sx);
        // composite video: luma sharp, chroma soft. The filter is linear, so the taps are summed in RGB
        // and turned into YIQ once per line (the same result as filtering Y, I and Q separately)
        float wa[5], wb[5];
        float wy = 0.0, wc = 0.0;
        [unroll] for (int t = 0; t < 5; t++)
        {
            float d = i + (t - 2) + 0.5 - sx;
            wa[t] = exp(-0.5 * d * d / (0.36 * 0.36));
            wb[t] = exp(-0.5 * d * d / (chromaS * chromaS));
            wy += wa[t]; wc += wb[t];
        }
        float j0 = floor(sy - 0.5);
        float3 beam = 0.0, flat0 = 0.0;
        [loop] for (int k = -1; k <= 2; k++)
        {
            float j = j0 + k;
            float inY = step(0.0, j) * step(j, SH - 1.0);
            float3 A = 0.0, B = 0.0;
            [unroll] for (int t2 = 0; t2 < 5; t2++)
            {
                float3 s = px(i + (t2 - 2), j, inY);
                A += s * wa[t2]; B += s * wb[t2];
            }
            A /= wy; B /= wc;
            float3 yiq = float3(dot(float3(0.299, 0.587, 0.114), A), dot(float3(0.596, -0.274, -0.322), B), dot(float3(0.211, -0.523, 0.312), B));
            float3 v = toLin(saturate(float3(dot(float3(1.0, 0.956, 0.621), yiq), dot(float3(1.0, -0.272, -0.647), yiq), dot(float3(1.0, -1.106, 1.703), yiq))));
            float d = sy - (j + 0.5);
            float3 sig = lerp(0.27, 0.46, sqrt(v));                   // brighter beam = wider spot
            beam += v * exp(-0.5 * d * d / (sig * sig)) / (sig * 2.5066);
            flat0 += v * max(0.0, 1.0 - abs(d));
        }
        col = lerp(flat0, beam, smoothstep(1.6, 3.2, linePx) * scan); // too few pixels per line: no gaps
    }

    // ---- the phosphor: a slot mask at the display's own pixel scale (gl_FragCoord.y counts from the bottom) ----
    // stronger than crt.js on big pictures (5..9 pixels per line), so the triads show up close (Crt.cs MaskK)
    float big = smoothstep(5.0, 9.0, linePx);
    float maskK = min(0.9, (0.30 * smoothstep(2.2, 4.0, linePx) + 0.25 * big) * maskAmt), slotV = lerp(0.55, 0.25, big);
    [branch] if (maskK > 0.0)
    {
        float x = pix.x, y = uOut.y - 1.0 - pix.y;
        float g = floor(x / 3.0), ch = x - g * 3.0;
        float3 m = float3(ch < 1.0 ? 1.0 : 0.0, ch >= 1.0 && ch < 2.0 ? 1.0 : 0.0, ch >= 2.0 ? 1.0 : 0.0);
        float yy = y + fmod(g, 2.0) * 2.0;
        float slot = yy - floor(yy / 4.0) * 4.0 < 1.0 ? slotV : 1.0; // the slots of alternate triads are staggered
        m = lerp(1.0, m * slot, maskK);
        col *= m / (1.0 - maskK + maskK * (3.0 + slotV) / 12.0);      // as bright on average as without the mask
    }

    // ---- the glass: halation and the darker corners ----
    float2 huv = saturate(suv);
    float3 halo = (toLin(texLod(huv, 2.5)) * 0.06 + toLin(texLod(huv, 4.5)) * 0.05) * glow;
    float edgeD = length(max(abs(cs) - 1.0, 0.0));
    halo *= exp(-edgeD * 9.0);
    float aa = 2.0 / min(uOut.x * uScale.x, uOut.y * uScale.y);     // rounded picture corners, antialiased
    float r = 0.06, cd = length(max(abs(cg) - (1.0 - r), 0.0)) - r;   // the glass corners
    col *= 1.0 - smoothstep(-aa, aa, cd);
    float2 vq = cs * float2(0.9, 1.0);
    float vig = 1.0 - 0.22 * vigAmt * pow(max(dot(vq, vq) * 0.5, 1e-6), 1.6);
    col = (col + halo) * vig * uGain * bright;

    // ---- degauss: the colour purity swims for a moment after switching on ----
    [branch] if (uDegauss > 0.0)
    {
        float2 w = sin(c * float2(3.1, 2.3) + uTime * float2(17.0, 23.0)) * uDegauss;
        col *= 1.0 + float3(0.35 * w.x, -0.25 * w.y, 0.3 * (w.y - w.x));
    }

    // ---- refresh: the beam lights a band that rolls down, the phosphor fades behind it ----
    [branch] if (uSub > 1.5)
    {
        float age = frac(uBeam - saturate(p.y));                     // refreshes since the beam passed this line
        float kk = floor(age * uSub);
        col = saturate(col * uSub - kk);
    }

    float3 glass = 0.0;
    [branch] if (uGlass > 0.5)
    {                                                                 // phosphor is grey, not black; a soft window reflection
        glass = float3(0.010, 0.011, 0.014);
        float2 q = (p - float2(0.28, 0.12)) * float2(1.0, 1.7);
        glass += float3(0.030, 0.032, 0.038) * exp(-dot(q, q) * 9.0);
    }
    float3 outc = pow(max(saturate(col), 1e-6), 1.0 / 2.2);
    float a = max(max(outc.r, outc.g), outc.b);
    return float4(outc + glass * (1.0 - a), max(a, uGlass));         // premultiplied: light over the tube
}
