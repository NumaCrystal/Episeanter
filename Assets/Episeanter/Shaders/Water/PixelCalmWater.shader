// Тёмная спокойная вода: почти однотонная гладь и тонкие прожилки ряби, плывущие одним потоком.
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

        // Корабли цвет не меняют, только неподвижные гриды с WaterWakeSource.
        [Header(Color Near Static Grids)]
        _ShoreColorNear ("Near", Color) = (0.160, 0.500, 0.620, 1)
        _ShoreColorMiddle ("Middle", Color) = (0.095, 0.320, 0.550, 1)
        _ShoreColorAmount ("Amount", Range(0, 1)) = 0.85
        _ShoreColorDistance ("Distance (tiles)", Range(1, 300)) = 60
        // 1 - цвет меняется ровно, больше - основная перемена у берега, а дальше долгий слабый хвост.
        _ShoreColorFalloff ("Falloff", Range(1, 8)) = 4
        _ShoreColorSteps ("Steps", Range(2, 48)) = 24
        // Общее для всех полос у берега. 0 - полосы точно повторяют углы тайлов.
        _ShoreRounding ("Rounding (tiles)", Range(0, 3)) = 1
        _ShoreColorNoise ("Edge Roughness", Range(0, 1)) = 0.5

        // Свои цвета для светлой воды у берега: обычные голубые на ней не видны. Переход к ним плавный.
        [Header(Ripple Foam And Edge Near Static Grids)]
        _ShoreRippleColor ("Ripple", Color) = (0.800, 0.920, 0.970, 1)
        _ShoreGlintColor ("Glint", Color) = (0.950, 0.990, 1.000, 1)
        _ShoreFoamColor ("Foam", Color) = (0.860, 0.930, 0.970, 1)
        _ShoreFoamAmount ("Foam Brightness", Range(0, 1)) = 0.85
        _ShoreEdgeColor ("Edge", Color) = (0.930, 0.980, 1.000, 1)
        _ShoreEdgeAmount ("Edge Brightness", Range(0, 1)) = 0.95
        _LightWaterContrast ("Amount", Range(0, 1)) = 1

        // Полоса у самого берега, между лазурью и цветом отмели. Идёт от любого тайла, и торчащего, и затопленного.
        [Header(Shallow Band)]
        _ShallowColor ("Color", Color) = (0.240, 0.680, 0.820, 1)
        _ShallowAmount ("Amount", Range(0, 1)) = 0.8
        _ShallowDistance ("Distance (tiles)", Range(0.25, 20)) = 2.5

        // Пляж: под водой лежит тайл статичного грида. Если тайл торчит из воды, этого эффекта нет.
        [Header(Clear Water Over Sunken Tiles)]
        _ClearColor ("Color", Color) = (0.300, 0.800, 0.960, 1)
        _ClearAmount ("Amount", Range(0, 1)) = 1
        _Clearness ("Transparency", Range(0, 1)) = 0.85
        _ClearDistance ("Distance (tiles)", Range(0, 10)) = 0.8
        _ClearDepth ("Max Tile Depth", Range(0.5, 20)) = 5

        [Header(Ripple)]
        _RippleAmount ("Amount", Range(0, 1)) = 0.7
        _RippleStrength ("Brightness", Range(0, 1)) = 0.55
        _RippleSize ("Strand Size", Range(0.3, 6)) = 1.9
        _RippleSpeed ("Speed", Range(0, 3)) = 0.6
        _RippleFps ("Animation Rate", Range(1, 60)) = 30
        _GlintAmount ("Glints", Range(0, 1)) = 0.35

        // Направление общее с волнами: Wind Angle ниже.
        [Header(Flow)]
        _FlowOrder ("Order", Range(0, 1)) = 0.8
        _FlowSpeed ("Speed", Range(0, 4)) = 0.9
        _FlowBend ("Bend", Range(0, 6)) = 2.5
        _FlowPush ("Push By Waves And Ripple", Range(0, 2)) = 1
        _FlowChange ("Pattern Change Rate", Range(0, 3)) = 1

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

        [Header(Waves From Moving Objects)]
        _WakeHeight ("Height", Range(0, 2)) = 0.25
        _WakeShade ("Ripple Visibility", Range(0, 3)) = 1
        _WakeDistort ("Distortion", Range(0, 3)) = 0.8

        // Сколько пена живёт и как расползается, задаёт WaterWakeField.
        [Header(Foam Of Moving Objects)]
        _FoamColor ("Color", Color) = (0.560, 0.800, 0.930, 1)
        _FoamAmount ("Brightness", Range(0, 1)) = 0.6
        _FoamHoles ("Holes", Range(0, 1)) = 0.8

        [Header(Point And Spot Lights)]
        _LightAmount ("Brightness", Range(0, 2)) = 1
        _LightReach ("Reach", Range(0.05, 3)) = 0.6
        _LightSteps ("Steps", Range(2, 12)) = 5
        _LightRoughness ("Edge Roughness", Range(0, 1)) = 0.5

        // Падают от главного света сцены, если у него включены тени.
        [Header(Shadows)]
        _ShadowTint ("Tint", Color) = (0.350, 0.430, 0.620, 1)
        _ShadowAmount ("Amount", Range(0, 1)) = 0.8
        // Борта низкие, и честная тень вышла бы в пару пикселей. Это прибавка к её длине, в юнитах.
        _ShadowLength ("Extra Length", Range(0, 2)) = 0.45
        _ShadowWobble ("Wobble", Range(0, 1)) = 0.4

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

        // Картинке нужны WaterWakeField на воде и WaterWakeSource на гриде. Физика находит статичные гриды сама.
        _ShoreCalm ("Calm Near Static Grids", Range(0, 1)) = 1
        _ShoreDistance ("Calm Distance", Range(0.5, 6)) = 2.5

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

        HLSLINCLUDE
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
                half4 _ShoreColorNear, _ShoreColorMiddle;
                float _ShoreColorAmount, _ShoreColorDistance, _ShoreColorFalloff, _ShoreColorSteps, _ShoreColorNoise, _ShoreRounding;
                half4 _ShallowColor, _ClearColor, _ShoreRippleColor, _ShoreGlintColor, _ShoreFoamColor;
                half4 _ShoreEdgeColor;
                float _ShoreFoamAmount, _ShoreEdgeAmount;
                float _ShallowAmount, _ShallowDistance;
                float _ClearAmount, _Clearness, _ClearDistance, _ClearDepth;
                float _PixelDensity;
                float _PatchContrast, _HeightShade, _ToneSteps;
                float _RippleAmount, _RippleStrength, _RippleSize, _RippleSpeed, _RippleFps, _GlintAmount, _LightWaterContrast;
                float _WakeHeight, _WakeShade, _WakeDistort, _ShoreCalm, _ShoreDistance;
                half4 _FoamColor;
                float _FoamAmount, _FoamHoles;
                float _FlowOrder, _FlowSpeed, _FlowBend, _FlowPush, _FlowChange;
                half4 _ShadowTint;
                float _ShadowAmount, _ShadowLength, _ShadowWobble;
                half4 _ReflectionTint;
                float _ReflectionAmount, _ReflectionWobble;
                half4 _UnderwaterTint, _EdgeColor;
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
            // Координаты вдоль и поперёк общего потока. Вдоль всё вытянуто и сносится в одну сторону,
            // поперёк линии тока плавно изгибаются. При нулевом порядке это обычные координаты.
            float FlowStretch()
            {
                return lerp(1.0, 3.5, _FlowOrder);
            }

            // height - высота волны в этой точке, -1..1.
            // tilt - наклон воды от проходящих объектов, он раздвигает линии тока.
            float2 FlowCoords(float2 p, float height, float2 tilt, float time)
            {
                float s, c;
                sincos(radians(_WindAngle), s, c);
                float2 flow = float2(dot(p, float2(c, s)), dot(p, float2(-s, c)));
                flow += float2(dot(tilt, float2(c, s)), dot(tilt, float2(-s, c)));
                flow.y += (Noise(p * 0.13 + time * 0.01).x - 0.5) * _FlowBend;

                // Зыбь бежит быстрее потока и чуть поперёк: догоняет прожилки, гнёт их и отпускает.
                float2 chop = flow * 0.42 - float2(time * _FlowSpeed * 0.42 + time * 0.3 * _FlowChange, time * 0.16 * _FlowChange);
                float2 push = Noise(chop + 27.4).yz - 0.5;
                // Гребень волны разгоняет поток и выносит вбок, впадина тянет назад.
                flow += (push * float2(1.6, 1.3) + height * float2(0.5, 0.22)) * _FlowPush;

                flow.x = (flow.x - time * _FlowSpeed) / FlowStretch();
                return flow;
            }

            // Линия проходит там, где два слоя шума равны. Слои плывут вместе с потоком
            // и чуть расходятся по скорости, поэтому прожилки медленно перестраиваются.
            float StrandField(float2 q, float time)
            {
                q += (Noise(q * 0.7).zw - 0.5) * 0.5;
                float chaos = 1.0 - _FlowOrder;
                float t = time * _FlowChange;
                float a = Noise(q + float2(-0.07, 0.05 + 0.05 * chaos) * t).x;
                float b = Noise(q.yx * 1.1 + float2(-0.05 - 0.05 * chaos, 0.07) * t + 7.3).y;
                return a - b;
            }

            // Яркость прожилки. Деление на наклон держит толщину около пикселя, край мягкий.
            float Strand(float2 flow, float texel, float size, float time)
            {
                float2 q = flow / size;
                float s, c;
                sincos(radians(_WindAngle), s, c);
                float e = texel / size;
                float along = e / FlowStretch();
                // Сдвиг на пиксель мира по x и по z, выраженный в координатах потока.
                float2 stepX = float2(c * along, -s * e);
                float2 stepZ = float2(s * along, c * e);
                float f = StrandField(q, time);
                float2 slope = float2(StrandField(q + stepX, time), StrandField(q + stepZ, time)) - f;
                float steep = length(slope);
                // На пологих местах шума линия сворачивается в петли, там её гасим.
                return saturate(1.15 - abs(f) / max(steep, 0.0001)) * smoothstep(0.35, 0.9, steep / e);
            }

            // ---------- Пена ----------
            TEXTURE2D(_WaterWakeFoam);
            float4 _WaterWakeRect; // xz начала, 1 / размер, размер текселя

            // Количество пены 0..1: копится под движущимся корпусом, за кормой расползается и тает.
            float FoamAt(float2 positionXZ)
            {
                float2 uv = (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                return SAMPLE_TEXTURE2D_LOD(_WaterWakeFoam, sampler_LinearClamp, uv, 0).x;
            }

            // ---------- Волны от объектов ----------
            // Их тоже считает WaterWakeField: нос поднимает воду, корма оставляет яму, дальше волна бежит сама.
            TEXTURE2D(_WaterWakeWaves);
            TEXTURE2D(_WakeFootprint);

            float2 WakeUV(float2 positionXZ)
            {
                return (positionXZ - _WaterWakeRect.xy) * _WaterWakeRect.z;
            }

            float WakeHeightAt(float2 uv)
            {
                float4 waves = SAMPLE_TEXTURE2D_LOD(_WaterWakeWaves, sampler_LinearClamp, uv, 0);
                return waves.x + waves.z;
            }

            float HullAt(float2 uv)
            {
                return saturate(SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv, 0).w * 10.0);
            }

            // x - острота гребня: только тонкие линии ряби, широкий подъём воды даёт почти ноль. yz - наклон.
            float3 Wake(float2 positionXZ)
            {
                float2 uv = WakeUV(positionXZ);
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                float e = _WaterWakeRect.w * _WaterWakeRect.z;
                // Шаг в три текселя не видит мелкую лесенку от рывков физики.
                e *= 3.0;
                float right = WakeHeightAt(uv + float2(e, 0));
                float left = WakeHeightAt(uv - float2(e, 0));
                float up = WakeHeightAt(uv + float2(0, e));
                float down = WakeHeightAt(uv - float2(0, e));
                float2 slope = float2(right - left, up - down) / (6.0 * _WaterWakeRect.w);
                float ridge = WakeHeightAt(uv) - (right + left + up + down) * 0.25;
                return float3(ridge, clamp(slope, -1.0, 1.0));
            }

            // Какая доля волны остаётся: у статичного грида и под ним ноль, вдали единица.
            TEXTURE2D(_WaterWakeShore);

            float OpenWater(float2 positionXZ)
            {
                float2 uv = WakeUV(positionXZ);
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 1.0;
                return 1.0 - SAMPLE_TEXTURE2D_LOD(_WaterWakeShore, sampler_LinearClamp, uv, 0).x * _ShoreCalm;
            }

            // Карты от WaterFarShore. x - юнитов до статичного грида, y (только в ближней) - прозрачность из-за затопленных тайлов.
            TEXTURE2D(_WaterFarShore);
            TEXTURE2D(_WaterNearShore);
            float4 _WaterFarRect, _WaterNearRect; // xz начала, 1 / размер, 1 - карта есть

            float2 FarMap(TEXTURE2D_PARAM(map, mapSampler), float4 rect, float2 positionXZ)
            {
                float2 uv = (positionXZ - rect.xy) * rect.z;
                if (rect.w < 0.5 || any(uv <= 0.0) || any(uv >= 1.0))
                    return float2(1000.0, 0.0);
                return SAMPLE_TEXTURE2D_LOD(map, mapSampler, uv, 0).xy;
            }

            // x - близость статичного грида, y - прозрачность воды, z - полоса у берега. Все 0..1, ступенями.
            float3 FarShore(float2 positionXZ, float time)
            {
                float away = FarMap(TEXTURE2D_ARGS(_WaterFarShore, sampler_LinearClamp), _WaterFarRect, positionXZ).x;
                float2 close = FarMap(TEXTURE2D_ARGS(_WaterNearShore, sampler_LinearClamp), _WaterNearRect, positionXZ);
                float clearness = close.y;

                // Крупный шум изгибает границы цветов, мелкий рвёт их по пикселям. Чем шире полоса, тем плавнее изгибы.
                float wide = sqrt(4.5 / max(_ShoreColorDistance, 4.5));
                float bend = Noise(positionXZ * 0.37 * wide + time * 0.03 + 91.3).x - 0.5;
                float grain = Noise(positionXZ * 2.9 + 17.9).y - 0.5;
                float nearness = saturate(1.0 - away / _ShoreColorDistance);
                nearness += (bend * 0.7 + grain * 0.18) * wide * _ShoreColorNoise * smoothstep(0.0, 0.2, nearness);
                nearness = pow(saturate(nearness), _ShoreColorFalloff);
                nearness = floor(nearness * _ShoreColorSteps + 0.5) / _ShoreColorSteps;

                clearness += (bend * 0.3 + grain * 0.12) * _ShoreColorNoise * smoothstep(0.0, 0.15, clearness) * (1.0 - clearness);
                clearness = floor(saturate(clearness) * 24.0 + 0.5) / 24.0;

                // Скругление чуть отодвигает берег, возвращаем его на место.
                float band = saturate(1.0 - max(close.x - 0.4 * _ShoreRounding, 0.0) / _ShallowDistance);
                band += (Noise(positionXZ * 0.22 + time * 0.03 + 47.1).y - 0.5 + grain * 0.2) * 0.6 * _ShoreColorNoise * smoothstep(0.0, 0.3, band);
                band = smoothstep(0.0, 0.9, band);
                band = floor(band * 24.0 + 0.5) / 24.0;
                return float3(nearness * _ShoreColorAmount, clearness * _ClearAmount, band * _ShallowAmount);
            }

            // Подъём вершины. Возле корпуса гребень гасим, чтобы вода не вылезла сквозь палубу.
            float WakeLift(float2 positionXZ)
            {
                float2 uv = WakeUV(positionXZ);
                if (_WaterWakeRect.z <= 0.0 || any(uv <= 0.0) || any(uv >= 1.0))
                    return 0.0;
                float lift = WakeHeightAt(uv) * _WakeHeight;
                float r = 0.4 * _WaterWakeRect.z;
                float hull = max(HullAt(uv), max(
                    max(HullAt(uv + float2(r, r)), HullAt(uv - float2(r, r))),
                    max(HullAt(uv + float2(r, -r)), HullAt(uv + float2(-r, r)))));
                return lift > 0.0 ? lift * (1.0 - hull) : lift;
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

            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
            // Освещена ли точка. along - отрезок в сторону света, на который тень удлиняется.
            float SunLit(float3 positionWS, float2 along)
            {
                float lit = 1.0;
                for (int i = 0; i < 4; i++)
                {
                    float2 shift = along * (i / 3.0);
                    float3 tap = positionWS + float3(shift.x, 0, shift.y);
                    lit = min(lit, MainLightShadow(TransformWorldToShadowCoord(tap), tap, half4(1, 1, 1, 1), half4(0, 0, 0, 0)));
                }
                return lit;
            }
            #endif

            // Тень от главного света: 0 - освещено, 1 - полная тень, край в пару пикселей.
            float SunShadow(float3 positionWS, float texel)
            {
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    Light sun = GetMainLight();
                    // Ночью тени пропадают: и когда солнце погашено, и когда оно ушло за горизонт.
                    float strength = saturate(Max3(sun.color.r, sun.color.g, sun.color.b)) * smoothstep(0.0, 0.12, sun.direction.y);
                    [branch]
                    if (strength <= 0.0)
                        return 0.0;
                    // Чуть ближе к свету: иначе клетки, задетые бортом, темнеют и на освещённой стороне.
                    positionWS += sun.direction * texel * 1.5;
                    // Тень удлиняется, если искать её ещё и ближе к предмету, в сторону света.
                    float2 along = sun.direction.xz / max(length(sun.direction.xz), 0.001) * _ShadowLength;
                    // Открытой воде хватает одной проверки, мягкий край считаем только в самой тени.
                    float center = SunLit(positionWS, along);
                    [branch]
                    if (center > 0.99)
                        return 0.0;
                    float lit = 0.0;
                    for (int i = 0; i < 4; i++)
                    {
                        float2 corner = (float2(i & 1, i >> 1) - 0.5) * texel * 1.5;
                        lit += SunLit(positionWS + float3(corner.x, 0, corner.y), along);
                    }
                    return (1.0 - floor(lit + 0.5) * 0.25) * strength;
                #else
                    return 0.0;
                #endif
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

            // Клетка мировой сетки, в которой лежит точка воды.
            float2 CellOf(float2 positionXZ)
            {
                return floor(positionXZ * max(_PixelDensity, 0.01));
            }

            // Цвет клетки. screenUV - точка экрана, которую рисуем: нужна, если центр клетки закрыт объектом.
            // Кто считает клетки заранее, её не знает и передаёт -1. Тогда для такой клетки альфа будет 0.
            half4 ShadeCell(float2 cell, float level, float2 screenUV)
            {
                // Всё ниже считается в центре пикселя мировой сетки.
                float density = max(_PixelDensity, 0.01);
                float texel = 1.0 / density;
                float2 p = (cell + 0.5) / density;

                // Рябь живёт кадрами, как спрайтовая анимация.
                float time = floor(WATER_TIME * _RippleFps) / _RippleFps * _RippleSpeed;

                // --- Тон: широкие пятна, ступени настолько мелкие, что граница почти не видна ---
                float current = CurrentField(p);
                float open = OpenWater(p);
                float3 offset = WaveOffset(p, current) * open;
                float height = offset.y / max(_WaveHeight, 0.001);
                // Волна от корабля: дальше её наклон искажает всё, что видно на воде и сквозь неё.
                float3 wake = Wake(p + offset.xz);
                float2 tilt = wake.yz * _WakeDistort;
                offset.y += WakeLift(p + offset.xz) * open;
                float2 flow = FlowCoords(p, height, tilt * 0.9, time);
                float2 swell = Noise(flow * 0.7).xy - 0.5;
                // Рваный край ступеней рельефа.
                float ripplePhase = Noise(p * 5.1 + time * 0.2).w;
                float shade = 0.5 + (current - 0.5) * _PatchContrast + height * _HeightShade + swell.x * 0.35;
                shade = floor(saturate(shade) * _ToneSteps + 0.5) / _ToneSteps;
                half3 color = lerp(_Color0.rgb, _Color1.rgb, shade);

                // --- Отмель: чем ближе статичный грид, тем светлее вода, а над затопленными тайлами она как на пляже ---
                // Это множитель, а не заливка: пятна, волны и рябь остаются, меняется только оттенок.
                // Цвета в материале - то, каким станет средний тон воды.
                float3 shore = FarShore(p, time);
                half3 average = max((_Color0.rgb + _Color1.rgb) * 0.5, 0.001);
                half3 target = lerp(average, lerp(_ShoreColorMiddle.rgb, _ShoreColorNear.rgb, shore.x), saturate(shore.x * 2.0));
                target = lerp(target, _ShallowColor.rgb, shore.z);
                target = lerp(target, _ClearColor.rgb, shore.y * 0.85);
                half3 gain = target / average;
                // В полосе у берега пятна бледнее, иначе тёмное пятно рвёт её на куски.
                color = lerp(color * gain, target, max(shore.y, shore.z) * 0.6);
                // На светлой воде у ряби, бликов, пены и кромки свои цвета. Чем светлее вода, тем ближе к ним.
                float light = saturate((Luminance(target) / Luminance(average) - 1.0) * 0.5) * _LightWaterContrast;
                half3 rippleColor = lerp(_RippleColor.rgb, _ShoreRippleColor.rgb, light);
                half3 glintColor = lerp(_GlintColor.rgb, _ShoreGlintColor.rgb, light);
                half3 foamColor = lerp(_FoamColor.rgb, _ShoreFoamColor.rgb, light);
                half3 edgeColor = lerp(_EdgeColor.rgb, _ShoreEdgeColor.rgb, light);

                // --- Рябь от объекта: тонкие светлые гребни, между ними едва заметная тень ---
                // Общий тон воды не меняется: красятся только сами линии.
                float relief = wake.x * 50.0 * _WakeShade * (0.6 + ripplePhase * 0.8);
                relief = sign(relief) * saturate(abs(relief) - 0.3);
                relief = floor(relief * 10.0 + 0.5) / 10.0;
                color = relief > 0.0
                    ? lerp(color, rippleColor, relief * lerp(0.28, 0.42, light))
                    : color * (1.0 + relief * 0.08);

                // --- Глубина: дно и затопленное видны мягкими ступенями и тонут в цвете воды ---
                float3 positionWS = float3(p.x, level, p.y) + offset;
                float2 uv = WorldToScreenUV(positionWS);
                float waterDepth = positionWS.y - ScenePosition(uv).y;
                // Центр клетки закрыт объектом: берём то, что под самим фрагментом.
                if (waterDepth < 0.0)
                {
                    [branch]
                    if (screenUV.x < 0.0)
                        return 0;
                    uv = screenUV;
                    waterDepth = max(positionWS.y - ScenePosition(uv).y, 0.0);
                }

                // Зыбь сдвигает картинку дна. У берега сдвиг гаснет, а то, что над водой, не берём.
                float2 bend = (swell * _Refraction + tilt * 0.35) * saturate(waterDepth * 2.0);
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
                // Над затопленным тайлом вода почти прозрачная и не так красит дно.
                visible = lerp(visible, max(visible, saturate(1.5 - waterDepth / _ClearDepth) * _Clearness), shore.y);
                half3 tint = lerp(_UnderwaterTint.rgb, lerp(half3(1, 1, 1), _ClearColor.rgb, 0.35), shore.y);
                color = lerp(color, under * tint, visible);

                // --- Отражение: строки пикселей ездят вбок вразнобой, местами рвутся ---
                [branch]
                if (_ReflectionAmount > 0.0 && _WaterReflectionView.w > 0.5)
                {
                    float2 sway = Noise(float2(p.x * 0.6, p.y * 3.2) + float2(time * 0.35, -time * 0.9)).xy - 0.5;
                    // Сдвиг на целые пиксели, чтобы картинка осталась пиксельной.
                    float2 shift = round((sway * float2(1.0, 0.6) * _ReflectionWobble + clamp(tilt * 0.5, -0.35, 0.35)) * density) * texel;
                    half4 reflection = ReflectionAt(float3(p.x + shift.x, level, p.y + shift.y));
                    float torn = Noise(float2(p.x * 1.1, p.y * 4.5) + float2(-time * 0.3, time * 0.8) + 61.9).z;
                    float mirror = reflection.a * _ReflectionAmount * lerp(1.0, 0.45, smoothstep(0.55, 0.62, torn));
                    color = lerp(color, reflection.rgb * _ReflectionTint.rgb, mirror);
                }

                // --- Рябь: крупные и мелкие прожилки, местами гаснут совсем ---
                // Маски идут вдоль потока со своей скоростью: прожилки входят в них, разгораются и гаснут.
                float change = time * _FlowChange;
                float4 gust = Noise(flow * 0.45 + float2(-0.12, 0.05) * change);
                float4 tear = Noise(flow * 1.7 + float2(0.22, -0.09) * change + 19.1);
                float cover = lerp(0.85, 0.25, _RippleAmount);
                float large = Strand(flow, texel, _RippleSize, time) * smoothstep(cover - 0.15, cover + 0.2, gust.z);
                float small = Strand(flow + 31.7, texel, _RippleSize * 0.55, time) * smoothstep(cover - 0.1, cover + 0.2, gust.w);
                // Мелкий шум рвёт прожилки на обрывки и отдельные точки.
                float crumbs = smoothstep(0.35, 0.65, Noise(flow * 4.3 + float2(-0.3, 0.2) * change + 3.7).x);
                float strand = max(large * smoothstep(0.38, 0.62, tear.x), small * 0.7 * smoothstep(0.42, 0.66, tear.y));
                // На крутой волне от корабля прожилку растягивает в пятно, там её гасим.
                strand *= 1.0 - smoothstep(0.35, 0.8, length(tilt));
                // На гребнях рябь ярче, во впадинах прячется.
                strand *= lerp(0.25, 1.0, crumbs) * lerp(1.0, saturate(0.9 + height * 0.5), saturate(_FlowPush));
                // Размытые бирюзовые пятна вокруг прожилок.
                float haze = smoothstep(0.5, 0.9, gust.z * 0.5 + tear.z * 0.5) * 0.18 * _RippleAmount;
                float ripple = floor(max(strand, haze) * _RippleStrength * 20.0 + 0.5) / 20.0;
                color = lerp(color, rippleColor, ripple * lerp(1.0, 1.3, light));

                // --- Блики: светлые точки на самых ярких прожилках ---
                float sparkle = Noise(flow * 3.1 + time * 0.2).z;
                float glint = strand * smoothstep(0.0, 0.12, sparkle - (1.0 - _GlintAmount * 0.8));
                color = lerp(color, glintColor, glint * 0.8);

                // --- Пена: свежая плотная, дальше расползается, редеет и остаётся кружевом и пузырьками ---
                float foam = FoamAt(positionWS.xz + tilt * 0.22);
                [branch]
                if (foam > 0.01)
                {
                    // Два завихрения разного размера ломают рисунок, чтобы в нём не было порядка.
                    float2 curl = p + (Noise(p * 0.6 + time * 0.2 + 11.9).xy - 0.5) * 1.1;
                    curl += (Noise(curl * 1.9 - time * 0.3 + 37.1).zw - 0.5) * 0.4;
                    float4 cells = Noise(curl * 2.3 + 53.3);
                    float lace = saturate(abs(cells.x - cells.y) * 3.5);
                    float bubbles = Noise(p * 7.9 + 29.7).z;
                    float patches = Noise(curl * 0.8 + 83.7).w;
                    float holes = lerp(0.35, lace * 0.75 + bubbles * 0.4 + (patches - 0.5) * 0.7, _FoamHoles);
                    // Корень растягивает редкую пену: она видна на большой площади, но бледная.
                    float thin = sqrt(foam);
                    float body = smoothstep(0.0, 0.5, thin * 1.15 - holes) * lerp(0.12, 1.0, foam);
                    body = max(body, foam * (0.08 + bubbles * 0.3));
                    body = floor(body * 24.0 + 0.5) / 24.0;
                    color = lerp(color, foamColor, body * lerp(_FoamAmount, _ShoreFoamAmount, light));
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
                                color = lerp(color, edgeColor, _RingAmount * (1.0 - phase));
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
                    // Набежавшая волна разжигает кромку, отхлынувшая гасит.
                    glow *= clamp(1.0 + relief * 0.35, 0.7, 1.25);
                    color = lerp(color, edgeColor, saturate(glow * lerp(_EdgeAmount, _ShoreEdgeAmount, light)));
                }

                // --- Тени: ложатся поверх пены и кромки, рябь сдвигает их целыми пикселями ---
                [branch]
                if (_ShadowAmount > 0.0)
                {
                    float2 sway = (Noise(float2(p.x * 0.9, p.y * 2.6) + float2(time * 0.3, -time * 0.7) + 71.3).xy - 0.5) * 0.5 + tilt * 0.3;
                    sway = round(sway * _ShadowWobble * density) * texel;
                    float shadow = SunShadow(positionWS + float3(sway.x, 0, sway.y), texel) * _ShadowAmount;
                    // Дно под водой уже затенено самой сценой.
                    shadow *= 1.0 - visible * 0.6;
                    color *= lerp(1.0, _ShadowTint.rgb, shadow);
                }

                // --- Свет: вода светлеет и берёт оттенок источника, прожилки ловят его сильнее ---
                float rough = Noise(p * 3.3 + float2(time, -time) * 0.15 + 51.7).w * 0.6 + Noise(p * 8.7 + 33.1).x * 0.4 - 0.5;
                float3 lightPosition = positionWS + float3(tilt.x, 0, tilt.y) * 0.8;
                half3 pools = LightPools(lightPosition, WorldToScreenUV(positionWS), rough) * _LightAmount;
                // Дно под водой уже освещено самой сценой, второй раз его почти не трогаем.
                pools *= 1.0 - visible * 0.6;
                // Свет вытесняет собственную синеву воды, иначе тёплый фонарь даёт сиреневую муть.
                half3 water = color * (1.0 - 0.45 * saturate(Max3(pools.r, pools.g, pools.b)));
                color = water + pools * (color * 1.2 + 0.11 + strand * 0.3);

                return half4(color, 1);
            }
        ENDHLSL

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
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            // Заполняет WaterCells: цвета клеток, посчитанные заранее. Без него каждый пиксель считает цвет сам.
            TEXTURE2D(_WaterCells);
            float4 _WaterCellsRect; // первая клетка, размер в клетках, 0 - текстуры нет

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
                float open = OpenWater(rest.xz);
                float3 positionWS = rest + WaveOffset(rest.xz, CurrentField(rest.xz)) * open;
                positionWS.y += WakeLift(positionWS.xz) * open;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 cell = CellOf(input.restWS.xz);
                float2 index = cell - _WaterCellsRect.xy;
                [branch]
                if (all(index >= 0.0) && all(index < _WaterCellsRect.zw))
                {
                    half4 ready = LOAD_TEXTURE2D(_WaterCells, index);
                    [branch]
                    if (ready.a > 0.5)
                        return ready;
                }
                return ShadeCell(cell, input.restWS.y, input.positionCS.xy / _ScaledScreenParams.xy);
            }
            ENDHLSL
        }

        // Вид на воду сверху, по текселю на клетку. URP этот проход не рисует, его вызывает WaterCells.
        Pass
        {
            Name "WaterCells"
            Tags { "LightMode" = "WaterCells" }

            Blend Off
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            float4 _WaterCellsTarget; // первая клетка, размер текстуры в клетках

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 restWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.restWS = TransformObjectToWorld(positionOS.xyz);
                float2 uv = (output.restWS.xz * max(_PixelDensity, 0.01) - _WaterCellsTarget.xy) / _WaterCellsTarget.zw;
                #if UNITY_UV_STARTS_AT_TOP
                    uv.y = 1.0 - uv.y;
                #endif
                output.positionCS = float4(uv * 2.0 - 1.0, 0.5, 1.0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return ShadeCell(CellOf(input.restWS.xz), input.restWS.y, -1.0);
            }
            ENDHLSL
        }
    }
}
