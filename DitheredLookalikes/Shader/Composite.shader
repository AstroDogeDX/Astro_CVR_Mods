Shader "Hidden/Astro/Composite"
{
    Properties
    {
        _DitheredLookalikesAverage ("Average light", Vector) = (1,1,1,0)
        _Progress ("Full avatar coverage", Float) = 0
        _FullAvatar ("Full avatar", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON DITHEREDLOOKALIKES_KEEP
            #include "UnityCG.cginc"

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_DitheredLookalikesColor);
            UNITY_DECLARE_SCREENSPACE_TEXTURE(_DitheredLookalikesDepth);
            float4 _DitheredLookalikesAverage;
            #include "Lighting.cginc"
            float _Progress, _FullAvatar;

            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output vert(appdata_base v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = float4(v.vertex.xy, 0.5, 1);
                o.uv = v.vertex.xy * float2(.5,-.5) + .5;
                return o;
            }

            float4 frag(Output i, out float depth : SV_Depth) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float threshold = frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(.06711056, .00583715))));
                if ((threshold < _Progress) != (_FullAvatar > .5)) discard;
                depth = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_DitheredLookalikesDepth, i.uv).r;
                // D3D11 uses reversed Z. Only composite pixels written by the model.
                if (depth <= 0) discard;
                float4 c = UNITY_SAMPLE_SCREENSPACE_TEXTURE(_DitheredLookalikesColor, i.uv);
                c.rgb = DitherLighting(c.rgb, _DitheredLookalikesAverage.rgb, true);
                return c;
            }
            ENDCG
        }
    }
}
