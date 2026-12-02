// EcoWash - machine paint with a paintable grime layer (Built-in render pipeline).
//
//  * Base paint comes from the mesh's vertex colours (authored in Blender).
//  * _GrimeMask (R8, UV0) holds how much grime is left at each point: GrimeSurface
//    writes it from the CPU as the player cleans.
//  * The grime look (_GrimeTex) is sampled triplanar in object space so it has no UV seams;
//    its alpha is a height map used to make the grime recede organically.
//  * _BrushPos/_BrushRadius draw the aiming ring.
Shader "EcoWash/MachineGrime"
{
    Properties
    {
        _Tint ("Paint Tint", Color) = (1,1,1,1)
        _Metallic ("Paint Metallic", Range(0,1)) = 0.55
        _Glossiness ("Paint Smoothness", Range(0,1)) = 0.5

        _GrimeTex ("Grime Albedo (RGB) Height (A)", 2D) = "white" {}
        _GrimeMask ("Grime Mask (R)", 2D) = "black" {}
        _GrimeScale ("Grime Triplanar Scale", Float) = 0.4
        _GrimeSmoothness ("Grime Smoothness", Range(0,1)) = 0.2
        _EdgeSharpness ("Grime Edge Sharpness", Range(1,12)) = 4
        _Wetness ("Wetness", Range(0,1)) = 0

        _BrushPos ("Brush Position (object space)", Vector) = (0,0,0,0)
        _BrushRadius ("Brush Radius (object space)", Float) = 1
        _BrushColor ("Brush Colour", Color) = (0.2,0.9,1,1)
        _BrushOn ("Brush Visible", Range(0,1)) = 0
        _Scan ("Grime Scan Highlight", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert nolightmap nodynlightmap nodirlightmap
        #pragma target 4.0

        sampler2D _GrimeTex;
        sampler2D _GrimeMask;
        fixed4 _Tint;
        half _Metallic, _Glossiness, _GrimeSmoothness, _EdgeSharpness, _Wetness;
        float _GrimeScale;
        float4 _BrushPos;
        float _BrushRadius, _BrushOn, _Scan;
        fixed4 _BrushColor;

        struct Input
        {
            float2 uv_GrimeMask;
            float4 color : COLOR;
            float3 objPos;
            float3 objNormal;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            #ifndef UNITY_COLORSPACE_GAMMA
            v.color.rgb = GammaToLinearSpace(v.color.rgb);
            #endif
            o.objPos = v.vertex.xyz;
            o.objNormal = v.normal;
        }

        float4 Triplanar(float3 p, float3 n)
        {
            float3 w = pow(abs(n), 4);
            w /= (w.x + w.y + w.z + 1e-5);
            p *= _GrimeScale;
            return tex2D(_GrimeTex, p.zy) * w.x + tex2D(_GrimeTex, p.xz) * w.y + tex2D(_GrimeTex, p.xy) * w.z;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.objNormal);
            fixed3 paint = IN.color.rgb * _Tint.rgb;

            // subtle large-scale wear on the bare paint so clean metal is not flat
            float wear = Triplanar(IN.objPos * 0.37 + 11.3, n).a;
            paint *= lerp(0.82, 1.05, wear);

            float mask = tex2D(_GrimeMask, IN.uv_GrimeMask).r;
            float4 grime = Triplanar(IN.objPos, n);
            float cover = saturate((mask * 1.45 - (1.0 - grime.a)) * _EdgeSharpness);
            // a faint stain lingers right at the receding edge
            float stain = saturate(mask * 2.0) * (1.0 - cover) * 0.25;

            o.Albedo = lerp(paint * (1.0 - stain), grime.rgb, cover);
            o.Metallic = lerp(_Metallic, 0.0, cover);
            float wet = _Wetness * (1.0 - cover * 0.4);
            o.Smoothness = saturate(lerp(_Glossiness, _GrimeSmoothness, cover) + wet * 0.35);
            o.Albedo *= lerp(1.0, 0.85, wet * cover);

            // emissive red/amber sensor "eyes" from very saturated vertex colours
            float sat = max(IN.color.r, max(IN.color.g, IN.color.b)) - min(IN.color.r, min(IN.color.g, IN.color.b));
            o.Emission = (sat > 0.75 ? IN.color.rgb * 1.6 : 0) * (1.0 - cover);

            // grime scanner: remaining grime glows with a moving scan line
            float scanLine = 0.5 + 0.5 * sin(IN.objPos.y * 6.0 - _Time.y * 8.0);
            o.Emission += float3(1.0, 0.55, 0.1) * saturate(mask * 3.0) * _Scan * (0.35 + 0.65 * scanLine);

            // aiming ring
            float d = distance(IN.objPos, _BrushPos.xyz);
            float ring = saturate(1.0 - abs(d - _BrushRadius) / (_BrushRadius * 0.07 + 1e-4));
            float fill = saturate(1.0 - d / max(_BrushRadius, 1e-4)) * 0.12;
            o.Emission += _BrushColor.rgb * (ring * 0.9 + fill) * _BrushOn;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
