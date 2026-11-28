// D-151: 엔진 조명. 방 그림 층(L1·L2)을 그린 뒤, 장치·인물·UI를 그리기 전에 한 번 적용한다.
// Pass 0(빛 필드): 반 해상도 텍스처에 빛 세기(a)와 빛 색(rgb)을 계산한다. 방 밖은 a = 0, 방 안은 a = 0.5 + 0.5 x 세기.
// Pass 1(합성): 세기를 3단계로 끊고 2px 격자 4x4 순서 디더로 어둠 점(빛이 약한 곳)·빛 색 점(빛이 센 곳)을 찍는다.
// 번짐·블러·반투명 섞기 없음(D-035): 점은 팔레트 색으로 바꿔 쓴다. 좌표는 RT px(왼쪽 위 원점).
Shader "GameOff/Light"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _LightTex ("Light", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off

        CGINCLUDE
        #include "UnityCG.cginc"
        #define MAXL 64
        #define MAXR 48
        float4 _Res;            // (RW, RH, 1/RW, 1/RH)
        float4 _Scene;          // 장면 뷰 RT px (x0, y0, x1, y1)
        float4 _LA[MAXL];       // 원뿔: (꼭짓점 x, y, 길이, 아래 반폭) / 타원: (가운데 x, y, 반지름 x, y)
        float4 _LB[MAXL];       // (선형 r, g, b, 세기 — 원뿔이면 음수)
        float4 _RR[MAXR];       // 방 사각형 RT px (x0, y0, x1, y1)
        float _LCount, _RCount;
        float4 _Prm;            // x 어둠 최대 밀도(빛 없는 방 안), y 빛 점 최대 밀도, z 원뿔 꼭짓점 반폭, w 세기 배율
        float4 _DarkCol;        // 어둠 점 색(선형)

        float2 RtPx(float2 uv) { return float2(uv.x * _Res.x, (1.0 - uv.y) * _Res.y); }
        ENDCG

        // ---------- Pass 0: 빛 필드 ----------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0

            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = RtPx(i.uv);
                if (p.x < _Scene.x || p.x >= _Scene.z || p.y < _Scene.y || p.y >= _Scene.w) return 0;
                bool inside = false;
                [loop] for (int r = 0; r < MAXR; r++)
                {
                    if (r >= (int)_RCount) break;
                    float4 q = _RR[r];
                    if (p.x >= q.x && p.x < q.z && p.y >= q.y && p.y < q.w) { inside = true; break; }
                }
                if (!inside) return 0;
                float level = 0; float3 col = 0;
                [loop] for (int k = 0; k < MAXL; k++)
                {
                    if (k >= (int)_LCount) break;
                    float4 a = _LA[k]; float4 b = _LB[k];
                    float v;
                    if (b.w < 0)
                    {
                        float t = (p.y - a.y) / max(a.z, 1.0);
                        float hw = lerp(_Prm.z, a.w, saturate(t));
                        v = (t < 0 || t > 1) ? 0 : saturate(1.0 - abs(p.x - a.x) / max(hw, 1.0)) * (1.0 - 0.45 * t);
                    }
                    else
                    {
                        float2 d = (p - a.xy) / max(a.zw, float2(1, 1));
                        v = saturate(1.0 - length(d));
                        v = v * (2.0 - v);   // 가운데를 조금 넓게
                    }
                    v *= abs(b.w) * _Prm.w;
                    level += v; col += b.rgb * v;
                }
                col = level > 0.0001 ? col / level : 0;
                return float4(col, 0.5 + 0.5 * saturate(level));
            }
            ENDCG
        }

        // ---------- Pass 1: 합성 ----------
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0

            sampler2D _MainTex;
            sampler2D _LightTex;

            // 4x4 순서 디더 값(0, 8, 2, 10 / 12, 4, 14, 6 / 3, 11, 1, 9 / 15, 7, 13, 5)을 표 없이 계산한다.
            // Web(WebGL2)에서 지역 배열 표가 0으로 읽혀 방 전체가 어둠 점·빛 색으로 덮이던 문제 수정(T-094).
            // 값 = (x^y의 1비트) x 8 + (y의 1비트) x 4 + (x^y의 2비트) x 2 + (y의 2비트)
            float Bayer4(float2 c)
            {
                float2 q = fmod(c, 4.0);
                float x0 = fmod(q.x, 2.0), x1 = floor(q.x * 0.5);
                float y0 = fmod(q.y, 2.0), y1 = floor(q.y * 0.5);
                float v = abs(x0 - y0) * 8.0 + y0 * 4.0 + abs(x1 - y1) * 2.0 + y1;
                return (v + 0.5) / 16.0;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = floor(RtPx(i.uv));
                float2 uv = float2((p.x + 0.5) * _Res.z, 1.0 - (p.y + 0.5) * _Res.w);
                float4 src = tex2Dlod(_MainTex, float4(uv, 0, 0));
                if (p.x < _Scene.x || p.x >= _Scene.z || p.y < _Scene.y || p.y >= _Scene.w) return src;
                // 빛 텍스처는 2px 칸 가운데를 읽는다(2px 격자 디더와 같은 칸)
                float2 cell = floor(p / 2.0);
                float2 luv = float2((cell.x * 2.0 + 1.0) * _Res.z, 1.0 - (cell.y * 2.0 + 1.0) * _Res.w);
                float4 L = tex2Dlod(_LightTex, float4(luv, 0, 0));
                if (L.a < 0.25) return src;                 // 방 밖(하늘·땅·빈 칸)은 그대로
                float lv = saturate((L.a - 0.5) * 2.0);
                float q = lv < 0.12 ? 0.0 : (lv < 0.45 ? 0.34 : (lv < 0.8 ? 0.67 : 1.0));   // 3단계(+없음)
                float dark = _Prm.x * (1.0 - q);
                if (Bayer4(cell) < dark) return float4(_DarkCol.rgb, src.a);
                float lit = _Prm.y * q;
                if (Bayer4(cell + float2(2, 1)) < lit) return float4(L.rgb, src.a);
                return src;
            }
            ENDCG
        }
    }
}
