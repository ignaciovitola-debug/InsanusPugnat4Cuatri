// Sprite sin luces (como Sprite-Unlit-Default) que ademas muestra estados alterados del gladiador:
// - Petrificado: se pone gris piedra desde los pies hasta la altura _Petrify (0 = nada, 1 = todo el cuadro).
// - Tinte: lo tiñe de un color (verde del veneno) segun _TintAmount.
// Lo usan los poderes de las gorgonas (MonsterPowers).
Shader "Insanus Pugnat/Sprite Estado"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Petrify ("Petrificado (altura 0-1)", Range(0, 1)) = 0
        _PetrifyEdge ("Borde de la piedra", Range(0.001, 0.2)) = 0.03
        _StoneColor ("Color piedra", Color) = (0.72, 0.72, 0.74, 1)
        _Tint ("Tinte", Color) = (0.45, 1, 0.35, 1)
        _TintAmount ("Cantidad de tinte", Range(0, 1)) = 0
        _FlipX ("Espejado (1 normal, -1 espejado)", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _Petrify;
                float _PetrifyEdge;
                float4 _StoneColor;
                float4 _Tint;
                float _TintAmount;
                float _FlipX;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                // El SpriteRenderer espeja el sprite desde el shader (flipX), y este shader propio no lo recibe bien:
                // el espejado lo pasa MonsterPowers con _FlipX (1 = normal, -1 = espejado). Las estatuas usan escala -1.
                v.positionOS.x *= (_FlipX < 0 ? -1.0 : 1.0);
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;

                // Las hojas de animacion son de una sola fila: uv.y va de los pies (0) al borde de arriba (1).
                float lum = dot(c.rgb, float3(0.299, 0.587, 0.114));
                half3 stone = saturate(lum * 1.35 + 0.08) * _StoneColor.rgb;
                float stoneAmount = 1.0 - smoothstep(_Petrify - _PetrifyEdge, _Petrify, i.uv.y);
                stoneAmount *= step(0.0001, _Petrify);
                c.rgb = lerp(c.rgb, stone, stoneAmount);

                c.rgb = lerp(c.rgb, c.rgb * _Tint.rgb, _TintAmount);
                return c;
            }
            ENDHLSL
        }
    }
}
