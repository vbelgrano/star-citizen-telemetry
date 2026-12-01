// Holograma de nave: pasada 0 = superficies sombreadas que tapan lo de detrás, pasada 1 = aristas.
// Está en Resources para que entre en las builds. Se dibuja con CommandBuffer, sin cámara.
Shader "Hidden/SCTelemetry/ShipHolo"
{
    Properties
    {
        _Fill ("Fill", Color) = (0.015, 0.09, 0.14, 0.94)
        _Lit ("Lit", Color) = (0.08, 0.42, 0.58, 1)
        _Rim ("Rim", Color) = (0.35, 0.85, 1, 1)
        _Line ("Line", Color) = (0.3, 0.82, 1, 0.55)
    }
    SubShader
    {
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        CGINCLUDE
        #include "UnityCG.cginc"
        fixed4 _Fill, _Lit, _Rim, _Line;
        ENDCG

        Pass
        {
            ZWrite On
            Blend Off
            Offset 1, 1
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            struct v2f { float4 pos : SV_POSITION; float3 view : TEXCOORD0; };

            v2f vert (float4 v : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v);
                o.view = UnityObjectToViewPos(v.xyz);
                return o;
            }

            // La normal de cada cara sale de las derivadas: no depende de cómo venga orientada la malla.
            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(cross(ddx(i.view), ddy(i.view)));
                if (n.z < 0) n = -n; // hacia la cámara (proyección ortográfica: mira por z)
                float light = saturate(dot(n, normalize(float3(-0.35, 0.8, 0.5))));
                float rim = pow(1 - saturate(n.z), 3);
                float3 color = lerp(_Fill.rgb, _Lit.rgb, light);
                color = lerp(color, _Rim.rgb, rim * 0.55);
                return fixed4(color, _Fill.a);
            }
            ENDCG
        }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return _Line; }
            ENDCG
        }
    }
}
