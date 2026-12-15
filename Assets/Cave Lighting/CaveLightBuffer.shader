Shader "Hidden/Cave Lighting/Light Buffer"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            Cull Off
            ZTest Always
            ZWrite Off

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            float4x4 _CaveLightViewProjection;
            float4 _BeamOrigin;
            float4 _BeamDirection;
            float4 _BeamParameters;
            float4 _BeamColor;

            struct VertexInput
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct VertexOutput
            {
                float4 vertex : SV_POSITION;
                float2 worldPosition : TEXCOORD0;
                float weight : TEXCOORD1;
            };

            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                output.vertex = mul(_CaveLightViewProjection, input.vertex);
                output.worldPosition = input.vertex.xy;
                output.weight = input.uv.x;
                return output;
            }

            half4 Fragment(VertexOutput input) : SV_Target
            {
                float2 offset = input.worldPosition - _BeamOrigin.xy;
                float distanceToLight = length(offset);
                float cosine = dot(offset, _BeamDirection.xy) / max(distanceToLight, 0.0001);
                float falloff = exp(-_BeamParameters.y * distanceToLight);
                falloff *= 1.0 - smoothstep(0.75, 1.0, distanceToLight / _BeamParameters.x);

                float angular;
                if (_BeamDirection.z > 0.5)
                {
                    // 岩壁向外半平面漫反射，传播越远，光越分散。
                    angular = saturate(cosine);
                    falloff /= 1.0 + 0.5 * distanceToLight * distanceToLight;
                }
                else
                {
                    float spill = smoothstep(_BeamParameters.z, _BeamParameters.w, cosine);
                    float hotspot = smoothstep(_BeamParameters.w, 1.0, cosine);
                    angular = 0.5 * spill + 0.5 * hotspot;
                }
                return half4(_BeamColor.rgb * angular * falloff * input.weight, 0.0);
            }
            ENDCG
        }
    }
}
