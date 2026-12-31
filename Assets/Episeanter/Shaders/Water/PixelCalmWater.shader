// Тёмная спокойная вода: почти однотонная гладь и тонкие прожилки ряби во все стороны.
// Цвет считается один раз на "пиксель" мировой сетки: клетки чёткие, а переходы между ними мягкие.
Shader "Episeanter/Pixel Calm Water"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise (4 channels, tileable)", 2D) = "gray" {}

        [Header(Palette)]
        _Color0 ("Deep",         Color) = (0.055, 0.145, 0.345, 1)
        _Color1 ("Body",         Color) = (0.090, 0.230, 0.490, 1)
        _RippleColor ("Ripple",  Color) = (0.180, 0.520, 0.660, 1)
        _GlintColor ("Glint",    Color) = (0.500, 0.730, 0.870, 1)

        [Header(Pixels)]
        _PixelDensity ("Pixels Per Unit", Float) = 16

        [Header(Tone)]
        _PatchContrast ("Patch Contrast", Range(0, 1)) = 0.6
        _HeightShade ("Wave Height Influence", Range(0, 1)) = 0.12
        _ToneSteps ("Tone Steps", Range(2, 24)) = 12

        [Header(Ripple)]
        _RippleAmount ("Amount", Range(0, 1)) = 0.5
        _RippleStrength ("Brightness", Range(0, 1)) = 0.55
        _RippleSize ("Strand Size", Range(0.3, 6)) = 2.4
        _RippleSpeed ("Speed", Range(0, 3)) = 0.6
        _RippleFps ("Animation Rate", Range(1, 60)) = 30
        _GlintAmount ("Glints", Range(0, 1)) = 0.35

        [Header(Depth)]
        _ClarityDepth ("Visible Depth", Range(0.05, 10)) = 2
        _Clarity ("Clarity At Surface", Range(0, 1)) = 0.7
        _UnderwaterTint ("Underwater Tint", Color) = (0.28, 0.66, 0.9, 1)
        _Refraction ("Refraction", Range(0, 0.5)) = 0.12

        [Header(Edge)]
        _EdgeColor ("Edge", Color) = (0.180, 0.530, 0.900, 1)
        _EdgeAmount ("Edge Brightness", Range(0, 1)) = 0.85
        _ContactDepth ("Contact Depth", Range(0, 0.5)) = 0.02
        _ObjectMaxHeight ("Max Object Height", Range(0, 5)) = 1.25
        _RingAmount ("Rings", Range(0, 1)) = 0.25
        _RingRadius ("Ring Radius", Range(0.1, 2)) = 0.65
        _RingSpeed ("Ring Speed", Range(0, 2)) = 0.3

        [Header(Trail Of Moving Objects)]
        _TrailColor ("Near Hull", Color) = (0.150, 0.480, 0.950, 1)
        _TrailFadeColor ("Far End", Color) = (0.080, 0.330, 0.740, 1)
        _TrailAmount ("Brightness", Range(0, 1)) = 0.9
        _TrailTear ("Tearing", Range(0, 1)) = 0.7

        [Header(Point And Spot Lights)]
        _LightAmount ("Brightness", Range(0, 2)) = 1
        _LightReach ("Reach", Range(0.05, 3)) = 0.6
        _LightSteps ("Steps", Range(2, 12)) = 5
        _LightRoughness ("Edge Roughness", Range(0, 1)) = 0.5

        [Header(Reflections. Need WaterReflection Component)]
        _ReflectionTint ("Tint", Color) = (0.300, 0.440, 0.660, 1)
        _ReflectionAmount ("Amount", Range(0, 1)) = 0.6
        _ReflectionWobble ("Wobble", Range(0, 1)) = 0.6

        // Имена ниже читает WaterWaves.cs, по ним качаются корабли.
        [Header(Waves)]
        _WaveHeight ("Height", Range(0, 3)) = 0.1
        _WaveLength ("Longest Wave", Range(1, 60)) = 9
        _WaveSteepness ("Steepness", Range(0, 1)) = 0.2
        _WaveSpeed ("Speed", Range(0, 3)) = 0.4
        _WindAngle ("Wind Angle", Range(0, 360)) = 60
        _WaveVariation ("Noise Variation", Range(0, 1)) = 1
        _WaveVariationScale ("Noise Patch Size (in waves)", Range(0.5, 10)) = 2.2

        [Header(Currents)]
        _DeepScale ("Size", Range(2, 60)) = 13
        _DeepSwirl ("Swirl", Range(0, 4)) = 2
        _DeepSpeed ("Speed", Range(0, 3)) = 0.6
    }

    SubShader
    {
        // Очередь прозрачных: воде нужны готовые глубина и картинка сцены.
        // В URP Asset должны быть включены Depth Texture и Opaque Texture.
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PixelCalmWater"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            // Время волн от WaterWaves: общее для сети и физики. Без него обычное.
            float4 _WaterClock;
            #define WATER_TIME (_WaterClock.y > 0.5 ? _WaterClock.x : _Time.y)

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color0, _Color1, _RippleColor, _GlintColor;
                float _PixelDensity;
                float _PatchContrast, _HeightShade, _ToneSteps;
                float _RippleAmount, _RippleStrength, _RippleSize, _RippleSpeed, _RippleFps, _GlintAmount;
                half4 _ReflectionTint;
                float _ReflectionAmount, _ReflectionWobble;
                half4 _UnderwaterTint, _EdgeColor, _TrailColor, _TrailFadeColor;
                float _TrailAmount, _TrailTear;
                float _LightAmount, _LightReach, _LightSteps, _LightRoughness;
                float _ClarityDepth, _Clarity, _Refraction;
                float _EdgeAmount, _ContactDepth, _ObjectMaxHeight, _RingAmount, _RingRadius, _RingSpeed;
                float _WaveHeight, _WaveLength, _WaveSteepness, _WaveSpeed, _WindAngle;
                float _WaveVariation, _WaveVariationScale;
                float _DeepScale, _DeepSwirl, _DeepSpeed;
            CBUFFER_END

            // Заполняет WaterFoamExclusion: мир -> единичный куб вокруг объекта без кромки.
            #define MAX_FOAM_EXCLUSIONS 16
            float4x4 _WaterFoamExclusionBoxes[MAX_FOAM_EXCLUSIONS];
            int _WaterFoamExclusionCount;

            // Запечённый бесшовный шум: четыре независимых поля, примерно 0..1.
            // Единица p - одна ячейка шума, узор повторяется через 32 ячейки.
            #define NOISE_PERIOD 32.0
            float4 Noise(float2 p)
            {
                return SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, p / NOISE_PERIOD, 0);
            }

            // ---------- Волны ----------
            // CurrentField и WaveOffset повторяет WaterWaves.cs. Менять вместе.
            float CurrentField(float2 p)
            {
                float2 q = p / max(_DeepScale, 0.01);
                float t = WATER_TIME * _DeepSpeed * 0.03;
                float2 warp = Noise(q + float2(t, -t)).xy - 0.5;
                float field = Noise(q * 1.4 + warp * _DeepSwirl + float2(-t, t) + 11.3).z;
                return smoothstep(0.2, 0.8, field);
            }

            #define WAVE_COUNT 6
            static const float WaveLengths[WAVE_COUNT] = { 1.0, 0.71, 0.47, 0.33, 0.22, 0.15 };
            static const float WaveAngles[WAVE_COUNT]  = { 0.0, 0.62, -0.48, 1.15, -1.05, 0.30 };
            static const float WavePhases[WAVE_COUNT]  = { 0.0, 1.7, 4.1, 2.6, 5.3, 0.9 };
            #define WAVE_LENGTH_SUM 2.88

            float3 WaveOffset(float2 p, float current)
            {
                float longest = max(_WaveLength, 0.01);
                float ka = TWO_PI * _WaveHeight / (longest * WAVE_LENGTH_SUM);
                float baseAngle = radians(_WindAngle);

                float2 np = p / (longest * _WaveVariationScale);
                float drift = WATER_TIME * _WaveSpeed * 0.04;
                float2 bend = Noise(np + drift).xy - 0.5;
                float2 bent = p + bend * longest * _WaveVariationScale * 0.5 * _WaveVariation;
                float weather = lerp(1.0, lerp(0.8, 1.35, current), _WaveVariation);

                float2 gp = np * 1.3;
                float4 groupsA = Noise(gp + float2(drift, 9.7));
                float4 groupsB = Noise(gp + float2(17.3, -drift));
                float groups[WAVE_COUNT] = { groupsA.x, groupsA.y, groupsA.z, groupsA.w, groupsB.x, groupsB.y };

                float3 offset = 0;
                for (int i = 0; i < WAVE_COUNT; i++)
                {
                    float k = TWO_PI / (longest * WaveLengths[i]);
                    float angle = baseAngle + WaveAngles[i];
                    float2 dir = float2(cos(angle), sin(angle));
                    float phase = k * dot(dir, bent) - sqrt(9.81 * k) * _WaveSpeed * WATER_TIME + WavePhases[i];
                    float s, c;
                    sincos(phase, s, c);

                    float amplitude = weather * lerp(1.0, lerp(0.45, 1.8, smoothstep(0.25, 0.75, groups[i])), _WaveVariation);
                    float pinch = min(1.0, 1.25 / amplitude);
                    offset.y += s * amplitude * ka / k;
                    offset.xz += dir * c * amplitude * pinch * _WaveSteepness / (k * WAVE_COUNT);
                }

                offset.xz *= saturate(_WaveHeight * 10.0);
                return offset;
            }

            // ---------- Рябь ----------
            // Линия проходит там, где два встречных слоя шума равны. Шум одинаков по всем осям,
            // поэтому прожилки изгибаются в любую сторону, а слои медленно их переплетают.
            float StrandField(float2 q, float time)
            {
                q += (Noise(q * 0.7 + time * 0.03).zw - 0.5) * 0.5;
                float a = Noise(q + float2(time, time * 0.6) * 0.09).x;
                float b = Noise(q.yx * 1.1 + float2(-time * 0.8, time) * 0.08 + 7.3).y;
                return a - b;
            }

            // Яркость прожилки. Деление на наклон держит толщину около пикселя, край мягкий.
            float Strand(float2 p, float texel, float size, float time)
            {
                float2 q = p / size;
                float e = texel / size;
                float f = StrandField(q, time);
                float2 slope = float2(StrandField(q + float2(e, 0), time), StrandField(q + float2(0, e), time)) - f;
                float steep = length(slope);
                // На пологих местах шума линия сворачивается в петли, там её гасим.
                return saturate(1.15 - abs(f) / max(steep, 0.0001)) * smoothstep(0.35, 0.9, steep / e);
            }

            // ---------- След ----------
            // Маску рисует WaterWakeField. Без него размер области нулевой и следа нет.
            TEXTURE2D(_WaterWakeTrail);
            float4 _WaterWakeRect; // xz начала, 1 / размер, размер текселя

            // 1 у борта, к концу линии 0.
            float TrailAt(float2 positionXZ)
            {
                float2 uv = (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_WaterWakeTrail, sampler_LinearClamp, uv, 0).x;
            }

            // ---------- Свет ----------
            // Сумма пятен от точечных источников и прожекторов. У каждого свои ступени,
            // rough рвёт их края: -0.5..0.5.
            half3 LightPools(float3 positionWS, float2 screenUV, float rough)
            {
                half3 pools = 0;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    // Имя inputData нужно макросу LIGHT_LOOP_BEGIN.
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light light = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                        float power = Max3(light.color.r, light.color.g, light.color.b);
                        // Свет из-под воды поверхность не подсвечивает.
                        float energy = power * light.distanceAttenuation * light.shadowAttenuation * step(0.0, light.direction.y);
                        // Обратный квадрат слишком острый: сжимаем, чтобы вышло ровное пятно, а не точка.
                        float lit = 1.0 - exp(-energy * _LightReach);
                        lit += rough * _LightRoughness * 0.3 * saturate(lit * 6.0);
                        lit = floor(saturate(lit) * _LightSteps + 0.5) / _LightSteps;
                        pools += light.color / max(power, 0.0001) * lit;
                    LIGHT_LOOP_END
                #endif
                return pools;
            }

            float2 WorldToScreenUV(float3 positionWS)
            {
                return ComputeNormalizedDeviceCoordinates(positionWS, UNITY_MATRIX_VP);
            }

            // ---------- Отражения ----------
            // Рисует WaterReflection. Без него w нулевой и отражений нет.
            TEXTURE2D(_WaterReflection);
            float4 _WaterReflectionView; // положение камеры, для которой снято отражение, 1 - включено

            // rgb - отражённая сцена, a - есть ли там что-нибудь.
            half4 ReflectionAt(float3 positionWS)
            {
                float3 other = _WorldSpaceCameraPos - _WaterReflectionView.xyz;
                if (_WaterReflectionView.w < 0.5 || dot(other, other) > 0.01)
                    return 0;
                float2 uv = WorldToScreenUV(positionWS);
                if (any(uv <= 0.0) || any(uv >= 1.0))
                    return 0;
                // Камера отражения снимает мир перевёрнутым по горизонтали.
                uv.x = 1.0 - uv.x;
                half4 reflection = SAMPLE_TEXTURE2D_LOD(_WaterReflection, sampler_LinearClamp, uv, 0);
                return half4(reflection.rgb / max(reflection.a, 0.01), step(0.5, reflection.a));
            }

            // ---------- Сцена под водой ----------
            // Через мировую позицию, поэтому работает и в орто, и в перспективе.
            float3 ScenePosition(float2 uv)
            {
                float depth = LoadSceneDepth(uint2(saturate(uv) * (_ScaledScreenParams.xy - 1.0)));
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
            }

            // ---------- Кромка ----------
            bool IsExcluded(float3 positionWS)
            {
                int count = min(_WaterFoamExclusionCount, MAX_FOAM_EXCLUSIONS);
                for (int i = 0; i < count; i++)
                {
                    float3 local = abs(mul(_WaterFoamExclusionBoxes[i], float4(positionWS, 1.0)).xyz);
                    if (all(local <= 0.5))
                        return true;
                }
                return false;
            }

            // Объект касается воды в этой точке её поверхности.
            bool ObjectAt(float3 waterPosition)
            {
                float2 uv = WorldToScreenUV(waterPosition);
                if (any(uv <= 0.0) || any(uv >= 1.0))
                    return false;
                float3 scene = ScenePosition(uv);
                float height = scene.y - waterPosition.y;
                [branch]
                if (height <= -_ContactDepth || height >= _ObjectMaxHeight)
                    return false;
                return !IsExcluded(scene);
            }

            // Есть ли объект на окружности вокруг точки.
            bool ObjectOnCircle(float3 center, float radius, int count)
            {
                [loop]
                for (int i = 0; i < count; i++)
                {
                    float s, c;
                    sincos((i + 0.5) * TWO_PI / count, s, c);
                    [branch]
                    if (ObjectAt(center + float3(c, 0, s) * radius))
                        return true;
                }
                return false;
            }

            // Кольцо толщиной в пиксель: на этом радиусе объект уже есть, а на пиксель ближе ещё нет.
            bool Ring(float3 center, float radius, float texel)
            {
                // Вложенные if вместо &&: HLSL считает обе части && всегда.
                bool ring = ObjectOnCircle(center, radius, 16);
                [branch]
                if (ring)
                    ring = !ObjectOnCircle(center, radius - texel, 16);
                return ring;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 restWS : TEXCOORD0; // позиция до смещения волной
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 rest = TransformObjectToWorld(input.positionOS.xyz);
                output.restWS = rest;
                output.positionCS = TransformWorldToHClip(rest + WaveOffset(rest.xz, CurrentField(rest.xz)));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Всё ниже считается в центре пикселя мировой сетки.
                float density = max(_PixelDensity, 0.01);
                float2 p = (floor(input.restWS.xz * density) + 0.5) / density;
                float texel = 1.0 / density;

                // Рябь живёт кадрами, как спрайтовая анимация.
                float time = floor(WATER_TIME * _RippleFps) / _RippleFps * _RippleSpeed;

                // --- Тон: широкие пятна, ступени настолько мелкие, что граница почти не видна ---
                float current = CurrentField(p);
                float3 offset = WaveOffset(p, current);
                float height = offset.y / max(_WaveHeight, 0.001);
                float2 swell = Noise(p * 0.7 + float2(time, -time) * 0.1).xy - 0.5;
                float shade = 0.5 + (current - 0.5) * _PatchContrast + height * _HeightShade + swell.x * 0.35;
                shade = floor(saturate(shade) * _ToneSteps + 0.5) / _ToneSteps;
                half3 color = lerp(_Color0.rgb, _Color1.rgb, shade);

                // --- Глубина: дно и затопленное видны мягкими ступенями и тонут в цвете воды ---
                float3 positionWS = float3(p.x, input.restWS.y, p.y) + offset;
                float2 uv = WorldToScreenUV(positionWS);
                float waterDepth = positionWS.y - ScenePosition(uv).y;
                // Центр клетки закрыт объектом: берём то, что под самим фрагментом.
                if (waterDepth < 0.0)
                {
                    uv = input.positionCS.xy / _ScaledScreenParams.xy;
                    waterDepth = max(positionWS.y - ScenePosition(uv).y, 0.0);
                }

                // Зыбь сдвигает картинку дна. У берега сдвиг гаснет, а то, что над водой, не берём.
                float2 bend = swell * _Refraction * saturate(waterDepth * 2.0);
                float2 bentUV = WorldToScreenUV(positionWS + float3(bend.x, 0, bend.y));
                float bentDepth = positionWS.y - ScenePosition(bentUV).y;
                if (bentDepth > 0.0)
                {
                    uv = bentUV;
                    waterDepth = bentDepth;
                }

                #define DEPTH_STEPS 14.0
                float visible = saturate(1.0 - waterDepth / _ClarityDepth + swell.y * 0.12);
                visible *= step(waterDepth, _ClarityDepth);
                visible = ceil(visible * DEPTH_STEPS - 0.5) / DEPTH_STEPS * _Clarity;
                half3 under = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_LinearClamp, uv, 0).rgb;
                color = lerp(color, under * _UnderwaterTint.rgb, visible);

                // --- Отражение: строки пикселей ездят вбок вразнобой, местами рвутся ---
                [branch]
                if (_ReflectionAmount > 0.0 && _WaterReflectionView.w > 0.5)
                {
                    float2 sway = Noise(float2(p.x * 0.6, p.y * 3.2) + float2(time * 0.35, -time * 0.9)).xy - 0.5;
                    // Сдвиг на целые пиксели, чтобы картинка осталась пиксельной.
                    float2 shift = round(sway * float2(1.0, 0.6) * _ReflectionWobble * density) * texel;
                    half4 reflection = ReflectionAt(float3(p.x + shift.x, input.restWS.y, p.y + shift.y));
                    float torn = Noise(float2(p.x * 1.1, p.y * 4.5) + float2(-time * 0.3, time * 0.8) + 61.9).z;
                    float mirror = reflection.a * _ReflectionAmount * lerp(1.0, 0.45, smoothstep(0.55, 0.62, torn));
                    color = lerp(color, reflection.rgb * _ReflectionTint.rgb, mirror);
                }

                // --- Рябь: крупные и мелкие прожилки, местами гаснут совсем ---
                float2 drift = float2(time, -time * 0.7) * 0.05;
                float4 gust = Noise(p * 0.45 + drift);
                float4 tear = Noise(p * 1.7 - drift * 2.0 + 19.1);
                float cover = lerp(0.85, 0.25, _RippleAmount);
                float large = Strand(p, texel, _RippleSize, time) * smoothstep(cover - 0.15, cover + 0.2, gust.z);
                float small = Strand(p + 31.7, texel, _RippleSize * 0.55, time) * smoothstep(cover - 0.1, cover + 0.2, gust.w);
                // Мелкий шум рвёт прожилки на обрывки и отдельные точки.
                float crumbs = smoothstep(0.35, 0.65, Noise(p * 4.3 + drift * 3.0 + 3.7).x);
                float strand = max(large * smoothstep(0.38, 0.62, tear.x), small * 0.7 * smoothstep(0.42, 0.66, tear.y));
                strand *= lerp(0.25, 1.0, crumbs);
                // Размытые бирюзовые пятна вокруг прожилок.
                float haze = smoothstep(0.5, 0.85, gust.z * 0.5 + tear.z * 0.5) * 0.3 * _RippleAmount;
                float ripple = floor(max(strand, haze) * _RippleStrength * 20.0 + 0.5) / 20.0;
                color = lerp(color, _RippleColor.rgb, ripple);

                // --- Блики: светлые точки на самых ярких прожилках ---
                float sparkle = Noise(p * 3.1 + float2(time, -time * 0.7) * 0.3).z;
                float glint = strand * smoothstep(0.0, 0.12, sparkle - (1.0 - _GlintAmount * 0.8));
                color = lerp(color, _GlintColor.rgb, glint * 0.8);

                // --- След: свежая линия сплошная, старая рвётся на пиксели и гаснет ---
                // Мелкий шум сдвигает чтение на пиксель-другой, и ровный край становится рваным.
                float2 fray = (Noise(p * 5.3 + 23.1).zw - 0.5) * 5.0 * texel * _TrailTear;
                float trail = TrailAt(positionWS.xz + fray);
                [branch]
                if (trail > 0.01)
                {
                    float rip = Noise(p * 3.7 + 41.3).x * 0.6 + Noise(p * 9.0 + 13.7).y * 0.4;
                    float body = saturate((trail * 1.5 - rip * _TrailTear) * 4.0);
                    body = floor(body * (0.35 + 0.65 * trail) * 10.0 + 0.5) / 10.0;
                    color = lerp(color, lerp(_TrailFadeColor.rgb, _TrailColor.rgb, trail), body * _TrailAmount);
                }

                // --- Кромка: свечение вплотную к объекту, за три пикселя сходит на нет ---
                // Вдали от объектов хватает грубой проверки, вся остальная работа только рядом.
                float reach = max(_RingRadius, texel * 3.0);
                bool near = ObjectOnCircle(positionWS, reach, 10);
                [branch]
                if (!near)
                    near = ObjectOnCircle(positionWS, reach * 0.45, 6);
                [branch]
                if (near)
                {
                    // Два кольца в противофазе расходятся и рвутся на куски, пока не исчезнут.
                    float gap = Noise(p * 1.9 + 5.7).y;
                    float lag = Noise(p * 0.25 + 2.9).x;
                    for (int i = 0; i < 2; i++)
                    {
                        float phase = frac(WATER_TIME * _RingSpeed + lag + i * 0.5);
                        phase = floor(phase * 12.0) / 12.0;
                        float radius = lerp(texel * 3.0, reach, phase);
                        [branch]
                        if (gap > lerp(0.3, 0.75, phase))
                        {
                            if (Ring(positionWS, radius, texel))
                                color = lerp(color, _EdgeColor.rgb, _RingAmount * (1.0 - phase));
                        }
                    }

                    bool edge = ObjectOnCircle(positionWS, texel, 8);
                    [branch]
                    if (!edge)
                        edge = ObjectAt(positionWS);
                    float glow = edge ? 1.0 : 0.0;
                    [branch]
                    if (!edge)
                    {
                        if (ObjectOnCircle(positionWS, texel * 2.0, 8))
                            glow = 0.5;
                        else if (ObjectOnCircle(positionWS, texel * 3.0, 12))
                            glow = 0.2;
                    }
                    color = lerp(color, _EdgeColor.rgb, glow * _EdgeAmount);
                }

                // --- Свет: вода светлеет и берёт оттенок источника, прожилки ловят его сильнее ---
                float rough = Noise(p * 3.3 + float2(time, -time) * 0.15 + 51.7).w * 0.6 + Noise(p * 8.7 + 33.1).x * 0.4 - 0.5;
                half3 pools = LightPools(positionWS, WorldToScreenUV(positionWS), rough) * _LightAmount;
                // Дно под водой уже освещено самой сценой, второй раз его почти не трогаем.
                pools *= 1.0 - visible * 0.6;
                // Свет вытесняет собственную синеву воды, иначе тёплый фонарь даёт сиреневую муть.
                half3 water = color * (1.0 - 0.45 * saturate(Max3(pools.r, pools.g, pools.b)));
                color = water + pools * (color * 1.2 + 0.11 + strand * 0.3);

                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
