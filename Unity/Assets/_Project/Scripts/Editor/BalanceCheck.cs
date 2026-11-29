using System.Collections;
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

        // ---------- D-152 행동 비용(검사 예상값 계산용) ----------
        static Dt.GameSettings Settings => AssetDatabase.LoadAssetAtPath<Dt.GameSettings>("Assets/_Project/Data/GameSettings.asset");
        static float OpCost => Settings.operateCost;
        static float BlockCost => Settings.blockedCost;
        static float BeatCost => Settings.beatCost;
        static float PushCost => Settings.pushCost;

        /// <summary>자동 확인 전용: 추적도를 바로 정한다(최대 근처 동작 확인용).</summary>
        static void SetTracking(GameSim s, float v) => typeof(GameSim).GetProperty("Tracking").GetSetMethod(true).Invoke(s, new object[] { v });

        /// <summary>D-152: 행동 비용(조작 시작·밀기·막힘·박자·함정 값)과 「+N」 알림(원인 칸 글·게이지 번쩍임·틱 소리).</summary>
        static IEnumerator D152Checks()
        {
            var set = Settings;
            Check("D-152 settings: Shift 6/s, trap 8, operate 2, push 3, beat 2, blocked 2",
                Near(set.trackingRatePerSecond, 6f, 0.0001f) && Near(set.trapPenalty, 8f, 0.0001f) && Near(set.operateCost, 2f, 0.0001f)
                && Near(set.pushCost, 3f, 0.0001f) && Near(set.beatCost, 2f, 0.0001f) && Near(set.blockedCost, 2f, 0.0001f));

            // 시뮬레이션(새 규칙, 탐색은 바로 끝냄): 1-1 A 끝 방(레일)
            bool legacy0 = GameSim.DebugLegacyRules;
            GameSim.DebugLegacyRules = false;
            GameSim.DebugInstantScan = true;
            var r = new Rig(Old1LevelPath);
            GameSim s = r.S;
            bool aimed = AimTo(r, 1, 0);
            float scan = set.trackingRatePerSecond * s.Board.TrackingRateScale * set.scanSeconds;
            r.Shift = true; s.ShiftHeld = true;
            bool op = Near(s.Tracking, scan + OpCost, 0.01f) && s.TraceSpikeSeq == 1 && s.LastSpikeCause == GameSim.TraceCause.Operate && Near(s.LastSpikeAmount, OpCost, 0.001f);
            float t0 = s.Tracking;
            bool pushed = s.TryPush(1, 0);
            bool push = pushed && Near(s.Tracking - t0, PushCost, 0.01f) && s.TraceSpikeSeq == 2 && s.LastSpikeCause == GameSim.TraceCause.Push && s.LastSpikeCell == s.LastMoveTo;
            t0 = s.Tracking;
            bool blockedTry = !s.TryPush(1, 0);
            bool blocked = blockedTry && Near(s.Tracking - t0, BlockCost, 0.01f) && s.TraceSpikeSeq == 3 && s.LastSpikeCause == GameSim.TraceCause.Blocked && Near(s.LastSpikeFrom, t0, 0.001f);
            r.Release();
            t0 = s.Tracking;
            r.Shift = true; s.ShiftHeld = true;   // 기억한 방: 탐색 비용 없이 조작 시작만
            bool again = Near(s.Tracking - t0, OpCost, 0.01f) && s.TraceSpikeSeq == 4;
            GameSim.DebugInstantScan = false;
            GameSim.DebugLegacyRules = legacy0;
            Check("D-152 sim (1-1 A end room): operate start +" + OpCost + " after the scan, push +" + PushCost + " (at the moved-to cell), blocked push +" + BlockCost + ", remembered room again = operate only (spike seq " + s.TraceSpikeSeq + ")",
                aimed && op && push && blocked && again);

            // 화면: 1-1에서 레일 방을 탐색해 찾으면 「+2 TRACE」 글·게이지 새 칸 번쩍임·틱 소리
            GameRenderer rd = view.Renderer;
            GameSim.DebugLegacyRules = false;
            shift = false;
            SetActiveRequest(2);
            view.DebugStartLevel(LoadLevel("Ch1Old_1.asset"));
            yield return Frames(3);
            yield return AimTo(1, 0);
            int snd0 = view.SpikeSounds, seq0 = Sim.TraceSpikeSeq, scanSnd0 = view.ScanSounds;
            shift = true;
            yield return WaitUntil(() => Sim.Scan == GameSim.ScanPhase.Found, "D-152 scan finds the rail room", 2000);
            yield return Frames(2);
            string text = rd.SpikeText;
            bool gauge = rd.SpikeGaugeDrawn;
            Check("D-152 screen: operate start shows '+2 " + Loc.T("marker.trace") + "' over the room, flashes the new gauge part, plays the tick (text " + (text ?? "null") + ", gauge " + gauge + ", sounds +" + (view.SpikeSounds - snd0) + ")",
                Sim.TraceSpikeSeq == seq0 + 1 && text == "+2 " + Loc.T("marker.trace") && gauge && view.SpikeSounds == snd0 + 1);
            CaptureW30("d152-01-spike");
            Check("2026-11-29 sfx: scanning the rail room plays the scan start (G09) and found (G10) sounds (+" + (view.ScanSounds - scanSnd0) + "), the cost tick is T09", view.ScanSounds == scanSnd0 + 2);
            next.Right = true;
            yield return Frames(3);
            CaptureW30("d152-02-push");
            double tw = Now; while (Now - tw < 1.2) yield return null;   // 시간 기준
            Check("D-152 screen: the '+N' text is gone after 0.9 s", rd.SpikeText == null);
            shift = false;
            yield return Frames(3);

            // ===== D-153 의뢰 안 별·결과 창 미션 판정 =====
            SetActiveRequest(2);
            view.DebugStartLevel(LoadLevel("Ch1Old_1.asset"));
            yield return Frames(3);
            Check("D-153 entering 1-1: all rating stars are off (panel stars " + rd.PanelStars + ", earned " + Sim.EarnedStars + ")", rd.PanelStars == 0 && Sim.EarnedStars == 0);
            GameSim.DebugInstantScan = true;   // 경로 스크립트는 숙련자 미리 탐색 모델(밸런스 점검과 같음)
            Rig rr = Old1Run(true, false, out bool okRoute, Sim);   // 화면의 Sim을 ★3 경로로 끝까지(단말 + 추적도 35 이하)
            GameSim.DebugInstantScan = false;
            Check("D-153 1-1 star-3 route on the view's sim: complete, terminal and TRACE mission done (peak " + Sim.PeakTracking.ToString("0.0") + " <= 35), earned stars 3",
                okRoute && Sim.Outcome == Outcome.Complete && Sim.MissionDone(1) && Sim.MissionDone(2) && Sim.EarnedStars == 3);
            for (int i = 0; i < 12 && view.CurrentPhase != GameView.Phase.Ended; i++)
            {
                yield return Frames(20);
                if (view.CurrentPhase == GameView.Phase.Ending) yield return Press("Enter");
            }
            double tr = Now; while (Now - tr < 1.5) yield return null;
            Check("D-153 result window lists each mission with its judgment (rows " + rd.ResultMissionRows + ")", view.CurrentPhase == GameView.Phase.Ended && rd.ResultMissionRows == 3);
            CaptureW30("d153-01-result");
            GameSim.DebugLegacyRules = legacy0;
        }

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
