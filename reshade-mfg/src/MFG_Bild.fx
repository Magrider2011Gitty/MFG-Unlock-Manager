// MFG Bild – eigene Bildverbesserung ohne NVIDIA (MIT-Lizenz, MFG Unlock Manager)
//
// Drei Dinge, die auf jeder Karte und mit jedem Treiber laufen:
//   1. Kanten glätten: sucht Treppenstufen entlang einer Kante und mischt nur dort mit dem Nachbarn
//   2. Schärfe: hebt feine Details an, ohne Säume an harten Kanten und ohne Rauschen in glatten Flächen
//   3. Klarheit, Kontrast und Farbe: Unterschiede im Umkreis weniger Bildpunkte, Tonwerte und blasse Farben
// Bedient wird es über das Menü im Spiel (F8) oder über das ReShade-Menü.
#include "ReShade.fxh"

uniform float Sharp < ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_label = "Schärfe / Sharpness"; > = 0.5;
uniform float Smooth < ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_label = "Kanten glätten / Smooth edges"; > = 0.75;
uniform float Clarity < ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_label = "Klarheit / Clarity"; > = 0.3;
uniform float Contrast < ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_label = "Kontrast / Contrast"; > = 0.15;
uniform float Vivid < ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_label = "Farbe / Colour"; > = 0.2;

#ifndef BUFFER_COLOR_SPACE
	#define BUFFER_COLOR_SPACE 1
#endif
#define MFG_HDR (BUFFER_COLOR_SPACE == 2 || BUFFER_COLOR_SPACE == 3)
#define MFG_PX float2(BUFFER_RCP_WIDTH, BUFFER_RCP_HEIGHT)

#if MFG_HDR
	#define MFG_FORMAT RGBA16F
#else
	#define MFG_FORMAT RGB10A2
#endif
texture MfgEdgeTex { Width = BUFFER_WIDTH; Height = BUFFER_HEIGHT; Format = MFG_FORMAT; };
sampler MfgEdge { Texture = MfgEdgeTex; AddressU = CLAMP; AddressV = CLAMP; };
texture MfgSmallTexA { Width = BUFFER_WIDTH / 4; Height = BUFFER_HEIGHT / 4; Format = R16F; };
sampler MfgSmallA { Texture = MfgSmallTexA; AddressU = CLAMP; AddressV = CLAMP; };
texture MfgSmallTexB { Width = BUFFER_WIDTH / 4; Height = BUFFER_HEIGHT / 4; Format = R16F; };
sampler MfgSmallB { Texture = MfgSmallTexB; AddressU = CLAMP; AddressV = CLAMP; };

// Gerechnet wird mit Werten, die dem Auge nach gleichmäßig verteilt sind. SDR und HDR10 sind das schon, scRGB ist linear.
float3 Enc(float3 c)
{
#if BUFFER_COLOR_SPACE == 2
	return sign(c) * pow(abs(c) / 12.5, 1.0 / 2.4);
#else
	return c;
#endif
}
float3 Dec(float3 c)
{
#if BUFFER_COLOR_SPACE == 2
	return sign(c) * pow(abs(c), 2.4) * 12.5;
#else
	return c;
#endif
}
float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

float3 Src(float2 uv) { return Enc(tex2Dlod(ReShade::BackBuffer, float4(uv, 0, 0)).rgb); }
float SrcL(float2 uv) { return Luma(Src(uv)); }

