using System.Collections.Generic;
using UnityEngine;

namespace GameOff.Game
{
    /// <summary>
    /// D-151 엔진 조명용 빛 데이터(Resources/room_lights.json, tools/art/extract_lights.py가 방 그림의 L3_light 레이어에서 자동 생성).
    /// 방 이름 -> 빛 이름(layout.json의 L3 키와 같음) -> 빛 하나. 좌표는 방 그림 px(= RT px, 640x384) 기준이다.
    /// </summary>
    public static class RoomLights
    {
        public struct Def
        {
            public bool Cone;      // true = 원뿔(x, y = 꼭짓점, A = 길이, B = 아래 반폭), false = 타원(x, y = 가운데, A·B = 반지름)
            public float X, Y, A, B;
            public Color32 Col;
            public float Intensity;
        }

        static Dictionary<string, Dictionary<string, Def>> rooms;

        /// <summary>읽어 둔 방 수(자동 확인용). 파일이 없으면 0.</summary>
        public static int RoomCount { get { Ensure(); return rooms.Count; } }

        public static bool TryGet(string room, string light, out Def def)
        {
            Ensure();
            def = default;
            return room != null && rooms.TryGetValue(room, out var m) && m.TryGetValue(light, out def);
        }

        static void Ensure()
        {
            if (rooms != null) return;
            rooms = new Dictionary<string, Dictionary<string, Def>>();
            var ta = Resources.Load<TextAsset>("room_lights");
            if (ta == null) { Debug.LogWarning("[RoomLights] Resources/room_lights.json 없음 — 엔진 조명 빛 없음"); return; }
            var root = MiniJson.Parse(ta.text) as MiniJson.Obj;
            var ro = root?.O("rooms");
            if (ro == null) return;
            foreach (string rn in ro.Keys)
            {
                var lo = ro.O(rn);
                var m = new Dictionary<string, Def>();
                foreach (string ln in lo.Keys)
                {
                    var o = lo.O(ln);
                    bool cone = o.S("type") == "cone";
                    var col = o.A("col");
                    m[ln] = new Def
                    {
                        Cone = cone,
                        X = F(o, "x"), Y = F(o, "y"),
                        A = cone ? F(o, "len") : F(o, "rx"),
                        B = cone ? F(o, "half") : F(o, "ry"),
                        Col = new Color32((byte)(double)col[0], (byte)(double)col[1], (byte)(double)col[2], 255),
                        Intensity = F(o, "i"),
                    };
                }
                rooms[rn] = m;
            }
        }

        static float F(MiniJson.Obj o, string k) => o.Get(k) is double d ? (float)d : 0f;
    }
}
