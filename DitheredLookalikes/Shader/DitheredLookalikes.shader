Shader "Hidden/Astro/DitheredLookalikes"
{
    Properties
    {
        _DitheredLookalikesAverage ("Average light", Vector) = (1,1,1,0)
        _SwapCap ("Matcap", 2D) = "white" {}
        _SwapCapMask ("Matcap mask", 2D) = "white" {}
        _SwapCapColor ("Matcap tint", Color) = (1,1,1,1)
        _SwapCapBlend ("Replace, multiply, add, mask channel", Vector) = (1,0,0,0)
        _SwapReflectionTint ("Reflection tint", Color) = (1,1,1,1)
        _SwapChannels ("Metal, gloss and reflection channels", Vector) = (0,3,4,0)
        _SwapCapWeight ("Matcap strength", Float) = 0
        _SwapCube ("Reflection", Cube) = "" {}
        _SwapMetalMap ("Metallic map", 2D) = "white" {}
        _SwapMetal ("Metallic, gloss, map, max mip", Vector) = (0,0,0,0)
        _SwapDecode ("HDR decode", Vector) = (1,1,0,0)
        _SwapEmission ("Emission", 2D) = "black" {}
        _SwapEmissionColor ("Emission tint", Color) = (0,0,0,0)
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Float) = 0.01
        _Progress ("Full avatar coverage", Float) = 0
        _FullAvatar ("Full avatar", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON DITHEREDLOOKALIKES_KEEP
            #include "UnityCG.cginc"
            sampler2D _MainTex, _SwapCap, _SwapCapMask, _SwapMetalMap, _SwapEmission;
            samplerCUBE _SwapCube;
            float4 _SwapMetal, _SwapDecode, _SwapCapColor, _SwapEmissionColor;
            float _SwapCapWeight;
            float4 _SwapCapBlend, _SwapChannels, _SwapReflectionTint;

            float ReadMask(float4 sampleValue, float code)
            {
                int index = (int)(code < 0 ? -code - 1 : code);
                float value = index == 4 ? 1.0 : sampleValue[clamp(index, 0, 3)];
                return code < 0 ? 1.0 - value : value;
            }
            float4 _MainTex_ST, _Color;
            float4 _DitheredLookalikesAverage, _DitheredLookalikesCube[6];
            #include "Lighting.cginc"
            float _Cutoff, _Progress, _FullAvatar;

            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 lighting : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output vert(appdata_base v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normal = dot(v.normal,v.normal) > .0001 ? UnityObjectToWorldNormal(v.normal) : float3(0,0,0);
                o.lighting = _DitheredLookalikesAverage.rgb;
                if (_DitheredLookalikesAverage.w > 0 && dot(v.normal, v.normal) > .0001)
                {
                    float3 n = o.normal;
                    float3 w = n * n;
                    o.lighting = w.x * (n.x > 0 ? _DitheredLookalikesCube[0].rgb : _DitheredLookalikesCube[1].rgb)
                               + w.y * (n.y > 0 ? _DitheredLookalikesCube[2].rgb : _DitheredLookalikesCube[3].rgb)
                               + w.z * (n.z > 0 ? _DitheredLookalikesCube[4].rgb : _DitheredLookalikesCube[5].rgb);
                }
                return o;
            }

            float4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Both surfaces use the same screen-space noise and opposite tests.
                float threshold = frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(.06711056, .00583715))));
                if ((threshold < _Progress) != (_FullAvatar > .5)) discard;
                float4 c = tex2D(_MainTex, i.uv) * _Color;
                clip(c.a - _Cutoff);
                // Apply local light after matcaps, reflected color and emission.
                if ((_SwapMetal.x > 0 || _SwapCapWeight > 0) && dot(i.normal,i.normal) > .0001)
                {
                    float3 n = normalize(i.normal);
                    float3 view = normalize(UnityWorldSpaceViewDir(i.worldPos));
                    if (_SwapMetal.x > 0)
                    {
                        float metal = _SwapMetal.x;
                        float smoothness = _SwapMetal.y;
                        if (_SwapMetal.z > 0)
                        {
                            float4 maps = tex2D(_SwapMetalMap, i.uv);
                            metal *= ReadMask(maps, _SwapChannels.x) * ReadMask(maps, _SwapChannels.z);
                            smoothness *= ReadMask(maps, _SwapChannels.y);
                        }
                        float rough = 1 - saturate(smoothness);
                        float mip = rough * (1.7 - .7 * rough) * _SwapMetal.w;
                        float3 reflected = reflect(-view, n);
                        float3 env = DecodeHDR(texCUBElod(_SwapCube, float4(reflected, mip)), _SwapDecode);
                        float3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                        float grazing = pow(1 - saturate(dot(view, n)), 5);
                        float3 specular = env * lerp(albedo, 1.0, grazing) * (1 - .45 * rough);
                        c.rgb = lerp(c.rgb, specular * _SwapReflectionTint.rgb, saturate(metal));
                    }
                    if (_SwapCapWeight > 0)
                    {
                        float2 capUV = mul((float3x3)UNITY_MATRIX_V, n).xy * .495 + .5;
                        float3 finish = tex2D(_SwapCap, capUV).rgb * _SwapCapColor.rgb;
                        float weight = ReadMask(tex2D(_SwapCapMask, i.uv), _SwapCapBlend.w) * _SwapCapWeight;
                        c.rgb = lerp(c.rgb, finish, saturate(weight * _SwapCapBlend.x));
                        c.rgb *= lerp(1.0, finish, saturate(weight * _SwapCapBlend.y));
                        c.rgb += finish * weight * _SwapCapBlend.z;
                    }
                    c.rgb += tex2D(_SwapEmission, i.uv).rgb * _SwapEmissionColor.rgb;
                }
                return float4(DitherLighting(c.rgb, i.lighting, false), 1);
            }
            ENDCG
        }
    }
}
