// Haze over the city (GDD §14.14): fog that thins with height, glows toward the sun, and closes the horizon so
// the world never ends in a hard edge. A full-screen pass before post-processing (LookSetup adds it to every
// renderer); StealAndRun.UI.Daylight sets the globals for the time of day.
Shader "Hidden/StealAndRun/HeightFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "HeightFog"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _SRFogColor;     // rgb: the haze
            float4 _SRFogSunColor;  // rgb: the haze looking toward the sun, a: how tight that glow is
            float4 _SRFogParams;    // x: density per metre at the base height, y: falloff per metre of height, z: base height, w: most the haze may cover (0..1)
            float4 _SRFogSunDir;    // xyz: direction to the sun, w: share of the haze laid over the sky

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 colour = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                if (_SRFogParams.x <= 0.0) return colour;

                float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = raw <= 0.000001;
                float depth = raw;
            #else
                bool sky = raw >= 0.999999;
                float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
            #endif
                float3 world = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 ray = world - _WorldSpaceCameraPos;
                float distance = length(ray);
                float3 dir = ray / max(distance, 0.0001);
                if (sky) distance = 8000.0;

                // Density falls off with height as exp(-k h). Along a straight ray that has a closed form.
                float k = max(_SRFogParams.y, 0.00001);
                // The sky is read as if from street level, so the horizon closes into the haze from any height and
                // meets the sky's own ground half (which Daylight paints in the haze's colour) without a seam.
                float height = sky ? 0.0 : clamp(_WorldSpaceCameraPos.y - _SRFogParams.z, -50.0, 2000.0);
                float atCamera = _SRFogParams.x * exp(-k * height);
                float t = clamp(k * dir.y * distance, -30.0, 30.0);
                float along = abs(t) < 0.001 ? 1.0 : (1.0 - exp(-t)) / t;
                float thickness = atCamera * distance * along;
                float fog = 1.0 - exp(-thickness);
                fog = sky ? fog * _SRFogSunDir.w : min(fog, _SRFogParams.w);

                float toSun = saturate(dot(dir, normalize(_SRFogSunDir.xyz)));
                float3 haze = lerp(_SRFogColor.rgb, _SRFogSunColor.rgb, pow(toSun, max(_SRFogSunColor.a, 1.0)));
                colour.rgb = lerp(colour.rgb, haze, saturate(fog));
                return colour;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