// ---- 1. Kanten glätten
float4 PS_Edge(float4 pos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
	const float2 px = MFG_PX;
	const float3 c = Src(uv);
	if (Smooth <= 0.0) return float4(c, 0.0);
	const float m = Luma(c);
	const float n = SrcL(uv + float2(0, -px.y)), s = SrcL(uv + float2(0, px.y)), w = SrcL(uv + float2(-px.x, 0)), e = SrcL(uv + float2(px.x, 0));
	const float hi = max(m, max(max(n, s), max(w, e))), lo = min(m, min(min(n, s), min(w, e))), range = hi - lo;
	if (range < max(0.03, hi * 0.11)) return float4(c, 0.0);

	const float nw = SrcL(uv + float2(-px.x, -px.y)), ne = SrcL(uv + float2(px.x, -px.y)), sw = SrcL(uv + float2(-px.x, px.y)), se = SrcL(uv + float2(px.x, px.y));
	const float horz = abs(nw + sw - 2.0 * w) + 2.0 * abs(n + s - 2.0 * m) + abs(ne + se - 2.0 * e);
	const float vert = abs(nw + ne - 2.0 * n) + 2.0 * abs(w + e - 2.0 * m) + abs(sw + se - 2.0 * s);
	const bool flat = horz >= vert;      // die Kante verläuft waagerecht

	const float a = flat ? n : w, b = flat ? s : e;
	const float ga = abs(a - m), gb = abs(b - m);
	const float side = ga >= gb ? -1.0 : 1.0;
	const float grad = max(ga, gb), mid = 0.5 * ((ga >= gb ? a : b) + m);
	const float2 across = flat ? float2(0, px.y * side) : float2(px.x * side, 0);
	const float2 along = flat ? float2(px.x, 0) : float2(0, px.y);

	// Von hier aus in beide Richtungen, bis die Kante aufhört
	const float2 start = uv + across * 0.5;
	float da = 0.0, db = 0.0, la = 0.0, lb = 0.0;
	bool ea = false, eb = false;
	[loop]
	for (int i = 0; i < 12 && !(ea && eb); ++i)
	{
		const float step = i < 4 ? 1.0 : i < 8 ? 1.5 : i < 10 ? 3.0 : 6.0;
		if (!ea) { da += step; la = SrcL(start - along * da) - mid; ea = abs(la) >= grad * 0.25; }
		if (!eb) { db += step; lb = SrcL(start + along * db) - mid; eb = abs(lb) >= grad * 0.25; }
	}
	const float near = min(da, db), len = da + db;
	const bool good = ((da < db ? la : lb) < 0.0) != (m - mid < 0.0);      // nur auf der Seite, auf der die Stufe liegt
	const float edge = good ? 0.5 - near / len : 0.0;

	// Einzelne Punkte und dünne Linien
	const float avg = (2.0 * (n + s + w + e) + nw + ne + sw + se) / 12.0;
	const float dot1 = smoothstep(0.0, 1.0, saturate(abs(avg - m) / range));
	const float amount = max(edge, dot1 * dot1 * 0.5) * Smooth;
	return float4(Src(uv + across * amount), saturate(amount * 2.0));      // Alpha: wie stark geglättet wurde
}

// ---- Umkreis für die Klarheit, in Viertelgröße
float PS_Small(float4 pos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
	const float2 px = MFG_PX;
	return 0.25 * (Luma(tex2Dlod(MfgEdge, float4(uv + px * float2(-1, -1), 0, 0)).rgb) + Luma(tex2Dlod(MfgEdge, float4(uv + px * float2(1, -1), 0, 0)).rgb)
		+ Luma(tex2Dlod(MfgEdge, float4(uv + px * float2(-1, 1), 0, 0)).rgb) + Luma(tex2Dlod(MfgEdge, float4(uv + px * float2(1, 1), 0, 0)).rgb));
}
// Kantentreu: Was deutlich heller oder dunkler ist als hier, zählt kaum mit – sonst leuchtet es um harte Kanten
void Add(sampler t, float2 uv, float g, float here, inout float v, inout float sum)
{
	const float x = tex2Dlod(t, float4(uv, 0, 0)).x, k = g * exp(-(x - here) * (x - here) * 130.0);
	v += x * k; sum += k;
}
float Blur(sampler t, float2 uv, float2 d)
{
	const float here = tex2Dlod(t, float4(uv, 0, 0)).x;
	float v = here * 0.2, sum = 0.2;
	[unroll]
	for (int i = 1; i <= 4; ++i)
	{
		const float g = 0.2 * exp(-i * i / 8.0);
		Add(t, uv + d * i, g, here, v, sum);
		Add(t, uv - d * i, g, here, v, sum);
	}
	return v / sum;
}
float PS_BlurH(float4 pos : SV_Position, float2 uv : TEXCOORD) : SV_Target { return Blur(MfgSmallA, uv, float2(MFG_PX.x * 4.0, 0)); }
float PS_BlurV(float4 pos : SV_Position, float2 uv : TEXCOORD) : SV_Target { return Blur(MfgSmallB, uv, float2(0, MFG_PX.y * 4.0)); }

