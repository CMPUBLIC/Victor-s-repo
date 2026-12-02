// EcoWash - hangar environment (Built-in render pipeline).
// Base colour from vertex colours; vertex alpha < 1 marks emissive surfaces (lamps, windows, screens).
// A world-space triplanar wear texture breaks up flat steel and concrete.
Shader "EcoWash/Environment"
{
    Properties
    {
        _WearTex ("Wear (RGB tint, A height)", 2D) = "gray" {}
        _WearScale ("Wear Scale", Float) = 0.15
        _WearStrength ("Wear Strength", Range(0,1)) = 0.45
        _Metallic ("Metallic", Range(0,1)) = 0.35
        _Glossiness ("Smoothness", Range(0,1)) = 0.35
        _FloorGloss ("Floor Wet Gloss", Range(0,1)) = 0.42
        _EmissionBoost ("Emission Boost", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert nolightmap nodynlightmap nodirlightmap
        #pragma target 4.0

        sampler2D _WearTex;
        float _WearScale;
        half _WearStrength, _Metallic, _Glossiness, _FloorGloss, _EmissionBoost;

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
            float3 wNormal;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            #ifndef UNITY_COLORSPACE_GAMMA
            v.color.rgb = GammaToLinearSpace(v.color.rgb);
            #endif
            o.wNormal = UnityObjectToWorldNormal(v.normal);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.wNormal);
            float3 w = pow(abs(n), 4); w /= (w.x + w.y + w.z + 1e-5);
            float3 p = IN.worldPos * _WearScale;
            float4 wear = tex2D(_WearTex, p.zy) * w.x + tex2D(_WearTex, p.xz) * w.y + tex2D(_WearTex, p.xy) * w.z;
            float4 wear2 = tex2D(_WearTex, p.xz * 3.7 + 0.3) * w.y + tex2D(_WearTex, p.zy * 3.7) * w.x + tex2D(_WearTex, p.xy * 3.7) * w.z;

            float emissive = 1.0 - IN.color.a;
            float3 baseCol = IN.color.rgb;
            float grime = saturate((wear.a * 0.7 + wear2.a * 0.3) - 0.35) * _WearStrength;
            o.Albedo = baseCol * lerp(1.0, wear.rgb * 1.6, _WearStrength * 0.6) * (1.0 - grime * 0.6);

            float isFloor = saturate((n.y - 0.9) * 10.0) * step(IN.worldPos.y, 0.2);
            o.Metallic = lerp(_Metallic, 0.0, isFloor);
            o.Smoothness = lerp(_Glossiness * (1.0 - grime), _FloorGloss * saturate(1.2 - wear2.a), isFloor);
            o.Emission = baseCol * emissive * _EmissionBoost;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
