// Стилизованный пиксельный океан.
// Геометрия движется плавно (Gerstner), а цвет, пена и блики считаются
// один раз на "пиксель" мировой сетки, поэтому внутри клетки нет градиентов.
Shader "Episeanter/Pixel Ocean"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise (4 channels, tileable)", 2D) = "gray" {}

        [Header(Palette)]
        _Color0 ("Deep",        Color) = (0.043, 0.165, 0.290, 1)
        _Color1 ("Dark Body",   Color) = (0.051, 0.263, 0.400, 1)
        _Color2 ("Body",        Color) = (0.059, 0.361, 0.478, 1)
        _Color3 ("Light Body",  Color) = (0.122, 0.651, 0.627, 1)
        _Color4 ("Crest Glow",  Color) = (0.373, 0.890, 0.753, 1)
        _FoamColor      ("Foam",        Color) = (0.949, 0.969, 0.910, 1)
        _FoamShadeColor ("Foam Shade",  Color) = (0.640, 0.890, 0.840, 1)
        _LightTint ("Sun Color Influence", Range(0, 1)) = 0.25

        [Header(Pixels)]
        _PixelDensity ("Pixels Per Unit", Float) = 16
        _Dither ("Band Dithering", Range(0, 1)) = 0

        [Header(Waves)]
        _WaveHeight ("Height", Range(0, 3)) = 0.45
        _WaveLength ("Longest Wave", Range(1, 60)) = 9
        _WaveSteepness ("Steepness", Range(0, 1)) = 0.75
        _WaveSpeed ("Speed", Range(0, 3)) = 0.6
        _WindAngle ("Wind Angle", Range(0, 360)) = 60
        _WaveVariation ("Noise Variation", Range(0, 1)) = 1
        _WaveVariationScale ("Noise Patch Size (in waves)", Range(0.5, 10)) = 2.2

        [Header(Shading)]
        _Brightness ("Brightness", Range(-1, 1)) = 0
        _HeightShade ("Height Influence", Range(0, 2)) = 0.75
        _SlopeShade ("Slope Glow", Range(0, 2)) = 0.6
        _ShallowDepth ("Shallow Depth", Range(0.01, 10)) = 1.5
        _ShallowAlpha ("Shallow Opacity", Range(0, 1)) = 0.85

        [Header(Deep Layer)]
        _DeepColor0 ("Abyss",         Color) = (0.035, 0.075, 0.215, 1)
        _DeepColor1 ("Deep Current",  Color) = (0.043, 0.165, 0.290, 1)
        _DeepColor2 ("Current",       Color) = (0.050, 0.270, 0.400, 1)
        _DeepColor3 ("Bright Current", Color) = (0.070, 0.400, 0.480, 1)
        _DeepLineColor ("Lines And Caustics", Color) = (0.120, 0.560, 0.600, 1)
        _DeepVisibility ("Visibility", Range(0, 1)) = 1
        _DeepScale ("Current Size", Range(2, 60)) = 13
        _DeepSwirl ("Swirl", Range(0, 4)) = 2.4
        _DeepSpeed ("Flow Speed", Range(0, 3)) = 1
        _DeepParallax ("Depth Offset", Range(0, 5)) = 1.5
        _DeepRefraction ("Refraction By Waves", Range(0, 3)) = 0.8
        _DeepLines ("Contour Lines", Range(0, 1)) = 0.4
        _DeepCaustics ("Caustics", Range(0, 1)) = 0.5

        [Header(Crest Foam)]
        _FoamThreshold ("Threshold", Range(0, 1)) = 0.35
        _FoamAmount ("Amount", Range(0, 1)) = 0.45
        _FoamScale ("Pattern Scale", Float) = 1.3

        [Header(Object Foam)]
        _ObjectFoamWidth ("Width", Range(0, 2)) = 0.35
        _ObjectFoamDepth ("Contact Depth", Range(0, 1)) = 0.15
        _ObjectFoamMaxHeight ("Max Object Height", Range(0, 5)) = 1.25

        [Header(Wake Of Moving Objects)]
        _WakeHeight ("Wave Height", Range(0, 3)) = 1
        _WakeShade ("Wave Color", Range(0, 4)) = 2.4
        _WakeFoam ("Foam Amount", Range(0, 1)) = 0.65

        [Header(Glints)]
        _GlintAmount ("Amount", Range(0, 1)) = 0.45
        _GlintFps ("Blink Rate", Range(1, 30)) = 6
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PixelOcean"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            // Время волн от WaterWaves: общее для сети и физики. Без него обычное.
            float4 _WaterClock;
            #define WATER_TIME (_WaterClock.y > 0.5 ? _WaterClock.x : _Time.y)

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color0, _Color1, _Color2, _Color3, _Color4;
                half4 _FoamColor, _FoamShadeColor;
                float _LightTint;
                float _PixelDensity, _Dither;
                float _WaveHeight, _WaveLength, _WaveSteepness, _WaveSpeed, _WindAngle;
                float _WaveVariation, _WaveVariationScale;
                float _Brightness, _HeightShade, _SlopeShade, _ShallowDepth, _ShallowAlpha;
                half4 _DeepColor0, _DeepColor1, _DeepColor2, _DeepColor3, _DeepLineColor;
                float _DeepVisibility, _DeepScale, _DeepSwirl, _DeepSpeed, _DeepParallax, _DeepRefraction;
                float _DeepLines, _DeepCaustics;
                float _FoamThreshold, _FoamAmount, _FoamScale;
                float _ObjectFoamWidth, _ObjectFoamDepth, _ObjectFoamMaxHeight;
                float _WakeHeight, _WakeShade, _WakeFoam;
                float _GlintAmount, _GlintFps;
            CBUFFER_END

            // Заполняет WaterFoamExclusion: мир -> единичный куб вокруг объекта.
            #define MAX_FOAM_EXCLUSIONS 16
            float4x4 _WaterFoamExclusionBoxes[MAX_FOAM_EXCLUSIONS];
            int _WaterFoamExclusionCount;

            // ---------- Шум ----------
            float2 Hash22(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.xx + q.yz) * q.zy);
            }

            // Запечённый бесшовный шум: четыре независимых поля, примерно 0..1.
            // Единица p - одна ячейка шума, узор повторяется через 32 ячейки.
            #define NOISE_PERIOD 32.0
            float4 Noise(float2 p)
            {
                return SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, p / NOISE_PERIOD, 0);
            }

            // ---------- Течения ----------
            // Общее поле для двух слоёв: снизу оно рисуется как течения,
            // сверху решает, где волны выше. Шум искривлён шумом, отсюда завитки.
            float CurrentField(float2 p)
            {
                float2 q = p / max(_DeepScale, 0.01);
                float t = WATER_TIME * _DeepSpeed * 0.03;
                float2 warp = Noise(q + float2(t, -t)).xy - 0.5;
                float field = Noise(q * 1.4 + warp * _DeepSwirl + float2(-t, t) + 11.3).z;
                return smoothstep(0.2, 0.8, field);
            }

            // ---------- Волны ----------
            // Эту функцию повторяет WaterWaves.cs, по нему качаются корабли. Менять вместе.
            #define WAVE_COUNT 6
            static const float WaveLengths[WAVE_COUNT] = { 1.0, 0.71, 0.47, 0.33, 0.22, 0.15 };
            static const float WaveAngles[WAVE_COUNT]  = { 0.0, 0.62, -0.48, 1.15, -1.05, 0.30 };
            static const float WavePhases[WAVE_COUNT]  = { 0.0, 1.7, 4.1, 2.6, 5.3, 0.9 };
            #define WAVE_LENGTH_SUM 2.88

            struct Wave
            {
                float3 offset;
                float3 normal;
                float height; // -1..1
                float fold;   // -1..1, положительное там, где волна сжимается
            };

            Wave EvaluateWaves(float2 p)
            {
                Wave wave;
                wave.offset = 0;
                float2 slope = 0;
                float fold = 0;

                float longest = max(_WaveLength, 0.01);
                // Амплитуда пропорциональна длине, поэтому k*a у всех волн одинаковое.
                float ka = TWO_PI * _WaveHeight / (longest * WAVE_LENGTH_SUM);
                float baseAngle = radians(_WindAngle);

                // Шум крупнее самих волн, поэтому форма остаётся плавной,
                // а сумма синусов перестаёт складываться в один и тот же узор.
                float2 np = p / (longest * _WaveVariationScale);
                float drift = WATER_TIME * _WaveSpeed * 0.04;
                float2 bend = Noise(np + drift).xy - 0.5;
                // Изгиб фронтов: каждая волна читает фазу из искривлённой точки.
                float2 bent = p + bend * longest * _WaveVariationScale * 0.5 * _WaveVariation;
                // Волны растут из течений нижнего слоя.
                float weather = lerp(1.0, lerp(0.8, 1.35, CurrentField(p)), _WaveVariation);

                // Сила каждой волны: своё поле на волну, шесть полей за два чтения.
                float2 gp = np * 1.3;
                float4 groupsA = Noise(gp + float2(drift, 9.7));
                float4 groupsB = Noise(gp + float2(17.3, -drift));
                float groups[WAVE_COUNT] = { groupsA.x, groupsA.y, groupsA.z, groupsA.w, groupsB.x, groupsB.y };

                for (int i = 0; i < WAVE_COUNT; i++)
                {
                    float k = TWO_PI / (longest * WaveLengths[i]);
                    float angle = baseAngle + WaveAngles[i];
                    float2 dir = float2(cos(angle), sin(angle));
                    float phase = k * dot(dir, bent) - sqrt(9.81 * k) * _WaveSpeed * WATER_TIME + WavePhases[i];
                    float s, c;
                    sincos(phase, s, c);

                    // Каждая волна живёт своими группами: где-то сильнее, где-то почти гаснет.
                    float amplitude = weather * lerp(1.0, lerp(0.45, 1.8, smoothstep(0.25, 0.75, groups[i])), _WaveVariation);
                    // Снос ограничен, иначе сильные гребни вывернутся петлёй.
                    float pinch = min(1.0, 1.25 / amplitude);
                    s *= amplitude;
                    c *= amplitude;

                    wave.offset.y += s * ka / k;
                    wave.offset.xz += dir * c * pinch * _WaveSteepness / (k * WAVE_COUNT);
                    slope += dir * c * ka;
                    fold += s / WAVE_COUNT;
                }

                // Без высоты нет и горизонтального сноса.
                wave.offset.xz *= saturate(_WaveHeight * 10.0);
                wave.normal = normalize(float3(-slope.x, max(1.0 - _WaveSteepness * fold, 0.1), -slope.y));
                wave.height = wave.offset.y / max(_WaveHeight, 0.001);
                wave.fold = fold;
                return wave;
            }

            // Расстояние до границы ячейки: 0 на кружеве пены.
            float VoronoiEdge(float2 p, float time)
            {
                float2 cell = floor(p);
                float2 local = p - cell;
                float f1 = 8.0;
                float f2 = 8.0;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 g = float2(x, y);
                        float2 o = 0.5 + 0.4 * sin(time + TWO_PI * Hash22(cell + g));
                        float d = length(g + o - local);
                        if (d < f1) { f2 = f1; f1 = d; }
                        else if (d < f2) { f2 = d; }
                    }
                }
                return f2 - f1;
            }

            float Bayer4(float2 pixel)
            {
                static const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                uint2 i = uint2(int2(pixel) & 3);
                return (m[i.y * 4 + i.x] + 0.5) / 16.0 - 0.5;
            }

            // ---------- След движущихся объектов ----------
            // Текстуры считает WaterWakeField. Без него размер области нулевой и следа нет.
            TEXTURE2D(_WaterWakeWaves);
            TEXTURE2D(_WaterWakeFoam);
            TEXTURE2D(_WakeFootprint);
            float4 _WaterWakeRect; // xz начала, 1 / размер, размер текселя

            float WakeHeight(float2 positionXZ)
            {
                float2 uv = (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
                float2 border = min(uv, 1.0 - uv);
                if (_WaterWakeRect.z <= 0.0 || min(border.x, border.y) <= 0.0)
                    return 0.0;
                float4 waves = SAMPLE_TEXTURE2D_LOD(_WaterWakeWaves, sampler_LinearClamp, uv, 0);
                float height = (waves.x + waves.z) * _WakeHeight;
                // Внутри корпуса вода не поднимается, иначе она вылезет сквозь палубу.
                float hull = saturate(SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv, 0).w * 10.0);
                return height > 0.0 ? height * (1.0 - hull) : height;
            }

            // Есть ли корпус рядом с вершиной. Радиус чуть меньше клетки сетки воды.
            float HullNear(float2 positionXZ)
            {
                float2 uv = (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                float r = 0.4 * _WaterWakeRect.z;
                float hull = SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv, 0).w;
                hull = max(hull, SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv + float2(r, r), 0).w);
                hull = max(hull, SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv + float2(-r, r), 0).w);
                hull = max(hull, SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv + float2(r, -r), 0).w);
                hull = max(hull, SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv + float2(-r, -r), 0).w);
                return saturate(hull * 10.0);
            }

            float WakeFoam(float2 positionXZ)
            {
                float2 uv = (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_WaterWakeFoam, sampler_LinearClamp, uv, 0).x;
            }

            // ---------- Глубина сцены ----------
            // Через мировую позицию, поэтому работает и в орто, и в перспективе.
            float3 ScenePosition(float2 uv)
            {
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
            }

            float2 WorldToScreenUV(float3 positionWS)
            {
                return ComputeNormalizedDeviceCoordinates(positionWS, UNITY_MATRIX_VP);
            }

            bool IsFoamExcluded(float3 positionWS)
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

            // 1 - объект касается воды в этой точке её поверхности.
            float ObjectAt(float3 waterPosition)
            {
                float2 uv = WorldToScreenUV(waterPosition);
                if (any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                float3 scene = ScenePosition(uv);
                float height = scene.y - waterPosition.y;
                if (height < -_ObjectFoamDepth || height > _ObjectFoamMaxHeight)
                    return 0.0;
                return IsFoamExcluded(scene) ? 0.0 : 1.0;
            }

            // 1 вплотную к объекту, 0.5 на внешнем кольце, 0 дальше.
            float ObjectFoam(float3 center)
            {
                if (_ObjectFoamWidth <= 0.0)
                    return 0.0;

                float nearRing = ObjectAt(center);
                float farRing = 0.0;
                for (int i = 0; i < 8; i++)
                {
                    float s, c;
                    sincos(i * (TWO_PI / 8.0), s, c);
                    float3 dir = float3(c, 0, s) * _ObjectFoamWidth;
                    nearRing = max(nearRing, ObjectAt(center + dir * 0.4));
                    farRing = max(farRing, ObjectAt(center + dir));
                }
                return max(nearRing, farRing * 0.5);
            }

            // ---------- Нижний слой ----------
            half3 DeepLayer(float2 p, float density)
            {
                p = (floor(p * density) + 0.5) / density;
                float field = CurrentField(p);

                float level = field * 4.0;
                int band = (int)min(level, 3.0);
                half3 palette[4] = { _DeepColor0.rgb, _DeepColor1.rgb, _DeepColor2.rgb, _DeepColor3.rgb };
                half3 color = palette[band];

                // Чернильный контур на границах ступеней: толщина гуляет, местами рвётся.
                float border = round(clamp(level, 1.0, 3.0));
                float brush = Noise(p * 0.55 + 12.5).w;
                float contour = step(abs(level - border), 0.14 * saturate(brush * 2.5 - 1.5 + _DeepLines));

                // Каустика: изогнутая сетка, видна пятнами и только на светлых течениях.
                float2 bend = Noise(p * 0.8 + 3.1).xy - 0.5;
                float net = VoronoiEdge(p * 0.6 + bend * 1.6, WATER_TIME * 0.5 * _DeepSpeed);
                float patches = saturate(Noise(p * 0.35 - WATER_TIME * 0.05 * _DeepSpeed).z * 3.0 - 1.2);
                float caustic = step(net, 0.2 * _DeepCaustics * patches * saturate(field * 2.0 - 0.7));
                // Нулевая ширина не должна оставлять случайных точек.
                contour *= step(0.02, brush * 2.5 - 1.5 + _DeepLines);
                caustic *= step(0.05, _DeepCaustics * patches * saturate(field * 2.0 - 0.7));

                return lerp(color, _DeepLineColor.rgb, max(contour, caustic));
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
                float3 positionWS = rest + EvaluateWaves(rest.xz).offset;
                float height = positionWS.y - rest.y;
                float wakeHeight = WakeHeight(positionWS.xz);
                // Возле корпуса гребни ниже, чтобы треугольники воды не заезжали на палубу.
                float hull = HullNear(positionWS.xz);
                height *= height > 0.0 ? 1.0 - hull * 0.5 : 1.0;
                wakeHeight *= wakeHeight > 0.0 ? 1.0 - hull : 1.0;
                positionWS.y = rest.y + height + wakeHeight;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Всё ниже считается в центре пикселя мировой сетки.
                float density = max(_PixelDensity, 0.01);
                float2 pixel = floor(input.restWS.xz * density);
                float2 p = (pixel + 0.5) / density;

                Wave wave = EvaluateWaves(p);
                float3 positionWS = float3(p.x, input.restWS.y, p.y) + wave.offset;

                // --- След объектов ложится поверх обычных волн ---
                float wake = WakeHeight(positionWS.xz);
                float wakeStep = max(_WaterWakeRect.w, 0.01);
                float2 wakeSlope = float2(
                    WakeHeight(positionWS.xz + float2(wakeStep, 0)) - wake,
                    WakeHeight(positionWS.xz + float2(0, wakeStep)) - wake) / wakeStep;
                float wakeFoam = WakeFoam(positionWS.xz);
                positionWS.y += wake;
                wave.normal = normalize(wave.normal - float3(wakeSlope.x, 0, wakeSlope.y));

                float3 viewDir = GetWorldSpaceNormalizeViewDir(positionWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));

                // --- Глубина воды ---
                // Если центр клетки закрыт объектом, берём глубину под самим фрагментом.
                float waterDepth = positionWS.y - ScenePosition(WorldToScreenUV(positionWS)).y;
                if (waterDepth < 0.0)
                    waterDepth = positionWS.y - ScenePosition(input.positionCS.xy / _ScaledScreenParams.xy).y;
                float shallow = saturate(1.0 - waterDepth / _ShallowDepth);

                // --- Ступенчатый цвет ---
                // Склон, повёрнутый от солнца, "просвечивает", как гребень в SoT.
                float2 sunDir = normalize(light.direction.xz + 1e-4);
                float glow = -dot(wave.normal.xz, sunDir) * saturate(wave.height * 0.5 + 0.5);
                float wobble = Noise(p * 0.9 + WATER_TIME * 0.15).w - 0.5;

                float shade = 0.36 + _Brightness
                    + wave.height * _HeightShade * (1.0 - shallow * 0.6)
                    + glow * _SlopeShade
                    + wobble * 0.18
                    + shallow * 0.6
                    + clamp(wake * _WakeShade, -0.35, 0.6);
                shade -= step(light.shadowAttenuation, 0.5) * 0.25;
                shade += Bayer4(pixel) * _Dither * 0.2;

                int band = (int)clamp(floor(shade * 5.0), 0.0, 4.0);
                half3 palette[5] = { _Color0.rgb, _Color1.rgb, _Color2.rgb, _Color3.rgb, _Color4.rgb };
                half3 color = palette[band];
                float shallowStep = floor(shallow * 3.0 + 0.5) / 3.0;

                // --- Нижний слой просвечивает в низинах, гребни его закрывают ---
                static const float seeThrough[5] = { 1.0, 0.7, 0.3, 0.0, 0.0 };
                float deepAmount = seeThrough[band] * _DeepVisibility * (1.0 - shallowStep);
                // Слой дорогой: не считаем его под гребнями и когда он выключен.
                [branch]
                if (deepAmount > 0.001)
                {
                    float2 deepOffset = -viewDir.xz / max(viewDir.y, 0.25) * _DeepParallax
                                        + wave.normal.xz * _DeepRefraction;
                    color = lerp(color, DeepLayer(p + deepOffset, density), deepAmount);
                }
                float alpha = lerp(1.0, _ShallowAlpha, shallowStep);

                // --- Пена: кружево Вороного, ширину линий задаёт маска ---
                float edge = VoronoiEdge(p * _FoamScale + wobble * 0.6, WATER_TIME * 0.6);
                float crest = saturate((wave.fold - _FoamThreshold) / max(1.0 - _FoamThreshold, 0.01));
                // Потолок оставляет в пене дырки даже на самых крутых гребнях.
                float foam = min(crest * 1.2, 0.7) * _FoamAmount;
                float objectFoam = ObjectFoam(positionWS);
                // Внутреннее кольцо плотное, внешнее рвётся по рисунку.
                foam = max(foam, objectFoam > 0.75 ? 0.5 : objectFoam * 0.3);

                float foamShade = step(edge, foam * 1.5) * step(0.02, foam);
                float foamCore = step(edge, foam) * step(0.02, foam);

                // Пена следа: свежая плотная, старая рвётся клочьями и редеет до кружева.
                [branch]
                if (wakeFoam > 0.02)
                {
                    float4 tear = Noise(p * 1.4);
                    float body = saturate(wakeFoam * 1.45 - tear.z) * _WakeFoam;
                    float wakeEdge = VoronoiEdge(p * _FoamScale * 1.3 + (tear.xy - 0.5) * 3.0, WATER_TIME * 0.6);
                    foamShade = max(foamShade, step(wakeEdge, body * 1.5) * step(0.02, body));
                    foamCore = max(foamCore, step(wakeEdge, body) * step(0.02, body));
                }

                color = lerp(color, _FoamShadeColor.rgb, foamShade);
                color = lerp(color, _FoamColor.rgb, foamCore);

                // --- Блики: короткие штрихи, вспыхивающие кадрами ---
                float2 dash = floor(pixel / float2(3.0, 1.0));
                float frame = floor(WATER_TIME * _GlintFps + Hash22(dash).y * 8.0);
                float random = Hash22(dash + frame * 17.0).x;
                float3 halfDir = normalize(light.direction + viewDir);
                float sun = saturate((dot(wave.normal, halfDir) - 0.9) * 10.0);
                float glint = step(1.0 - _GlintAmount * 0.12 * sun * sun, random) * light.shadowAttenuation;
                color = lerp(color, _FoamColor.rgb, step(0.5, glint));

                alpha = max(alpha, max(foamShade, step(0.5, glint)));

                half3 sunColor = light.color / max(Max3(light.color.r, light.color.g, light.color.b), 0.001);
                color *= lerp(half3(1, 1, 1), sunColor, _LightTint);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
