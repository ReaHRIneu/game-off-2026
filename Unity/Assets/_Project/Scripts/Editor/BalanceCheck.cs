using System.Collections.Generic;
using System.IO;
using GameOff.Game;
using UnityEditor;
using UnityEngine;
using Dt = GameOff.Data;

namespace GameOff.EditorTools
{
    /// <summary>
    /// 밸런스 점검(2026-11-29): 기존 자동 경로(W-031·W-036·W-038)를 이전 규칙과 D-145 새 규칙(탐색·함정·추적도 13)에서 각각 돌려 비교한다.
    /// 새 규칙은 GameSim.DebugInstantScan으로 「숙련자가 미리 탐색을 시작한」 경우를 흉내 낸다(탐색 시간만큼의 추적도는 매김).
    /// 의뢰별 방 수·함정 수·★3 추적도 기준과 「헛탐색 허용 횟수」도 계산한다. 결과는 Unity/Logs/balance-check.txt. [시뮬레이션]
    /// </summary>
    public static partial class Mvp1SmokeCheck
    {
        static readonly string[][] BalanceLevels =
        {
            new[] { "1-1", Old1LevelPath }, new[] { "1-2", Old2LevelPath }, new[] { "1-3", Old3LevelPath },
            new[] { "1-4", Old5LevelPath }, new[] { "1-5", Old6LevelPath }, new[] { "1-6", Old4LevelPath },
            new[] { "2-1", Fac1Path }, new[] { "2-2", Fac2Path }, new[] { "2-3", Fac3Path },
        };

        [MenuItem("GameOff/Balance Check (legacy vs D-145)")]
        public static void BalanceMenu()
        {
            var output = new List<string>();
            bool oldLegacy = GameSim.DebugLegacyRules, oldInstant = GameSim.DebugInstantScan;
            try
            {
                foreach (bool newRules in new[] { false, true })
                {
                    GameSim.DebugLegacyRules = !newRules;
                    GameSim.DebugInstantScan = newRules;
                    string tag = newRules ? "D145" : "LEGACY";
                    results.Clear();
                    W031RouteChecks();
                    W036RouteChecks();
                    W038RouteChecks();
                    foreach (string row in w031Table) output.Add(tag + " | " + row);
                    foreach (string row in w036Table) output.Add(tag + " | " + row);
                    foreach (string row in w038Table) output.Add(tag + " | " + row);
                    foreach (string line in results) if (line.StartsWith("FAIL")) output.Add(tag + " ROUTE-" + line);
                }
                GameSim.DebugLegacyRules = false;
                GameSim.DebugInstantScan = false;
                var settings = AssetDatabase.LoadAssetAtPath<Dt.GameSettings>("Assets/_Project/Data/GameSettings.asset");
                output.Add("SETTINGS | rate " + settings.trackingRatePerSecond + " /s | scan " + settings.scanSeconds + " s | trap +" + settings.trapPenalty + " | max " + settings.trackingMax);
                foreach (string[] lv in BalanceLevels)
                {
                    var data = AssetDatabase.LoadAssetAtPath<Dt.LevelData>(lv[1]);
                    var b = new Board(data);
                    int rooms = 0, operable = 0, traps = 0;
                    for (int f = 0; f < b.Floors; f++)
                        for (int c = 0; c < b.Cols; c++)
                        {
                            if (b.IsEmpty(f, c)) continue;
                            rooms++;
                            if (b.IsOperable(f, c)) operable++;
                            if (b.IsTrap(f, c)) traps++;
                        }
                    float scanCost = settings.trackingRatePerSecond * b.TrackingRateScale * settings.scanSeconds;
                    string limits = "";
                    foreach (var m in data.missions ?? new Dt.MissionDef[0])
                        if (m.kind == Dt.MissionKind.TraceLimit) limits += (limits.Length > 0 ? "," : "") + m.limit.ToString("0");
                    output.Add("LEVEL " + lv[0] + " | scanRule " + data.scanRule + " | rooms " + rooms + " | operable " + operable + " | traps " + traps
                        + " | rate scale " + b.TrackingRateScale.ToString("0.0") + " | scan cost " + scanCost.ToString("0.00")
                        + " | scan every room once " + (rooms * scanCost).ToString("0.0") + " (+traps " + (traps * settings.trapPenalty).ToString("0") + ")"
                        + " | TraceLimit " + (limits.Length > 0 ? limits : "-"));
                }
            }
            finally
            {
                GameSim.DebugLegacyRules = oldLegacy;
                GameSim.DebugInstantScan = oldInstant;
            }
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/balance-check.txt"));
            File.WriteAllLines(path, output);
            Debug.Log("[BALANCE] written " + output.Count + " lines -> " + path);
        }
    }
}