// ---- 2. und 3.
float4 PS_Final(float4 pos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
	const float2 px = MFG_PX;
	const float4 mid = tex2Dlod(MfgEdge, float4(uv, 0, 0));
	float3 c = mid.rgb;
	const float m = Luma(c);
	const float n = Luma(tex2Dlod(MfgEdge, float4(uv + float2(0, -px.y), 0, 0)).rgb), s = Luma(tex2Dlod(MfgEdge, float4(uv + float2(0, px.y), 0, 0)).rgb);
	const float w = Luma(tex2Dlod(MfgEdge, float4(uv + float2(-px.x, 0), 0, 0)).rgb), e = Luma(tex2Dlod(MfgEdge, float4(uv + float2(px.x, 0), 0, 0)).rgb);
	const float hi = max(m, max(max(n, s), max(w, e))), lo = min(m, min(min(n, s), min(w, e))), range = hi - lo;

	// Schärfe: wo eben geglättet wurde kaum, sonst kämen die Stufen zurück; in glatten Flächen (Rauschen, Farbverläufe) und an schon harten Kanten weniger, nie über die Nachbarn hinaus
	const float fine = m - 0.25 * (n + s + w + e);
	const float want = fine * Sharp * 1.8 * smoothstep(0.008, 0.045, range) * (1.0 - 0.85 * smoothstep(0.2, 0.6, range)) * (1.0 - 0.85 * mid.a);
	const float over = 0.008 + 0.05 * range * saturate(1.0 - 1.4 * range);
	float d = clamp(m + want, lo - over, hi + over) - m;

	// Klarheit: nur sanfte Unterschiede anheben, an harten Kanten entstünden sonst Säume
	const float wide = m - tex2Dlod(MfgSmallA, float4(uv, 0, 0)).x;
	d += wide * Clarity * 0.9 * smoothstep(0.002, 0.018, abs(wide)) * exp(-wide * wide * 110.0);
	c += d;

#if !MFG_HDR
	// Kontrast: S-Kurve um die Mitte, Schwarz und Weiß bleiben stehen
	const float l = saturate(Luma(c));
	const float k = l + Contrast * 1.2 * l * (1.0 - l) * (2.0 * l - 1.0);
	c *= (k + 0.001) / (l + 0.001);
#endif
	// Farbe: blasse Farben stärker als ohnehin kräftige
	const float grey = Luma(c), sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
	c = grey + (c - grey) * (1.0 + Vivid * 0.6 * saturate(1.0 - sat));

#if !MFG_HDR
	// Hauchfeines Rauschen gegen sichtbare Stufen in Farbverläufen
	const float r = frac(52.9829189 * frac(dot(pos.xy, float2(0.06711056, 0.00583715))));
	c = saturate(c + (r - 0.5) / 255.0);
#endif
	return float4(Dec(c), 1.0);
}

technique MFG_Bild < ui_label = "MFG Bild"; ui_tooltip = "Eigene Bildverbesserung ohne NVIDIA: Kanten, Schärfe, Klarheit, Farbe."; >
{
	pass { VertexShader = PostProcessVS; PixelShader = PS_Edge; RenderTarget = MfgEdgeTex; }
	pass { VertexShader = PostProcessVS; PixelShader = PS_Small; RenderTarget = MfgSmallTexA; }
	pass { VertexShader = PostProcessVS; PixelShader = PS_BlurH; RenderTarget = MfgSmallTexB; }
	pass { VertexShader = PostProcessVS; PixelShader = PS_BlurV; RenderTarget = MfgSmallTexA; }
	pass { VertexShader = PostProcessVS; PixelShader = PS_Final; }
}
