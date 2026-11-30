// Standalone prototype of ncho's LED eye behaviour, for fast iteration without rebuilding /
// relocking Poiyomi. Albedo + simple lighting + LED emission. The behaviour itself lives in
// ncho_eyes_core.cginc and is what gets ported into the Poiyomi module. See docs/ncho-eyes.md.
Shader "Exegesis/ncho LED Eyes (proto)"
{
    Properties
    {
        [Header(Surface)]
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Albedo Tint", Color) = (1,1,1,1)

        [Header(LED Emission)]
        [NoScaleOffset] _LedMap ("LED Map (baked)", 2D) = "black" {}
        [NoScaleOffset] _EmissionMask ("Emission Mask (optional)", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0.7187703, 0.57075465, 1, 1)
        _EmissionStrength ("Emission Strength", Float) = 1

        [Header(Inputs  driven by FX from VRCFT)]
        _NchoEyeLidL ("Eye Lid Left (v2/EyeLidLeft)", Range(0, 1)) = 0.75
        _NchoEyeLidR ("Eye Lid Right (v2/EyeLidRight)", Range(0, 1)) = 0.75
        _NchoEyeSquintL ("Eye Squint Left (v2/EyeSquintLeft)", Range(0, 1)) = 0
        _NchoEyeSquintR ("Eye Squint Right (v2/EyeSquintRight)", Range(0, 1)) = 0
        _NchoEyeX ("Gaze X (v2/EyeX)", Range(-1, 1)) = 0
        _NchoEyeY ("Gaze Y (v2/EyeY)", Range(-1, 1)) = 0
        [ToggleUI] _NchoEyeTrackingActive ("Eye Tracking Active", Float) = 1
        [ToggleUI] _NchoEyeGazeXEnable ("Gaze X Enabled (off = both chevrons lit)", Float) = 1
        [ToggleUI] _NchoEyeShadow ("Eyeshadow", Float) = 0

        [Header(Debug inputs  override the above when enabled)]
        [ToggleUI] _NchoEyeDbgOverride ("Use Debug Inputs", Float) = 0
        [ToggleUI] _NchoEyeDbgLinkEyes ("Link Eyes (Right follows Left)", Float) = 1
        _NchoEyeDbgLidL ("Lid Left", Range(0, 1)) = 0.75
        _NchoEyeDbgSquintL ("Squint Left", Range(0, 1)) = 0
        _NchoEyeDbgLidR ("Lid Right", Range(0, 1)) = 0.75
        _NchoEyeDbgSquintR ("Squint Right", Range(0, 1)) = 0
        _NchoEyeDbgX ("Gaze X", Range(-1, 1)) = 0
        _NchoEyeDbgY ("Gaze Y", Range(-1, 1)) = 0
        [ToggleUI] _NchoEyeDbgTrackingActive ("Tracking Active", Float) = 1
        [ToggleUI] _NchoEyeDbgGazeXEnable ("Gaze X Enabled", Float) = 1
        [ToggleUI] _NchoEyeDbgShadow ("Eyeshadow", Float) = 0
        // Chevron: red = ncho-left, blue = ncho-right, bright = front. Face Vertical: green = up.
        [Enum(Off,0,Chevron,1,Blink Off Frame,2,Face Vertical,3,Emission Level,4)] _DebugView ("Debug View", Float) = 0

        // Calibration: same settings and defaults as the Poi module; its help boxes (and
        // docs/ncho-eyes.md, Calibration) explain each one.
        [Header(Calibration  layout)]
        [ToggleUI] _NchoEyeSwapSides ("Swap Sides (off = texture-left half is ncho right)", Float) = 0
        [ToggleUI] _NchoEyeUpFlipTexL ("Flip Up Direction  texture-left half (ncho right)", Float) = 0
        [ToggleUI] _NchoEyeUpFlipTexR ("Flip Up Direction  texture-right half (ncho left)", Float) = 1
        [Header(Calibration  gaze)]
        _NchoEyeGazeXDeadzone ("Gaze X Deadzone", Range(0, 1)) = 0.55
        _NchoEyeGazeXRange ("Gaze X Range", Range(0, 1)) = 0.8
        [IntRange] _NchoEyeGazeXMaxPeel ("Gaze X Max Peel (rows)", Range(1, 3)) = 2
        _NchoEyeGazeYMaxShift ("Gaze Y Max Shift (texels)", Range(0, 16)) = 8
        _NchoEyeGazeYFullAtUp ("Gaze Y Range  Up", Range(0.05, 1)) = 0.375
        _NchoEyeGazeYFullAtDown ("Gaze Y Range  Down", Range(0.05, 1)) = 0.75
        _NchoEyeGazeYDeadzoneUp ("Gaze Y Deadzone  Up", Range(0, 0.5)) = 0.25
        _NchoEyeGazeYDeadzoneDown ("Gaze Y Deadzone  Down", Range(0, 0.5)) = 0.4
        _NchoEyeGazeYKeepVisible ("Gaze Y Keep Visible (texels)", Range(1, 16)) = 4
        [Header(Calibration  blink and squint)]
        _NchoEyeLidOpenAt ("Lid Open At", Range(0, 1)) = 0.5
        _NchoEyeLidClosedAt ("Lid Closed At", Range(0, 1)) = 0.1
        _NchoEyeLidWidenStart ("Lid Widen Start", Range(0, 1)) = 0.75
        _NchoEyeLidWidenFull ("Lid Widen Full", Range(0, 1)) = 1
        _NchoEyeSquintOn ("Squint On", Range(0, 1)) = 0.35
        _NchoEyeSquintFull ("Squint Full", Range(0, 1)) = 0.6
        _NchoEyeSquintMax ("Squint Max (fraction of closed)", Range(0, 1)) = 0.867
        _NchoEyeShadowLevel ("Eyeshadow Level", Range(0, 1)) = 0.094
        _NchoEyeShadowUpperTexels ("Eyeshadow Upper Height (texels)", Range(0, 16)) = 8
        _NchoEyeShadowLowerTexels ("Eyeshadow Lower Height (texels)", Range(0, 8)) = 2
        _NchoEyeShadowUpperWiden ("Eyeshadow Upper Widen Retract (texels)", Range(0, 16)) = 4
        _NchoEyeShadowLowerWiden ("Eyeshadow Lower Widen Retract (texels)", Range(0, 8)) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma target 4.5
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "ncho_eyes_core.cginc"

            sampler2D _MainTex; float4 _MainTex_ST;
            float4 _Color;
            Texture2D<float4> _LedMap; float4 _LedMap_TexelSize;
            sampler2D _EmissionMask;
            float4 _EmissionColor; float _EmissionStrength;

            float _NchoEyeLidL, _NchoEyeLidR, _NchoEyeSquintL, _NchoEyeSquintR, _NchoEyeX, _NchoEyeY, _NchoEyeTrackingActive, _NchoEyeGazeXEnable, _NchoEyeShadow;
            float _NchoEyeDbgOverride, _NchoEyeDbgLinkEyes, _NchoEyeDbgLidL, _NchoEyeDbgSquintL, _NchoEyeDbgLidR, _NchoEyeDbgSquintR, _NchoEyeDbgX, _NchoEyeDbgY, _NchoEyeDbgTrackingActive, _NchoEyeDbgGazeXEnable, _NchoEyeDbgShadow, _DebugView;
            float _NchoEyeGazeXRange, _NchoEyeGazeXMaxPeel, _NchoEyeLidWidenStart, _NchoEyeLidWidenFull, _NchoEyeShadowUpperWiden, _NchoEyeShadowLowerWiden;
            float _NchoEyeSwapSides, _NchoEyeUpFlipTexL, _NchoEyeUpFlipTexR, _NchoEyeGazeXDeadzone, _NchoEyeGazeYMaxShift, _NchoEyeGazeYFullAtUp, _NchoEyeGazeYFullAtDown, _NchoEyeGazeYDeadzoneUp, _NchoEyeGazeYDeadzoneDown, _NchoEyeGazeYKeepVisible;
            float _NchoEyeLidOpenAt, _NchoEyeLidClosedAt, _NchoEyeSquintOn, _NchoEyeSquintFull, _NchoEyeSquintMax, _NchoEyeShadowUpperTexels, _NchoEyeShadowLowerTexels, _NchoEyeShadowLevel;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 worldNormal : TEXCOORD1; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            NchoEyeInputs GatherInputs()
            {
                NchoEyeInputs i;
                if (_NchoEyeDbgOverride > 0.5)
                {
                    bool link = _NchoEyeDbgLinkEyes > 0.5;
                    i.lidL = _NchoEyeDbgLidL;  i.squintL = _NchoEyeDbgSquintL;
                    i.lidR = link ? _NchoEyeDbgLidL : _NchoEyeDbgLidR;
                    i.squintR = link ? _NchoEyeDbgSquintL : _NchoEyeDbgSquintR;
                    i.gazeX = _NchoEyeDbgX; i.gazeY = _NchoEyeDbgY;
                    i.trackingActive = _NchoEyeDbgTrackingActive;
                    i.gazeXEnable = _NchoEyeDbgGazeXEnable;
                    i.shadow = _NchoEyeDbgShadow;
                }
                else
                {
                    i.lidL = _NchoEyeLidL; i.lidR = _NchoEyeLidR;
                    i.squintL = _NchoEyeSquintL; i.squintR = _NchoEyeSquintR;
                    i.gazeX = _NchoEyeX; i.gazeY = _NchoEyeY;
                    i.trackingActive = _NchoEyeTrackingActive;
                    i.gazeXEnable = _NchoEyeGazeXEnable;
                    i.shadow = _NchoEyeShadow;
                }
                return i;
            }

            NchoEyeSettings GatherSettings()
            {
                NchoEyeSettings s;
                s.swapSides = _NchoEyeSwapSides; s.upFlipTexL = _NchoEyeUpFlipTexL; s.upFlipTexR = _NchoEyeUpFlipTexR;
                s.gazeXDeadzone = _NchoEyeGazeXDeadzone; s.gazeYMaxShift = _NchoEyeGazeYMaxShift; s.gazeYFullAtUp = _NchoEyeGazeYFullAtUp; s.gazeYFullAtDown = _NchoEyeGazeYFullAtDown; s.gazeYDeadzoneUp = _NchoEyeGazeYDeadzoneUp; s.gazeYDeadzoneDown = _NchoEyeGazeYDeadzoneDown; s.gazeYKeepVisible = _NchoEyeGazeYKeepVisible;
                s.lidOpenAt = _NchoEyeLidOpenAt; s.lidClosedAt = _NchoEyeLidClosedAt;
                s.gazeXRange = _NchoEyeGazeXRange; s.gazeXMaxPeel = _NchoEyeGazeXMaxPeel;
                s.lidWidenStart = _NchoEyeLidWidenStart; s.lidWidenFull = _NchoEyeLidWidenFull;
                s.shadowUpperWiden = _NchoEyeShadowUpperWiden; s.shadowLowerWiden = _NchoEyeShadowLowerWiden;
                s.squintOn = _NchoEyeSquintOn; s.squintFull = _NchoEyeSquintFull; s.squintMax = _NchoEyeSquintMax; s.shadowUpperTexels = _NchoEyeShadowUpperTexels; s.shadowLowerTexels = _NchoEyeShadowLowerTexels; s.shadowLevel = _NchoEyeShadowLevel;
                return s;
            }

            float4 frag(v2f IN) : SV_Target
            {
                float3 albedo = tex2D(_MainTex, TRANSFORM_TEX(IN.uv, _MainTex)).rgb * _Color.rgb;
                float3 n = normalize(IN.worldNormal);
                float3 light = _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz)) + ShadeSH9(float4(n, 1));
                float3 col = albedo * light;

                // Exact texel lookup: the LED grid must never filter or mip.
                int2 texel = clamp((int2)floor(frac(IN.uv) * _LedMap_TexelSize.zw), 0, (int2)_LedMap_TexelSize.zw - 1);
                NchoEyeSettings s = GatherSettings();
                NchoEyeInputs  i = GatherInputs();
                NchoEyeLed led = NchoEyeDecodeTexel(_LedMap.Load(int3(texel, 0)), s);

                float4 dbg = NchoEyeDebug((int)_DebugView, led, i, s, _LedMap);
                if (dbg.a > 0) return float4(dbg.rgb, 1);

                col += NchoEyeLevel(led, i, s, _LedMap) * _EmissionColor.rgb * _EmissionStrength * tex2D(_EmissionMask, IN.uv).r;

                return float4(col, 1);
            }
            ENDCG
        }
    }
    Fallback "VertexLit"
}
