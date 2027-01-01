// Симуляция следа на воде. Используется из WaterWakeField.
// Волны: xy - высота и скорость медленного слоя, zw - быстрого.
// Пена: x - количество, y - размер источника (крупная живёт дольше).
Shader "Hidden/Episeanter/Water Wake"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Своя раскладка вместо матриц: uv текстуры = (мир - начало) / размер.
        float4 UVToClip(float2 uv)
        {
            float4 clip = float4(uv * 2.0 - 1.0, 0.5, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
                clip.y = -clip.y;
            #endif
            return clip;
        }
        ENDHLSL

        // 0: подводная часть объекта, вид сверху.
        Pass
        {
            Name "Footprint"
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 _WakeArea;       // xz начала, размер
            float4 _WakeHull;       // ватерлиния, низ меша, 1 - меш без дна
            float4 _WakeSourceData; // размер 0..1, скорость 0..1, сила волн, сила пены

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float depth : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = UVToClip((positionWS.xz - _WakeArea.xy) / _WakeArea.z);
                // У меша без дна палуба сама говорит, что под ней корпус до самого низа.
                output.depth = _WakeHull.x - (_WakeHull.z > 0.5 ? _WakeHull.y : positionWS.y);
                return output;
            }

            // Осадка медленного слоя, осадка быстрого, пенообразование, размер.
            half4 Frag(Varyings input) : SV_Target
            {
                clip(input.depth);
                // Глубже определённой осадки волна сильнее не становится.
                float draft = min(input.depth, 1.0) * _WakeSourceData.z;
                float size = _WakeSourceData.x;
                return half4(draft * (1.0 - size), draft * size, _WakeSourceData.y * _WakeSourceData.w, 0.1 + 0.9 * size);
            }
            ENDHLSL
        }

        // 1: шаг симуляции.
        Pass
        {
            Name "Simulate"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WakeWavesPrev);
            TEXTURE2D(_WakeFoamPrev);
            TEXTURE2D(_WakeFootprint);
            TEXTURE2D(_WakeFootprintPrev);
            TEXTURE2D(_WakeShoreRaw);

            float4 _WakeScroll;  // сдвиг uv волн, сдвиг uv прошлого отпечатка
            float4 _WakeStep;    // шаг времени, доля источника, тексель uv, затухание
            float4 _WakeArea;    // xz начала, размер
            float4 _WakeFoam;    // доля пены, уходящая к соседям за шаг, скорость завихрений, пена у бортов, разрежение
            float _WakeTime;
            float4 _WakeSpeeds;  // (c * dt / dx)^2 / dt двух слоёв, время жизни пены мелкой и крупной

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            float4 Waves(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_WakeWavesPrev, sampler_LinearClamp, uv, 0);
            }

            // Завихрения воды: вращают и растаскивают пену, но нигде её не сгоняют в кучу.
            float2 Swirl(float2 p)
            {
                float t = _WakeTime;
                p += 0.35 * sin(p.yx * 1.7 + float2(t * 0.5, 2.0 - t * 0.4));
                float2 v = float2(0.80, -0.60) * cos(dot(p, float2(0.60, 0.80)) * 2.1 + t * 0.7);
                v += float2(0.96, 0.28) * cos(dot(p, float2(-0.28, 0.96)) * 3.1 - t * 0.9 + 1.7);
                v += float2(0.34, -0.94) * cos(dot(p, float2(0.94, 0.34)) * 4.7 + t * 1.3 + 4.1);
                v += float2(0.71, 0.71) * cos(dot(p, float2(-0.71, 0.71)) * 7.3 - t * 1.6 + 2.9);
                return v * 0.5;
            }

            // Клочья, которыми пена срывается с бортов, 0..1.
            float Clumps(float2 p)
            {
                float t = _WakeTime;
                p += 0.5 * sin(p.yx * 2.3 + t * 0.8);
                float n = sin(p.x * 3.7 + t * 2.1) * sin(p.y * 4.3 - t * 1.7)
                        + sin(dot(p, float2(5.9, 3.1)) + t * 2.9) * 0.6;
                return saturate(0.5 + n * 0.5);
            }

            float4 FootprintDelta(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, uv, 0)
                     - SAMPLE_TEXTURE2D_LOD(_WakeFootprintPrev, sampler_LinearClamp, uv + _WakeScroll.zw, 0);
            }

            void Frag(Varyings input, out float4 waves : SV_Target0, out float4 foamOut : SV_Target1)
            {
                float t = _WakeStep.z;
                float2 uv = input.uv + _WakeScroll.xy;

                // --- Волновое уравнение, изотропный лапласиан 3x3 ---
                float4 center = Waves(uv);
                float4 cross4 = Waves(uv + float2(t, 0)) + Waves(uv - float2(t, 0))
                              + Waves(uv + float2(0, t)) + Waves(uv - float2(0, t));
                float4 diagonal = Waves(uv + t) + Waves(uv - t)
                                + Waves(uv + float2(t, -t)) + Waves(uv + float2(-t, t));
                float4 laplacian = (4.0 * cross4 + diagonal - 20.0 * center) / 6.0;

                float2 height = center.xz;
                float2 speed = center.yw;
                speed += laplacian.xz * _WakeSpeeds.xy;
                // Вязкость гасит рябь размером в тексель.
                speed += laplacian.yw * 0.04;
                speed *= _WakeStep.w;
                height += speed * _WakeStep.x;

                // --- Объект вытесняет воду: нос поднимает, корма оставляет яму ---
                // Размытие выносит подпор за борт: вода встаёт перед корпусом, а не под ним.
                float4 delta = 0.2 * FootprintDelta(input.uv);
                for (int i = 0; i < 8; i++)
                {
                    float s, c;
                    sincos(i * (TWO_PI / 8.0), s, c);
                    float2 dir = float2(c, s) * t;
                    delta += 0.06 * FootprintDelta(input.uv + dir * 2.0);
                    delta += 0.04 * FootprintDelta(input.uv + dir * 4.5);
                }
                height += delta.xy * _WakeStep.y;

                // Сквозь корпус волны не проходят.
                float4 footprint = SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp, input.uv, 0);
                float inside = saturate(footprint.w * 10.0);
                height *= 1.0 - inside * 0.03;
                speed *= 1.0 - inside * 0.03;

                // А в статичном гриде рябь гаснет сразу, как о берег.
                float land = SAMPLE_TEXTURE2D_LOD(_WakeShoreRaw, sampler_LinearClamp, input.uv, 0).x;
                height *= 1.0 - land * 0.5;
                speed *= 1.0 - land * 0.5;

                // У края области волны тают, а не отражаются.
                float2 border = min(input.uv, 1.0 - input.uv);
                float edge = saturate(min(border.x, border.y) * 16.0);
                height *= lerp(0.9, 1.0, edge);
                speed *= lerp(0.9, 1.0, edge);

                bool outside = any(uv < 0.0) || any(uv > 1.0);
                waves = outside ? 0.0 : clamp(float4(height.x, speed.x, height.y, speed.y), -20.0, 20.0);

                // --- Пена ---
                float2 world = _WakeArea.xy + input.uv * _WakeArea.z;
                float2 foamUV = uv - Swirl(world) * (_WakeFoam.y * _WakeStep.x / _WakeArea.z);
                float2 foam = SAMPLE_TEXTURE2D_LOD(_WakeFoamPrev, sampler_LinearClamp, foamUV, 0).xy;
                float2 right = SAMPLE_TEXTURE2D_LOD(_WakeFoamPrev, sampler_LinearClamp, foamUV + float2(t, 0), 0).xy;
                float2 left = SAMPLE_TEXTURE2D_LOD(_WakeFoamPrev, sampler_LinearClamp, foamUV - float2(t, 0), 0).xy;
                float2 up = SAMPLE_TEXTURE2D_LOD(_WakeFoamPrev, sampler_LinearClamp, foamUV + float2(0, t), 0).xy;
                float2 down = SAMPLE_TEXTURE2D_LOD(_WakeFoamPrev, sampler_LinearClamp, foamUV - float2(0, t), 0).xy;
                float2 spread = 0.25 * (right + left + up + down);
                // Расползаясь, пена помнит размер источника, иначе её край гас бы раньше середины.
                float mass = foam.x + right.x + left.x + up.x + down.x;
                float origin = (foam.x * foam.y + right.x * right.y + left.x * left.y + up.x * up.y + down.x * down.y)
                             / max(mass, 0.0001);
                foam = lerp(foam, spread, _WakeFoam.x);
                foam.y = lerp(foam.y, origin, _WakeFoam.w);
                if (outside)
                    foam = 0.0;

                // Разрежённая пена тает медленнее густой: площадь растёт, плотность падает.
                float life = lerp(_WakeSpeeds.z, _WakeSpeeds.w, saturate(foam.y));
                foam.x = max(foam.x - _WakeStep.x / life * lerp(1.0, foam.x * 2.0 + 0.04, _WakeFoam.w), 0.0);

                // Пена копится под движущимся корпусом и открывается за кормой,
                // поэтому ширина следа равна ширине корпуса, а количество зависит от скорости.
                float source = footprint.z;
                float size = footprint.w;
                // У бортов вода срывается клочьями, в каждый момент в новых местах.
                [branch]
                if (_WakeFoam.z > 0.0)
                {
                    float2 side = 0.0;
                    for (int k = 0; k < 8; k++)
                    {
                        float s, c;
                        sincos(k * (TWO_PI / 8.0) + 0.3, s, c);
                        float2 nearby = SAMPLE_TEXTURE2D_LOD(_WakeFootprint, sampler_LinearClamp,
                            input.uv + float2(c, s) * t * 3.0, 0).zw;
                        side = max(side, nearby);
                    }
                    side.x *= _WakeFoam.z * smoothstep(0.45, 0.85, Clumps(world));
                    if (side.x > source)
                    {
                        source = side.x;
                        size = side.y;
                    }
                }
                // Гребни следа, вставшие слишком круто, тоже пенятся.
                float total = height.x + height.y;
                float steep = saturate((total - 0.4) * 3.0);
                if (steep > source)
                {
                    source = steep;
                    size = max(foam.y, saturate(height.y / max(total, 0.01)) * 0.6);
                }
                if (source > foam.x)
                    foam = float2(source, size);

                foamOut = float4(foam, 0, 0);
            }
            ENDHLSL
        }

        // 2: отпечаток статичного грида.
        Pass
        {
            Name "Shore"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 _WakeArea; // xz начала, размер
            float4 _WakeHull; // ватерлиния, низ меша, 1 - меш без дна

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float depth : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = UVToClip((positionWS.xz - _WakeArea.xy) / _WakeArea.z);
                output.depth = _WakeHull.x - (_WakeHull.z > 0.5 ? _WakeHull.y : positionWS.y);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(input.depth);
                return 1;
            }
            ENDHLSL
        }

        // 3: размытие отпечатка по одной оси. Второй проход превращает его в зону затишья.
        Pass
        {
            Name "Shore Blur"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WakeShoreSource);
            TEXTURE2D(_WakeShoreRaw);
            float4 _WakeShoreBlur; // шаг uv в один тексель, номер прохода и сигма в текселях

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Каждый замер стоит между двумя текселями и берёт оба, так что пропусков и ступенек нет.
                float sigma = max(_WakeShoreBlur.w, 0.01);
                int taps = min((int)ceil(sigma * 1.2), 64);
                float sum = 0.5 * SAMPLE_TEXTURE2D_LOD(_WakeShoreSource, sampler_LinearClamp, input.uv, 0).x;
                float total = 0.5;
                for (int i = 1; i <= taps; i++)
                {
                    float x = i * 2.0 - 0.5;
                    float weight = exp(-0.5 * x * x / (sigma * sigma));
                    sum += weight * SAMPLE_TEXTURE2D_LOD(_WakeShoreSource, sampler_LinearClamp, input.uv + _WakeShoreBlur.xy * x, 0).x;
                    sum += weight * SAMPLE_TEXTURE2D_LOD(_WakeShoreSource, sampler_LinearClamp, input.uv - _WakeShoreBlur.xy * x, 0).x;
                    total += weight * 2.0;
                }
                float blur = sum / total;
                if (_WakeShoreBlur.z < 0.5)
                    return blur;
                // На прямом берегу размытие даёт половину, на углу четверть: к самой кромке везде полный штиль.
                float raw = SAMPLE_TEXTURE2D_LOD(_WakeShoreRaw, sampler_LinearClamp, input.uv, 0).x;
                return max(raw, smoothstep(0.01, 0.22, blur));
            }
            ENDHLSL
        }

        // 4: статичные гриды для дальней карты. r - грид есть, g - он под водой (чем глубже, тем слабее), b - торчит из воды.
        Pass
        {
            Name "Far Tiles"
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 _WakeArea;     // xz начала, размер
            float4 _WakeHull;     // ватерлиния, низ меша
            float4 _WaterFarData; // размер текселя, дальность прозрачной воды, глубина, до которой она бывает, дальность карты

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float depth : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = UVToClip((positionWS.xz - _WakeArea.xy) / _WakeArea.z);
                output.depth = _WakeHull.x - positionWS.y;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Грид целиком над водой её не касается.
                clip(_WakeHull.x - _WakeHull.y);
                bool sunken = input.depth > 0.01;
                return half4(1, sunken ? saturate(1.0 - input.depth / _WaterFarData.z) : 0.0, sunken ? 0.0 : 1.0, 0);
            }
            ENDHLSL
        }

        // 5: начало поиска ближайших тайлов. Каждая клетка с тайлом указывает на себя: xy - любой тайл, zw - затопленный.
        Pass
        {
            Name "Far Seed"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WaterFarTiles);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 cell = floor(input.positionCS.xy);
                half4 tile = LOAD_TEXTURE2D(_WaterFarTiles, cell);
                return float4(tile.r > 0.5 ? cell : -1.0, tile.g > 0.0 && tile.b < 0.5 ? cell : -1.0);
            }
            ENDHLSL
        }

        // 6: шаг поиска. Клетка спрашивает восемь соседей, чей тайл ближе. Шаг с каждым разом вдвое короче.
        Pass
        {
            Name "Far Jump"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WaterFarSeeds);
            float4 _WaterFarJump; // шаг и размер карты в текселях

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 cell = floor(input.positionCS.xy);
                float4 best = -1.0;
                float2 nearest = 1e9;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 from = cell + float2(x, y) * _WaterFarJump.x;
                        if (any(from < 0.0) || any(from >= _WaterFarJump.y))
                            continue;
                        float4 seeds = LOAD_TEXTURE2D(_WaterFarSeeds, from);
                        float2 a = seeds.xy - cell;
                        float2 b = seeds.zw - cell;
                        float2 distances = float2(dot(a, a), dot(b, b));
                        if (seeds.x >= 0.0 && distances.x < nearest.x)
                        {
                            nearest.x = distances.x;
                            best.xy = seeds.xy;
                        }
                        if (seeds.z >= 0.0 && distances.y < nearest.y)
                        {
                            nearest.y = distances.y;
                            best.zw = seeds.zw;
                        }
                    }
                }
                return best;
            }
            ENDHLSL
        }

        // 7: готовая карта. x - юнитов до статичного грида, y - насколько вода прозрачна из-за затопленных тайлов.
        Pass
        {
            Name "Far Resolve"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WaterFarSeeds);
            TEXTURE2D(_WaterFarTiles);
            float4 _WaterFarData; // размер текселя, дальность прозрачной воды, глубина, до которой она бывает, дальность карты

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 cell = floor(input.positionCS.xy);
                float4 seeds = LOAD_TEXTURE2D(_WaterFarSeeds, cell);
                float2 result = float2(_WaterFarData.w, 0.0);
                if (seeds.x >= 0.0)
                    result.x = min(max(length(seeds.xy - cell) - 0.5, 0.0) * _WaterFarData.x, _WaterFarData.w);
                if (seeds.z >= 0.0)
                {
                    float away = max(length(seeds.zw - cell) - 0.5, 0.0) * _WaterFarData.x;
                    float fade = saturate(1.0 - away / _WaterFarData.y);
                    result.y = LOAD_TEXTURE2D(_WaterFarTiles, seeds.zw).g * fade * fade;
                }
                return float4(result, 0, 0);
            }
            ENDHLSL
        }

        // 8: скругление карты по одной оси. Убирает складки расстояния у углов и выступов.
        Pass
        {
            Name "Far Rounding"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_WaterFarSource);
            float4 _WaterFarBlur; // шаг uv, сигмы расстояния и прозрачности в текселях

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((id << 1) & 2, id & 2);
                output.positionCS = UVToClip(output.uv);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 sigma = max(_WaterFarBlur.zw, 0.01);
                int reach = min((int)ceil(max(sigma.x, sigma.y) * 2.5), 40);
                float2 sum = 0.0;
                float2 total = 0.0;
                for (int i = -reach; i <= reach; i++)
                {
                    float2 weight = exp(-0.5 * i * i / (sigma * sigma));
                    sum += weight * SAMPLE_TEXTURE2D_LOD(_WaterFarSource, sampler_PointClamp, input.uv + _WaterFarBlur.xy * i, 0).xy;
                    total += weight;
                }
                return float4(sum / total, 0, 0);
            }
            ENDHLSL
        }
    }
}
