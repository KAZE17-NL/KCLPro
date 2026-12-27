sampler2D input : register(s0);

float Time        : register(c0);
float Aspect      : register(c1);  // width / height of the glass element
float Radius      : register(c2);  // corner radius / height
float BaseZoom    : register(c3);  // unused (kept for ABI)
float EdgePush    : register(c4);  // edge displacement distance in height units
float Chroma      : register(c5);  // unused
float GlowWidth   : register(c6);  // inset glow width in height units
float Highlight   : register(c7);  // highlight multiplier
float Decay       : register(c8);  // exponential edge falloff in height units
float WaveScale   : register(c9);  // unused
float WaveSpeed   : register(c10); // unused
float BorderWidth : register(c11); // 1px border width in height units
float GlowStrength: register(c12); // inset glow strength (0..1)
float4 Tint       : register(c13); // rgb gradient tint color, a = base alpha
float BlurSpread  : register(c14); // gaussian sigma in height units
float Saturation  : register(c15); // backdrop saturation
float Pad         : register(c16); // backdrop padding around element in height units

// 5-tap separable gaussian row (outer-product 5x5 gaussian in main).
float3 BlurRow(float2 uv, float2 stepUV, float3 w)
{
    return tex2D(input, uv - float2(2.0 * stepUV.x, 0.0)).rgb * w.x
         + tex2D(input, uv - float2(stepUV.x, 0.0)).rgb * w.y
         + tex2D(input, uv).rgb * w.z
         + tex2D(input, uv + float2(stepUV.x, 0.0)).rgb * w.y
         + tex2D(input, uv + float2(2.0 * stepUV.x, 0.0)).rgb * w.x;
}

// GPU port of 千咲工具箱 liquid-glass (web/vendor/liquid-glass.js + app.css):
//   backdrop-filter: brightness(1.1) blur(5px) + SVG edge-displacement map,
//   dark 155deg gradient tint (.38 -> .26 -> .22), 1px white border,
//   8px inset glow (strength .10), inset top highlight .26.
// The displacement map is reproduced analytically: the bilinear corner palette
// makes R depend only on u and G only on v, so the offset is N * EdgePush *
// strength, with strength = 1 - (1-pushX)*(1-pushY) and exponential falloff.
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 hs = float2(Aspect, 1.0);
    float2 hp = hs * 0.5;
    float2 P  = (uv - 0.5) * hs;
    float R   = clamp(Radius, 0.0, min(Aspect, 1.0) * 0.5);

    // ---- rounded-rect signed distance field (negative inside)
    float2 q  = abs(P) - hp + R;
    float2 qc = max(q, 0.0);
    float sdf = length(qc) + min(max(q.x, q.y), 0.0) - R;
    float inside = max(-sdf, 0.0);
    float bw = max(BorderWidth, 0.0006);
    float aa = max(0.0007, bw * 0.45);
    float mask = smoothstep(0.0, max(bw * 0.8, 0.0008), inside);

    // outward normal of the rounded rectangle (for the top inset highlight)
    float2 sgn = float2(P.x >= 0.0 ? 1.0 : -1.0, P.y >= 0.0 ? 1.0 : -1.0);
    float2 g = float2(0.0, 0.0);
    if (q.x > 0.0) g.x = sgn.x * q.x;
    if (q.y > 0.0) g.y = sgn.y * q.y;
    float gl = length(g);
    float2 n = gl > 1e-4 ? g / gl : float2(0.0, 0.0);

    // ---- liquid-glass edge displacement map (createGlassMap in liquid-glass.js)
    float coreX = max(hs.x * 0.5 - R, 0.0);
    float coreY = max(0.5 - R, 0.0);
    float absX = abs(P.x);
    float absY = abs(P.y);
    float cornerX = max(0.0, absX - coreX);
    float cornerY = max(0.0, absY - coreY);
    float edgeX = coreX + sqrt(max(0.0, R * R - cornerY * cornerY));
    float edgeY = coreY + sqrt(max(0.0, R * R - cornerX * cornerX));
    float dc = max(Decay, 0.006);
    float dx = edgeX - absX;
    float dy = edgeY - absY;
    float pushX = dx <= 0.0 ? 1.0 : exp(-dx / dc);
    float pushY = dy <= 0.0 ? 1.0 : exp(-dy / dc);
    float strength = 1.0 - (1.0 - pushX) * (1.0 - pushY);

    float2 N = float2(P.x / max(hs.x * 0.5, 0.001), P.y / max(hs.y * 0.5, 0.001));
    float2 Ps = P + N * (EdgePush * strength);

    float2 Pad2 = float2(Pad, Pad);
    float2 hsPad = hs + Pad2 * 2.0;
    float2 uvG = (Ps + hp + Pad2) / hsPad;

    // ---- blur(4~5px): 5x5 gaussian in element-height units (isotropic)
    float r = BlurSpread;
    float2 stepUV = float2(r * 1.15, r * 1.15) / max(hsPad, float2(0.001, 0.001));
    float w0 = 0.051, w1 = 0.231, w2 = 0.436;
    float3 w = float3(w0, w1, w2);
    float3 col = w0 * BlurRow(uvG - float2(0.0, 2.0 * stepUV.y), stepUV, w)
               + w1 * BlurRow(uvG - float2(0.0, stepUV.y),       stepUV, w)
               + w2 * BlurRow(uvG,                               stepUV, w)
               + w1 * BlurRow(uvG + float2(0.0, stepUV.y),       stepUV, w)
               + w0 * BlurRow(uvG + float2(0.0, 2.0 * stepUV.y), stepUV, w);

    // ---- brightness(1.1) + optional saturation
    col = saturate(col * 1.24);
    float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
    col = lerp(float3(lum, lum, lum), col, Saturation);

    // ---- 155deg dark glass gradient (top-left heavier -> bottom-right lighter)
    float2 euv = P / hs + 0.5;
    float gt = saturate(dot(euv - 0.5, normalize(float2(0.423, 0.906))) + 0.5);
    float tintA = saturate(Tint.a * lerp(1.18, 0.68, gt));
    col = lerp(col, Tint.rgb, tintA);

    // ---- inset white glow (liquid-glass glow: width 8px, strength .10, curve 1.5)
    float gw = max(GlowWidth, 0.001);
    float glow = pow(saturate(1.0 - inside / gw), 1.5) * GlowStrength * mask;
    col += float3(1.0, 1.0, 1.0) * glow;

    // ---- 1px rgba(255,255,255,.19) border + inset top highlight .26 / bottom .05
    float border = 1.0 - smoothstep(bw * 0.55, bw * 0.98, inside);
    col = lerp(col, float3(1.0, 1.0, 1.0), saturate(border * 0.19 * Highlight));
    float topness = saturate(-n.y);
    float bottomness = saturate(n.y);
    float edgeBand = 1.0 - smoothstep(0.0, bw * 1.35, inside);
    col += float3(1.0, 1.0, 1.0) * (edgeBand * (0.26 * topness + 0.05 * bottomness) * Highlight);

    // ---- rounded anti-aliased shape
    float alpha = 1.0 - smoothstep(-aa, aa, sdf);
    return float4(saturate(col) * alpha, alpha);
}