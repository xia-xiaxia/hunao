Shader "Map Editor/Waterway Color"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _EdgeDistance ("Edge Distance", 2D) = "white" {}
        [HideInInspector] _MaskChannel ("Mask Channel", Float) = -1
        [HideInInspector] _SmoothEdges ("Smooth Edges", Float) = 1
        [HideInInspector] _DistanceMode ("Distance Mode", Float) = 1
        [HideInInspector] _MapSize ("Map Size", Vector) = (1, 1, 0, 0)
        [HideInInspector] _WaterColor ("Water Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _SoilColor ("Soil Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _WallColor ("Wall Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _SpecialWaterColor ("Special Water Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _EdgeDistance;
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _MaskChannel;
            float _SmoothEdges;
            float _DistanceMode;
            float4 _MapSize;
            half4 _Color;
            half4 _WaterColor;
            half4 _SoilColor;
            half4 _WallColor;
            half4 _SpecialWaterColor;

            struct VertexInput
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct VertexOutput
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            float Coverage(float encodedDistance)
            {
                if (_SmoothEdges < 0.5)
                    return step(0.5, encodedDistance);

                // 用屏幕像素内的距离变化估算覆盖率，缩放时仍保持约一个像素的过渡。
                float maxWidth = _DistanceMode > 0.5 ? 0.0625 : 0.5;
                float halfWidth = clamp(0.5 * fwidth(encodedDistance), 0.001, maxWidth);
                return smoothstep(0.5 - halfWidth, 0.5 + halfWidth, encodedDistance);
            }

            float2 TextureUV(float2 mapUV)
            {
                float2 uv = mapUV;
                if (_MaskChannel > -0.5 && _MaskChannel < 0.5)
                    uv *= _MapSize.xy;
                return TRANSFORM_TEX(uv, _MainTex);
            }

            half4 Fragment(VertexOutput input) : SV_Target
            {
                // 水面及未烘焙遮罩的旧材质，继续使用原有纹理和颜色。
                if (_MaskChannel > -1.5 && _MaskChannel < -0.5)
                    return tex2D(_MainTex, TextureUV(input.uv)) * _Color;

                float3 distanceSample = tex2D(_EdgeDistance, input.uv).rgb;
                if (_MaskChannel < -0.5)
                {
                    // 编辑器预览在一次绘制中按场景顺序叠加四层颜色。
                    half4 color = lerp(_WaterColor, _SoilColor, Coverage(distanceSample.r));
                    color = lerp(color, _WallColor, Coverage(distanceSample.g));
                    return lerp(color, _SpecialWaterColor, Coverage(distanceSample.b));
                }

                float encodedDistance = _MaskChannel < 0.5 ? distanceSample.r
                    : _MaskChannel < 1.5 ? distanceSample.g : distanceSample.b;
                half4 result = tex2D(_MainTex, TextureUV(input.uv)) * _Color;
                result.a *= Coverage(encodedDistance);
                return result;
            }
            ENDCG
        }
    }
}
