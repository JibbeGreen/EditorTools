// Ghost preview for the Level Editor window: flat translucent colour with a little fake lighting so shapes read.
Shader "Hidden/Greeny/LevelEditorGhost"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.8, 1, 0.4)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float shade = 0.55 + 0.45 * abs(dot(normalize(i.normal), normalize(float3(0.4, 0.8, 0.3))));
                return fixed4(_Color.rgb * shade, _Color.a);
            }
            ENDCG
        }
    }
}
