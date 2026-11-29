using System.Collections.Generic;
using System.Text;
using GameOff.Data;
using UnityEngine;

namespace GameOff.Game
{
    /// <summary>
    /// 의뢰(게임) 화면 그리기. 640x360 도트 캔버스 하나로 그린다(메뉴와 같은 경로).
    /// 좌표는 Art/recipes/ui_mvp.py 의 mockup()과 scene_building.py 의 game_mockup()과 같다. 바뀌지 않는 부분(배경·창 틀·패널)은 의뢰마다 한 번 그려
    /// 고정 층으로 저장하고, 매 프레임 그 위에 장면(측면 단면도를 카메라로 잘라 보여 줌)과 움직이는 것만 그린다. 화면 상태 관리는 GameView가 맡는다.
    /// </summary>
    public sealed class GameRenderer
    {
        readonly PortraitFx faceFx = new PortraitFx();
        /// <summary>W-050: 오른쪽 아래 초상의 눈 깜빡임·숨쉬기·말할 때 튐 상태(자동 확인이 읽는다).</summary>
        public PortraitFx FaceFx => faceFx;

        // 아트 팔레트(tools/art/artkit.py PIX)와 같은 값
        static readonly Color32 K = new Color32(18, 20, 38, 255);
        static readonly Color32 Pa = new Color32(10, 10, 24, 255);
        static readonly Color32 B3 = new Color32(104, 114, 140, 255);
        static readonly Color32 B4 = new Color32(50, 56, 74, 255);
        static readonly Color32 Rd = new Color32(240, 72, 102, 255);
        static readonly Color32 RdDim = new Color32(120, 36, 56, 255);   // D-143: 추적도 끝 칸 깜빡임(꺼진 쪽)
        static readonly Color32 Gn = new Color32(84, 224, 152, 255);
        static readonly Color32 Cy = new Color32(140, 210, 255, 255);
        static readonly Color32 Wh = new Color32(236, 246, 255, 255);
        static readonly Color32 Bb = new Color32(40, 96, 176, 255);

        // 오른쪽 패널 위치(목업의 px0, py0, pw)
        const int PX = 436, PY = 32, PW = 190;
        // 장면 뷰(목업 기준 16,48 ~ 427,307)
        public const int VX = 16, VY = 48, VW = GameSim.ViewW, VH = GameSim.ViewH;
        static readonly Color32 Gd = new Color32(36, 128, 92, 255);   // 출구 문(팔레트 g)
        const int MaxBubbleChars = 26;   // 말풍선 한 줄 최대 글자 수

        readonly PixelCanvas cv;
        Language layerLang;      // 고정 층을 만든 언어(바뀌면 다시 만든다, W-034)
        Board layerBoard;        // 고정 층을 만든 격자(의뢰가 바뀌면 다시 만든다)

        // ---------- 방 밀기 연출(W-014) ----------
        // 규칙의 위치는 누르는 순간 바뀐다(GameSim). 여기서는 그림이 옛 위치에서 새 위치로 따라가는 것만 30 FPS 틱 단위로 보여 준다.
        /// <summary>방 미끄러짐 틱 수(30 FPS 5틱 = 0.167초) [제안].</summary>
        public const int SlideTicks = 5;
        /// <summary>막힘 흔들림: 틱마다 좌우 논리 px(4틱 = 0.13초) [제안].</summary>
        static readonly int[] ShakeOffsets = { 2, -2, 2, -2 };
        /// <summary>자동 확인용: 0 이상이면 흔들림을 이 틱의 모양으로 멈춰 보여 준다.</summary>
        public int FreezeShakeTick = -1;

        GameSim slideSim;
        int slideReset;
        float[] roomOffX, roomOffY, roomStart;   // 방(정체 번호)마다: 옛 위치에서 남은 어긋남(논리 px)과 시작 시각
        int[] roomCell;                          // 방이 마지막으로 있던 칸
        float runOffX, runOffY, runStart;        // 방과 함께 옮겨진 대상의 어긋남
        int runSeen;
        int shakeRoom = -1;
        float shakeStart, frameNow;

        /// <summary>미끄러짐·흔들림을 모두 끝난 상태로 만든다(자동 확인 캡처용).</summary>
        public void FinishSlides()
        {
            if (roomStart != null) for (int i = 0; i < roomStart.Length; i++) roomStart[i] = -999f;
            runStart = -999f;
            shakeRoom = -1;
        }

        /// <summary>막힘 흔들림 시작: 흔들릴 방의 정체 번호(조준한 방).</summary>
        public void StartShake(int roomIndex)
        {
            shakeRoom = roomIndex;
            shakeStart = Time.realtimeSinceStartup;
        }

        float Progress(float start) => Mathf.Clamp01(Mathf.FloorToInt((frameNow - start) * 30f) / (float)SlideTicks);

        void UpdateSlides(GameSim sim)
        {
            Board b = sim.Board;
            int n = b.Floors * b.Cols;
            frameNow = Time.realtimeSinceStartup;
            if (slideSim != sim || slideReset != sim.ResetSeq || roomOffX == null || roomOffX.Length != n)
            {
                if (roomOffX == null || roomOffX.Length != n)
                {
                    roomOffX = new float[n]; roomOffY = new float[n]; roomStart = new float[n]; roomCell = new int[n];
                }
                for (int i = 0; i < n; i++) { roomOffX[i] = roomOffY[i] = 0f; roomStart[i] = -999f; roomCell[i] = sim.CellIndexOf(i); }
                runOffX = runOffY = 0f; runStart = -999f; runSeen = sim.TargetShiftSeq;
                slideSim = sim; slideReset = sim.ResetSeq;
                shakeRoom = -1;
                return;
            }
            int cols = b.Cols;
            for (int i = 0; i < n; i++)
            {
                int ci = sim.CellIndexOf(i);
                if (ci == roomCell[i]) continue;
                float k = 1f - Progress(roomStart[i]);
                roomOffX[i] = roomOffX[i] * k + (roomCell[i] % cols - ci % cols) * b.SectorW;
                roomOffY[i] = roomOffY[i] * k + (roomCell[i] / cols - ci / cols) * b.SectorH;
                roomStart[i] = frameNow;
                roomCell[i] = ci;
            }
            if (sim.TargetShiftSeq != runSeen)
            {
                float k = 1f - Progress(runStart);
                runOffX = runOffX * k - sim.TargetShiftDX;
                runOffY = runOffY * k - sim.TargetShiftDY;
                runStart = frameNow;
                runSeen = sim.TargetShiftSeq;
            }
        }

        int ShakeX(int roomIndex)
        {
            if (roomIndex != shakeRoom) return 0;
            int k = FreezeShakeTick >= 0 ? FreezeShakeTick : Mathf.FloorToInt((frameNow - shakeStart) * 30f);
            return k >= 0 && k < ShakeOffsets.Length ? ShakeOffsets[k] : 0;
        }

        /// <summary>그 방(원래 자리)을 지금 그릴 맵 x·y(논리 px, 칸 왼쪽 위 기준 + 미끄러짐 + 흔들림).</summary>
        int RoomX(GameSim sim, int floor, int col)
        {
            int i = floor * sim.Board.Cols + col;
            return sim.CellIndexOf(i) % sim.Board.Cols * sim.Board.SectorW + Mathf.RoundToInt(roomOffX[i] * (1f - Progress(roomStart[i]))) + ShakeX(i);
        }

        int RoomY(GameSim sim, int floor, int col)
        {
            int i = floor * sim.Board.Cols + col;
            return sim.Board.SectorTop(sim.CellIndexOf(i) / sim.Board.Cols) + Mathf.RoundToInt(roomOffY[i] * (1f - Progress(roomStart[i])));
        }

        /// <summary>자동 확인용: 이 방을 지금 그릴 맵 x·y(논리 px).</summary>
        public Vector2Int DebugRoomPos(GameSim sim, int floor, int col) => new Vector2Int(RoomX(sim, floor, col), RoomY(sim, floor, col));

        public GameRenderer(PixelCanvas canvas)
        {
            cv = canvas;
            cv.EnsureFxTextures();   // W-028: 점선·디더 무늬(코드 생성)
        }

        // ---------- P1 코드 연출(W-028, vfx-direction §2) ----------
        // 판정은 GameSim이 즉시 하고, 여기서는 값 변화(조준 칸·Shift·미션 완료·카운트다운 숫자)를 읽어 30 FPS 틱 단위 연출만 입힌다. 길이·거리는 Fx에 모았다.

        /// <summary>조준틀이 지금 그려지는 맵 위치와 도착할 위치(자동 확인용).</summary>
        public Vector2Int CursorMapPos { get; private set; }
        public Vector2Int CursorTargetPos { get; private set; }
        /// <summary>도착 틱에 모서리 4개를 반짝이는 중인지, 지금까지 반짝인 프레임 수(누계).</summary>
        public bool CursorFlash { get; private set; }
        public int CursorFlashFrames { get; private set; }
        /// <summary>설계도 겹침의 옆 어긋남(+4 누름, -4 뗌, 0 제자리)과 뗀 뒤 잔상을 그리는 중인지.</summary>
        public int BlueprintOffsetX { get; private set; }
        public bool BlueprintGhost { get; private set; }
        /// <summary>추적도 게이지 끝 칸 깜빡임이 적용 중인지(Shift를 누르는 동안)와 이번 프레임이 꺼진 쪽인지.</summary>
        public bool GaugeBlinkActive { get; private set; }
        public bool GaugeBlinkOff { get; private set; }
        /// <summary>장면 뷰 테두리 띠: 0 없음, 1 빨간 디더 1px(추적도 70% 이상), 2 빨간 실선 2px(카운트다운).</summary>
        public int EdgeBand { get; private set; }
        /// <summary>W-051: 카운트다운 숫자가 바뀐 뒤 앞 3틱 동안 true(세그먼트 강조). 앞 1틱은 패널 테두리 깜빡임(CountdownFlash).</summary>
        public bool CountdownPop { get; private set; }
        public bool CountdownFlash { get; private set; }
        /// <summary>W-051: 마지막으로 그린 카운트다운 패널·숫자 영역(논리 px)과 숫자 글자. 그린 적 없으면 크기 0.</summary>
        public RectInt CountdownPanelRect { get; private set; }
        public RectInt CountdownDigitsRect { get; private set; }
        public string CountdownText { get; private set; } = "";
        /// <summary>미션 체크 아이콘 연출이 시작된 횟수(누계)와 지금 그리는 중인 수.</summary>
        public int CheckPops { get; private set; }
        public int CheckActiveCount { get; private set; }
        /// <summary>실패 지점 빨간 사각형: 지금 켜진 쪽인지, 그린 프레임 수(누계).</summary>
        public bool FailRectOn { get; private set; }
        public int FailRectFrames { get; private set; }

        GameSim fxSim;
        int fxReset;
        Vector2Int aimSeen;
        Vector2 aimFrom, cursorPos;
        float aimStart = -999f;
        bool bpPrev;
        Vector2Int bpPrevCell, bpGhostCell;
        float bpInStart = -999f, bpOutStart = -999f;
        int cdSec;
        float cdStart = -999f;
        bool[] chkPrev;
        float[] chkStart;

        int FxTick(float start) => Fx.TickOf(frameNow - start);

        void UpdateFx(GameSim sim)
        {
            int nm = sim.MissionCount;
            Vector2Int aim = sim.Aim;
            var target = new Vector2Int(RoomX(sim, aim.y, aim.x), RoomY(sim, aim.y, aim.x));
            bool bp = sim.IsBlueprint(aim.y, aim.x);
            int cd = sim.CountdownActive ? Mathf.CeilToInt(sim.Countdown) : 0;
            if (fxSim != sim || fxReset != sim.ResetSeq || chkPrev == null || chkPrev.Length != nm)
            {
                fxSim = sim; fxReset = sim.ResetSeq;
                aimSeen = aim; aimStart = -999f; cursorPos = target;
                bpPrev = bp; bpPrevCell = aim; bpInStart = bpOutStart = -999f;
                cdSec = cd; cdStart = -999f;
                chkPrev = new bool[nm]; chkStart = new float[nm];
                for (int i = 0; i < nm; i++) { chkPrev[i] = sim.MissionDone(i); chkStart[i] = -999f; }
                // W-030: 표지·링·효과 없음 상태를 처음부터 시작한다
                useSeen = sim.UseSeq; ringCount = 0; mkPrevCount = 0; noEffStart = -999f; scanCancelSeen = sim.ScanCancelSeq;
            }
            else
            {
                if (bp && !bpPrev) StartNoEffect(sim);                                                             // W-030 F5
                if (sim.ScanCancelSeq != scanCancelSeen)                                                           // D-145: 탐색 취소 -> NO SIGNAL
                {
                    scanCancelSeen = sim.ScanCancelSeq;
                    noEffStart = frameNow; noEffRail = false; noEffCancel = true; noEffTrap = sim.LastCancelTrap;
                }
                UpdateUse(sim);                                                                                    // W-030 F3
                if (aim != aimSeen) { aimFrom = cursorPos; aimStart = frameNow; aimSeen = aim; }                     // 1-1
                if (bp && !bpPrev) bpInStart = frameNow;                                                           // 1-2
                else if (!bp && bpPrev) { bpOutStart = frameNow; bpGhostCell = bpPrevCell; }                       // 1-3
                if (cd != cdSec) { cdSec = cd; if (cd > 0) cdStart = frameNow; }                                   // 1-6
                for (int i = 0; i < nm; i++)                                                                       // 1-8: 진행 중에 완료된 미션만(최종 완료는 의뢰가 끝난다)
                {
                    bool d = sim.MissionDone(i);
                    if (d && !chkPrev[i] && sim.Outcome == Outcome.Running) { chkStart[i] = frameNow; CheckPops++; }
                    chkPrev[i] = d;
                }
            }
            bpPrev = bp; bpPrevCell = aim;

            // 1-1: 틱 0·1은 이전 위치에서 1/3·2/3 지점, 틱 2에 도착(도착 틱에 모서리 반짝)
            int k = aimStart > -900f ? FxTick(aimStart) : 99;
            cursorPos = k < Fx.AimMoveTicks ? Vector2.Lerp(aimFrom, target, (k + 1) / (float)(Fx.AimMoveTicks + 1)) : (Vector2)target;
            CursorMapPos = new Vector2Int(Mathf.RoundToInt(cursorPos.x), Mathf.RoundToInt(cursorPos.y));
            CursorTargetPos = target;
            CursorFlash = k >= Fx.AimMoveTicks && k < Fx.AimMoveTicks + Fx.AimFlashTicks;
            if (CursorFlash) CursorFlashFrames++;

            // 1-2·1-3: 누르면 +x에서 제자리로, 떼면 -x로 밀리며 2틱 더 그려진 뒤 사라짐
            BlueprintOffsetX = 0; BlueprintGhost = false;
            if (bp) { if (bpInStart > -900f && FxTick(bpInStart) < Fx.BlueprintSlideTicks) BlueprintOffsetX = Fx.BlueprintSlidePx; }
            else if (bpOutStart > -900f && FxTick(bpOutStart) < Fx.BlueprintSlideTicks) { BlueprintOffsetX = -Fx.BlueprintSlidePx; BlueprintGhost = true; }

            // 1-5·1-6
            EdgeBand = sim.Outcome != Outcome.Running ? 0 : (sim.CountdownActive ? 2 : (sim.Tracking >= sim.TrackingMax * Fx.WarnRatio ? 1 : 0));
            int cdTick = cd > 0 && cdStart > -900f ? FxTick(cdStart) : 99;
            CountdownPop = cdTick < Fx.CountdownPopTicks;
            CountdownFlash = cdTick < Fx.CountdownFlashTicks;

            // 1-4: Shift를 누르는 동안(추적도가 오르는 동안) 게이지 끝 칸 깜빡임. 켜짐 8틱·꺼짐 7틱(초당 2회)
            GaugeBlinkActive = sim.ShiftDraining && sim.Outcome == Outcome.Running && sim.Tracking > 0f && sim.Tracking < sim.TrackingMax;
            GaugeBlinkOff = GaugeBlinkActive && Fx.TickOf(frameNow) % Fx.GaugeBlinkPeriodTicks >= Fx.GaugeBlinkOnTicks;
        }

        // ---------- 조작 피드백(W-030, D-118) ----------
        // 판정은 GameSim이 즉시 한다. 여기서는 (F1) 누른 순간 바뀐 장치·밀린 방에 상태 표지, (F5) 바뀔 것이 없으면 회색 표지, (F3) 조력자가 바뀐 장치를 실제로
        // 이용한 순간(GameSim.UseSeq) 민트 링을 30 FPS 틱 단위로 그린다. 그리는 층은 설계도 겹침 위(L8 표시). 표지 배열은 미리 만들어 프레임마다 할당하지 않는다.

        static readonly Color32 BpBack = new Color32(18, 54, 118, 255);   // 팔레트 B(청사진 바탕)

        struct Marker
        {
            public int Key;
            public string Text;
            public int Cx, Bottom, W;          // 가운데 x, 표지 아래 y(스크린 논리 좌표), 폭
            public bool Gray;
            public bool Red;                   // D-150: 함정 등 위험 표지(빨강)
            public int Rx, Ry, Rw, Rh;         // 같이 반짝일 장치 그림·섹터 사각형(Rw 0이면 없음)
            public float Start;
            public int X, Y;                   // 겹침을 풀고 난 왼쪽 위
        }

        const int MaxMarkers = 24;
        readonly Marker[] mk = new Marker[MaxMarkers], mkPrev = new Marker[MaxMarkers];
        int mkCount, mkPrevCount;
        float noEffStart = -999f;
        bool noEffCancel;          // D-145: 지금 표지가 탐색 취소(NO SIGNAL)인가
        bool noEffTrap;            // D-147: 취소가 함정 때문인가(TRAP)
        int scanCancelSeen;
        bool noEffRail;
        int useSeen, ringCount;
        readonly float[] ringStart = new float[Fx.UseRingMax];
        readonly UseEvent[] ringEv = new UseEvent[Fx.UseRingMax];

        /// <summary>자동 확인용: 지금 그리는 표지 수와 i번째 표지의 글자·왼쪽 위·반짝임(나타난 뒤 2틱 안)·회색 여부.</summary>
        public int MarkerCount => mkCount;
        public string MarkerText(int i) => mk[i].Text;
        public Vector2Int MarkerPos(int i) => new Vector2Int(mk[i].X, mk[i].Y);
        public bool MarkerFlashing(int i) => FxTick(mk[i].Start) < Fx.MarkerFlashTicks;
        public bool MarkerGray(int i) => mk[i].Gray;
        /// <summary>자동 확인용: 표지가 새로 나타난 횟수(누계), 회색 표지(효과 없음·밀기 안내)를 그린 프레임 수(누계).</summary>
        public int MarkersAppeared { get; private set; }
        public int NoEffectFrames { get; private set; }
        /// <summary>자동 확인용: 링이 시작된 횟수(누계), 지금 그리는 링 수, 마지막 링 반지름(px)과 마지막 시작 사건.</summary>
        public int UseRingsStarted { get; private set; }
        public int UseRingActive { get; private set; }
        public int LastRingHalf { get; private set; }
        public UseKind LastRingKind { get; private set; }

        /// <summary>그 장치가 표지·반짝임 대상 종류인가.</summary>
        static bool Markable(ObjectKind k) => k == ObjectKind.Door || k == ObjectKind.Stairs || k == ObjectKind.Hatch || k == ObjectKind.Elevator || k == ObjectKind.Camera;

        /// <summary>Shift를 눌러 설계도 상태가 되었을 때, 현실과 다른 유효 상태의 장치(또는 섹터 전체 차단막)의 수.</summary>
        int ChangedCount(GameSim sim)
        {
            Board b = sim.Board;
            int n = 0;
            foreach (SectorObject o in b.Objects)
                if (Markable(o.Def.kind) && sim.ObjectOn(o) != o.Def.realityOn) n++;
            Vector2Int aim = sim.Aim;
            if (b.IsWhole(aim.y, aim.x) && !b.IsPeriodicLaser(aim.y, aim.x) && sim.SectorBlocked(aim.y, aim.x) != b.Blocked(aim.y, aim.x, false)) n++;
            return n;
        }

        /// <summary>F5: Shift를 눌렀는데 바뀌는 장치가 하나도 없으면 회색 표지를 0.6초 띄운다(레일 방이면 방 밀기 안내). 누른 순간 한 번만 판단한다.</summary>
        void StartNoEffect(GameSim sim)
        {
            if (sim.Outcome != Outcome.Running || ChangedCount(sim) > 0) return;
            if (sim.Board.HasClocks && sim.Board.HasClock(sim.Aim.y, sim.Aim.x)) return;   // W-035: 시계 방은 설계도 미리보기를 보여 주므로 「효과 없음」이 아니다
            noEffStart = frameNow;
            noEffCancel = false;
            noEffRail = sim.Board.HasRails && sim.Board.HasRail(sim.Aim.y, sim.Aim.x);
        }

        /// <summary>F3: GameSim이 남긴 새 사건마다 링을 시작한다. 같은 층·같은 자리의 이전 링은 끝낸다(새 연출이 이전 연출을 끝냄).</summary>
        void UpdateUse(GameSim sim)
        {
            if (sim.UseSeq < useSeen) useSeen = sim.UseSeq;
            while (useSeen < sim.UseSeq)
            {
                useSeen++;
                if (sim.UseSeq - useSeen >= GameSim.UseHistory) continue;
                UseEvent e = sim.UseAt(useSeen);
                for (int i = 0; i < ringCount; i++)
                    if (ringEv[i].Floor == e.Floor && Mathf.Abs(ringEv[i].X - e.X) <= Fx.UseRingSamePlacePx) ringStart[i] = -999f;
                int slot = -1;
                for (int i = 0; i < ringCount; i++) if (FxTick(ringStart[i]) >= Fx.UseRingTicks) { slot = i; break; }
                if (slot < 0)
                {
                    if (ringCount < Fx.UseRingMax) slot = ringCount++;
                    else slot = 0;
                }
                ringEv[slot] = e; ringStart[slot] = frameNow;
                UseRingsStarted++;
                LastRingKind = e.Kind;
            }
        }

        static int RingCenterY(Board b, UseEvent e)
        {
            switch (e.Kind)
            {
                case UseKind.LaserPassed:
                case UseKind.RoomBridged: return b.SectorTop(e.Floor) + b.SectorH / 2;
                case UseKind.CameraEvaded: return b.SectorTop(e.Floor) + 14;
                default: return b.FloorLineY(e.Floor) - 18;
            }
        }

        string MarkerTextOf(SectorObject o, bool on)
        {
            switch (o.Def.kind)
            {
                case ObjectKind.Elevator: return on ? Loc.T("marker.run") : Loc.T("marker.stop");
                case ObjectKind.Camera: return on ? Loc.T("marker.on") : Loc.T("marker.off");
                default: return on ? Loc.T("marker.open") : Loc.T("marker.closed");
            }
        }

        void AddMarker(int key, string text, int cx, int bottom, bool gray, int rx, int ry, int rw, int rh)
        {
            if (mkCount >= MaxMarkers) return;
            mk[mkCount++] = new Marker { Key = key, Text = text, Cx = cx, Bottom = bottom, W = PixelCanvas.TextWidth(text) + 2 * Fx.MarkerPadX + 2, Gray = gray, Rx = rx, Ry = ry, Rw = rw, Rh = rh };
        }

        /// <summary>모인 표지를 놓을 자리로 정하고(가운데 정렬, 장면 뷰 안으로 당김, 겹치면 위로 한 줄씩) 시작 시각을 이어 붙인다.</summary>
        void LayoutMarkers()
        {
            for (int i = 0; i < mkCount; i++)
            {
                Marker m = mk[i];
                m.Start = frameNow;
                bool isNew = true;
                for (int j = 0; j < mkPrevCount; j++) if (mkPrev[j].Key == m.Key) { m.Start = mkPrev[j].Start; isNew = false; break; }
                if (isNew) MarkersAppeared++;
                m.X = Mathf.Clamp(m.Cx - m.W / 2, VX + 1, VX + VW - m.W - 1);
                m.Y = m.Bottom - Fx.MarkerHeightPx;
                bool moved = true;
                for (int guard = 0; moved && guard < MaxMarkers; guard++)
                {
                    moved = false;
                    for (int j = 0; j < i; j++)
                    {
                        Marker o = mk[j];
                        if (m.X < o.X + o.W && o.X < m.X + m.W && m.Y < o.Y + Fx.MarkerHeightPx && o.Y < m.Y + Fx.MarkerHeightPx) { m.Y -= Fx.MarkerStepPx; moved = true; break; }
                    }
                }
                m.Y = Mathf.Max(m.Y, VY + 1);
                mk[i] = m;
            }
        }

        void DrawFeedback(GameSim sim, Board b, int cx, int cy, int cux, int cuy, int cuw)
        {
            mkCount = 0;
            Vector2Int aim = sim.Aim;
            if (sim.ShiftHeld && sim.Outcome == Outcome.Running)
            {
                if (sim.Pushed)
                {
                    // F1: 밀린 방(맞바꾼 방 포함)마다 위쪽 가운데에 MOVED
                    for (int n = 0; n < 2; n++)
                    {
                        int id = n == 0 ? sim.PushedRoom : sim.SwappedRoom;
                        if (id < 0) continue;
                        int rf = id / b.Cols, rc = id % b.Cols;
                        int sx = VX + RoomX(sim, rf, rc) - cx, sy = VY + RoomY(sim, rf, rc) - cy;
                        AddMarker(2000 + id, Loc.T("marker.moved"), sx + b.SectorW / 2, sy + 4 + Fx.MarkerHeightPx, false, sx, sy, b.SectorW, b.SectorH);
                    }
                }
                else if (sim.IsBlueprint(aim.y, aim.x))
                {
                    // F1: 현실과 유효 상태가 달라진 장치마다 그림 위쪽 4px 위에 표지
                    for (int i = 0; i < b.Objects.Count; i++)
                    {
                        SectorObject o = b.Objects[i];
                        if (!Markable(o.Def.kind) || !o.Def.drawSprite) continue;
                        bool on = sim.ObjectOn(o);
                        if (on == o.Def.realityOn) continue;
                        string key = Hi(ObjectKey(o));
                        if (key == null) continue;
                        int w = cv.WidthOf(key), h = cv.HeightOf(key);
                        int rx = RoomX(sim, o.Floor, o.Col) - b.SectorLeft(o.Col), ry = RoomY(sim, o.Floor, o.Col) - b.SectorTop(o.Floor);
                        int sx = VX + o.DrawAbsX - cx + rx;
                        int sy = o.Def.kind == ObjectKind.Camera ? VY + b.SectorTop(o.Floor) + ry + CeilLogic - cy : VY + b.FloorLineY(o.Floor) + ry - h - cy;
                        int bottom = sy - Fx.MarkerGapPx;
                        int roomTop = VY + RoomY(sim, o.Floor, o.Col) - cy;
                        if (bottom - Fx.MarkerHeightPx < roomTop) bottom = sy + h + Fx.MarkerGapPx + Fx.MarkerHeightPx;   // 방 위로 벗어나면(천장 카메라) 그림 아래에 둔다
                        AddMarker(i, MarkerTextOf(o, on), sx + w / 2, bottom, false, sx, sy, w, h);
                    }
                    if (b.IsWhole(aim.y, aim.x) && !b.IsPeriodicLaser(aim.y, aim.x) && sim.SectorBlocked(aim.y, aim.x) != b.Blocked(aim.y, aim.x, false))
                    {
                        int sx = VX + RoomX(sim, aim.y, aim.x) - cx, sy = VY + RoomY(sim, aim.y, aim.x) - cy;
                        AddMarker(1000 + aim.y * b.Cols + aim.x, sim.SectorBlocked(aim.y, aim.x) ? Loc.T("marker.on") : Loc.T("marker.off"), sx + b.SectorW / 2, sy + 4 + Fx.MarkerHeightPx, false, sx, sy, b.SectorW, b.SectorH);
                    }
                }
            }
            // W-035: Shift + 숫자를 누른 방(위쪽 가운데)에 +N 표지. 위상 오프셋이 0으로 돌아오면(Shift를 뗌) 사라진다
            if (sim.ShiftHeld && sim.Outcome == Outcome.Running && sim.PhaseN > 0 && sim.PhaseRoom >= 0)
            {
                int pf = sim.PhaseRoom / b.Cols, pc = sim.PhaseRoom % b.Cols;
                int px0 = VX + RoomX(sim, pf, pc) - cx, py0 = VY + RoomY(sim, pf, pc) - cy;
                AddMarker(4000, "+" + sim.PhaseN, px0 + b.SectorW / 2, py0 + 4 + Fx.MarkerHeightPx, false, px0, py0, b.SectorW, b.SectorH);
            }
            // F5: 효과 없음 / 레일 방 안내(조준틀 위쪽 가운데, 0.6초). 방이 밀리면 안내가 필요 없어 끝낸다
            if (sim.Pushed) noEffStart = -999f;   // 방을 밀면 안내는 끝(떼어 제자리로 돌아와도 다시 띄우지 않음)
            bool noEff = noEffStart > -900f && frameNow - noEffStart < Fx.NoEffectSeconds && sim.Outcome == Outcome.Running && !sim.Pushed;
            if (noEff)
            {
                AddMarker(3000, noEffCancel ? (noEffTrap ? Loc.T("marker.trap") : Loc.T("marker.no_signal")) : noEffRail ? Loc.T("marker.rail_hint") : Loc.T("marker.no_effect"), cux + cuw / 2, cuy - 2, !(noEffCancel && noEffTrap), 0, 0, 0, 0);
                if (noEffCancel && noEffTrap) mk[mkCount - 1].Red = true;   // D-150: 함정은 빨간 표지
            }

            LayoutMarkers();
            for (int i = 0; i < mkCount; i++)
            {
                Marker m = mk[i];
                bool flash = FxTick(m.Start) < Fx.MarkerFlashTicks;
                if (flash && m.Rw > 0) cv.Box(m.Rx - 1, m.Ry - 1, m.Rx + m.Rw, m.Ry + m.Rh, Wh);   // 장치 그림 테두리 1회 반짝
                cv.Fill(m.X, m.Y, m.W, Fx.MarkerHeightPx, m.Red ? RdDim : (m.Gray ? B4 : BpBack));
                cv.Box(m.X, m.Y, m.X + m.W - 1, m.Y + Fx.MarkerHeightPx - 1, flash ? Wh : (m.Red ? Rd : (m.Gray ? B3 : Cy)));
                cv.Text(m.X + 1 + Fx.MarkerPadX, m.Y + 2, m.Text, m.Red ? Wh : (m.Gray ? Cy : Wh));
                if (m.Gray) NoEffectFrames++;
            }
            for (int i = 0; i < mkCount; i++) mkPrev[i] = mk[i];
            mkPrevCount = mkCount;

            // F3: 민트 사각 링 — 장치(또는 섹터 가운데)에서 반지름 2px -> 10px로 퍼지며 0.3초 뒤 사라짐
            UseRingActive = 0;
            for (int i = 0; i < ringCount; i++)
            {
                int k = FxTick(ringStart[i]);
                if (k < 0 || k >= Fx.UseRingTicks) continue;
                int half = Fx.UseRingStartPx + k * (Fx.UseRingEndPx - Fx.UseRingStartPx) / (Fx.UseRingTicks - 1);
                int rx = VX + Mathf.RoundToInt(ringEv[i].X) - cx, ry = VY + RingCenterY(b, ringEv[i]) - cy;
                cv.Box(rx - half, ry - half, rx + half, ry + half, Gn);
                UseRingActive++;
                LastRingHalf = half;
            }
        }

        // ---------- 바깥 환경(W-011, D-103) ----------

        /// <summary>환경 이펙트 값(프리셋 10개). GameView가 넣는다. 없으면 환경 이펙트 없이 예전 배경 그림으로 그린다.</summary>
        public EnvironmentSet EnvSet;
        EnvironmentFx env;
        GameSim envSim;
        int envReset;
        bool forceEnv;
        TimeOfDay forceTime;
        Weather forceWeather;
        int envStep;
        /// <summary>지금 의뢰의 환경 이펙트(없으면 null). 자동 확인이 입자 배열·위치를 읽는다.</summary>
        public EnvironmentFx Env => env;
        /// <summary>이번 프레임 그리기 순서 번호(자동 확인용): 환경 입자(LE) 첫 그리기, 옥상 두 번째 입자, 오브젝트, 조력자. 안 그렸으면 0.</summary>
        public int StepLe, StepSecond, StepObjects, StepRunner;

        /// <summary>자동 확인용: 지금 의뢰의 시간대·날씨를 덮어쓴다(프리셋별 캡처·성능 측정). 입자 배열도 다시 만든다.</summary>
        public void DebugForceEnv(TimeOfDay time, Weather weather)
        {
            forceEnv = true; forceTime = time; forceWeather = weather;
            envSim = null;   // 다음 Draw에서 다시 만든다
        }

        /// <summary>자동 확인용: 덮어쓰기를 풀고 의뢰 데이터의 값으로 되돌린다.</summary>
        public void DebugClearForceEnv()
        {
            forceEnv = false;
            envSim = null;
        }

        EnvironmentFx BuildEnv(Board b)
        {
            if (EnvSet == null || b.Layout == null) return null;
            TimeOfDay t = forceEnv ? forceTime : b.TimeOfDay;
            Weather w = forceEnv ? forceWeather : b.Weather;
            EnvPreset p = EnvSet.Find(t, w);
            if (p == null) { Debug.LogError("[GameRenderer] 환경 프리셋이 없습니다: " + t + " " + w); return null; }
            return new EnvironmentFx(cv, b, p, EnvSet);
        }

        /// <summary>
        /// 환경 이펙트 갱신: 의뢰가 시작될 때 한 번 만들고(입자 배열 한 번 할당), 처음부터 다시 하면 같은 배열의 값만 되돌린다.
        /// 시간은 일시정지 중에만 멈춘다. 브리핑·종료 대화·결과 창 중에는 계속 흐른다(조력자 애니메이션과 같은 규칙).
        /// </summary>
        void UpdateEnv(GameView v, GameSim sim)
        {
            StepLe = StepSecond = StepObjects = StepRunner = 0;
            envStep = 0;
            if (envSim != sim)
            {
                envSim = sim;
                envReset = sim.ResetSeq;
                env = BuildEnv(sim.Board);
            }
            else if (envReset != sim.ResetSeq)
            {
                envReset = sim.ResetSeq;
                if (env != null) env.Reseed();
            }
            if (env == null) return;
            float dt = !v.GameFrozen ? Mathf.Min(Time.deltaTime, 0.1f) : 0f;
            env.Advance(dt);
            env.BeginFrame(sim.ShiftHeld, v.Progress.EnvFxReduced, VX * PixelCanvas.Z, VY * PixelCanvas.Z, (VX + VW) * PixelCanvas.Z, (VY + VH) * PixelCanvas.Z);
        }

        // ---------- 그리기 ----------

        public void Draw(GameView v)
        {
            GameSim sim = v.Sim;
            if (layerBoard != sim.Board || layerLang != Loc.Current || !cv.HasLayer) BuildLayer(v);
            cv.RestoreLayer();
            UpdateSlides(sim);
            UpdateFx(sim);
            UpdateEnv(v, sim);
            UpdateRunnerAnim(v, sim);

            DrawScene(v);
            if (v.Tut != null && (v.CurrentPhase == GameView.Phase.Playing || v.GameFrozen)) DrawTutorial(v);
            DrawRightPanel(v);
            DrawFace(v);
            DrawBottom(v);
            if (v.Tut != null && (v.CurrentPhase == GameView.Phase.Playing || v.GameFrozen)) DrawTutorialStep(v);   // W-033
            // 게임오버 창 뒤에 0.0 이 남지 않도록 진행 중일 때만 카운트다운 숫자를 그린다
            if (sim.CountdownActive && sim.Outcome == Outcome.Running)
            {
                DrawCountdown(sim);
                DrawTargetMarker(sim, markerTx, markerTy);   // W-051: 화면 밖 대상 표시가 패널에 가리지 않게 패널 위에 한 번 더 그린다
            }

            int viewOff = v.ViewOffTick;   // W-052 2단계: 게임오버 뒤 층 보기 영역만 CRT 꺼짐(게임오버 창은 그 위에 뜬다)
            if (viewOff >= 0) DrawCrtOff(VX, VY, VW, VH, viewOff, true);

            if (v.CurrentPhase == GameView.Phase.Paused) { if (v.GuideOpen) v.Menus.DrawGuide(v.GuidePageIds, v.GuidePage); else DrawPause(v); }   // W-049: 도움말은 일시정지 창 자리에 덮어 그린다
            else if (v.GameFrozen) v.DrawSettingsInGame(222, 171);   // W-019: 일시정지에서 연 설정 화면(일시정지 창 자리)
            else if (v.CurrentPhase == GameView.Phase.Ended) DrawResult(v);
            if (v.ScreenFxStage != 0) DrawScreenFx(v.ScreenFxStage, v.ScreenFxSeconds);   // W-052 4단계: 화면 전체 CRT 꺼짐 -> 검정 -> 켜짐
        }

        // ---------- W-052 게임오버 CRT 꺼짐·켜짐 ----------

        /// <summary>
        /// 사각형 (x, y, w, h) 안을 CRT 꺼짐 모양으로 덮는다(이미 그려진 그림 위에). tick 0~: 위아래로 줄어 가로선(밝은 가장자리) -> 가로선이 가운데 점으로 -> 점이 꺼지고 검정.
        /// 완전히 꺼진 뒤(tick이 Fx.ViewOffTicks 이상)에는 검정이며 scan이 true면 아주 옅은 주사선을 얹는다. 모두 30 FPS 틱 단위.
        /// </summary>
        void DrawCrtOff(int x, int y, int w, int h, int tick, bool scan)
        {
            int sq = Fx.ViewOffSqueezeTicks, ln = Fx.ViewOffLineTicks;
            if (tick < sq)
            {
                float q = Mathf.Clamp01((tick + 1) / (float)sq);
                int hgt = Mathf.Clamp(Mathf.RoundToInt(h * (1f - q)), 2, h) & ~1;
                int y0 = y + (h - hgt) / 2, y1 = y0 + hgt;
                cv.Fill(x, y, w, y0 - y, Pa);
                cv.Fill(x, y1, w, y + h - y1, Pa);
                cv.Fill(x, y0, w, 1, Wh);                                  // 줄어드는 가장자리의 밝은 선
                cv.Fill(x, y1 - 1, w, 1, Wh);
                return;
            }
            cv.Fill(x, y, w, h, Pa);
            int cx = x + w / 2, cy = y + h / 2;
            if (tick < sq + ln)
            {
                float p = 1f - (tick - sq + 1) / (float)(ln + 1);          // 가로선 폭이 줄어든다
                int lw = Mathf.Max(2, Mathf.RoundToInt(w * p)) & ~1;
                cv.Fill(cx - lw / 2, cy, lw, 1, Cy);
                int core = Mathf.Max(2, lw * 6 / 10) & ~1;
                cv.Fill(cx - core / 2, cy, core, 1, Wh);
            }
            else if (tick < Fx.ViewOffTicks)
            {
                int dw = tick == sq + ln ? 4 : 2;                           // 가운데 점이 작아지며 꺼진다
                cv.Fill(cx - dw / 2, cy, dw, 1, Wh);
            }
            else if (scan)
            {
                for (int yy = y + 1; yy < y + h; yy += 2) cv.FillAlpha(x, yy, w, 1, Cy, Fx.ViewOffScanAlpha);
            }
        }

        /// <summary>
        /// 게임오버 4단계 화면 전체 연출. stage 1: 지금 화면(게임오버 창 포함)이 전체 CRT 꺼짐, 2: 검정, 3: 가로선이 펼쳐진 뒤 위아래로 열려 재시작된 의뢰가 드러남(W-028 켜짐과 같은 모양).
        /// seconds는 그 단계가 시작된 뒤 지난 시간.
        /// </summary>
        public void DrawScreenFx(int stage, float seconds)
        {
            const int W = PixelCanvas.W, H = PixelCanvas.H, Z = PixelCanvas.Z;
            int t = Fx.TickOf(seconds);
            if (stage == 1) { DrawCrtOff(0, 0, W, H, t, false); return; }
            if (stage == 2) { cv.Fill(0, 0, W, H, Pa); return; }
            if (t < Fx.CrtLineTicks)
            {
                cv.Fill(0, 0, W, H, Pa);
                float p = Mathf.Clamp01((t + 1) / (float)Fx.CrtLineTicks);
                int w = Mathf.Max(2, Mathf.RoundToInt(W * p)) & ~1;
                cv.Fill((W - w) / 2, H / 2, w, 1, Cy);
                int core = Mathf.Max(2, w * 6 / 10) & ~1;
                cv.Fill((W - core) / 2, H / 2, core, 1, Wh);
                return;
            }
            float q = Mathf.Clamp01((t - Fx.CrtLineTicks + 1) / (float)Fx.CrtOpenTicks);
            int hgt = Mathf.Clamp(Mathf.RoundToInt(H * q), 2, H) & ~1;
            int y0 = (H - hgt) / 2, y1 = y0 + hgt;
            if (y0 <= 0) return;
            cv.Fill(0, 0, W, y0, Pa);
            cv.Fill(0, y1, W, H - y1, Pa);
            cv.Fill(0, y0, W, 1, Wh);
            cv.Fill(0, y1 - 1, W, 1, Wh);
            if (hgt < 2 * Fx.CrtEdgeRows + 2) return;
            string[] keys = { "fx/dith75_cy", "fx/dith50_cy", "fx/dith25_cy" };
            for (int i = 0; i < keys.Length; i++)
            {
                cv.TilePx(keys[i], 0, (y0 + 1 + i) * Z, W * Z, Z, 0, 0);
                cv.TilePx(keys[i], 0, (y1 - 2 - i) * Z, W * Z, Z, 0, 0);
            }
        }

        /// <summary>바뀌지 않는 부분을 그려 고정 층으로 저장한다.</summary>
        void BuildLayer(GameView v)
        {
            Board b = v.Sim.Board;
            cv.Blit("backgrounds/city_night_composite", 0, 0);
            cv.Nine("ui/window_frame", 8, 8, 624, 344);
            cv.Text(16, 15, Loc.T("game.header", v.Desk.Number(v.ActiveIndex)), Wh);
            cv.Blit("ui/icon_pause", 596, 11);
            cv.Blit("ui/badge_esc", 602, 17);

            // 장면 패널(안쪽 뷰는 매 프레임 DrawScene이 그린다)
            cv.Nine("ui/panel", 14, 32, 416, 278);
            cv.Text(22, Loc.Current == Language.Korean ? 36 : 38, Loc.T("game.floor_view", Loc.Tr(b.BuildingName)), Cy);

            // 얼굴 패널 틀(D-042, D-049)
            cv.Nine("ui/panel", PX, 182, PW, 128);
            Frame(PX + 6, 194, 102, 102);
            cv.Text(PX + 114, 196, Loc.T("game.hacker"), Cy);
            cv.Text(PX + 114, 206, Loc.T("game.unknown"), B3);

            // 아래 줄 틀
            cv.Nine("ui/panel", 14, 314, 200, 30);
            cv.Text(22, 320, Loc.T("game.trace"), Cy);
            cv.Nine("ui/panel", 220, 314, 406, 30);

            cv.SaveLayer();
            layerBoard = b;
            layerLang = Loc.Current;
        }

        /// <summary>2px 테두리 패널(ui/panel과 같은 모양, 안쪽 바탕만 어둡게). 초상 틀에 쓴다.</summary>
        void Frame(int x, int y, int w, int h)
        {
            cv.Fill(x, y, w, h, Pa);
            cv.Box(x, y, x + w - 1, y + h - 1, K);
            cv.Box(x + 1, y + 1, x + w - 2, y + h - 2, Bb);
            cv.Fill(x + 1, y + 1, 1, 1, Cy);
            cv.Fill(x + w - 2, y + 1, 1, 1, Cy);
            cv.Fill(x + 1, y + h - 2, 1, 1, Cy);
            cv.Fill(x + w - 2, y + h - 2, 1, 1, Cy);
        }

        // ---------- 조력자 애니메이션(W-009) ----------
        // 판정은 GameSim이 즉시 하고, 여기서는 그 결과(이동·기다림·해치 낙하)를 따라가며 그림만 고른다(animation-audit §3-1).

        public const string AnimWalk = "walk", AnimWait = "wait", AnimFall = "fall";
        /// <summary>지금 재생 중인 조력자 동작(walk·wait·fall). 자동 확인용.</summary>
        public string RunnerAnim { get; private set; } = AnimWait;
        /// <summary>지금 동작이 시작된 뒤 지난 시간(초). 자동 확인용.</summary>
        public float RunnerAnimTime { get; private set; }
        /// <summary>떨어짐을 끝까지 재생한 횟수(자동 확인용).</summary>
        public int FallsPlayed { get; private set; }
        /// <summary>마지막으로 그린 조력자 시트 이름(자동 확인용).</summary>
        public string RunnerSheet { get; private set; }
        GameSim animSim;
        int seenFalls;
        float fallTime = -1f;
        float lastRunnerX = float.NaN, walkHold;
        int lastRunnerFloor = -1;
        const float WalkHoldSeconds = 0.15f;   // 위치가 마지막으로 바뀐 뒤 걷기를 유지하는 시간

        static string SheetKey(string state, bool right) => "anim/runner64b_x2_" + state + (right ? "" : "_left") + "_sheet";

        void UpdateRunnerAnim(GameView v, GameSim sim)
        {
            if (animSim != sim) { animSim = sim; seenFalls = sim.FallCount; fallTime = -1f; RunnerAnim = AnimWait; RunnerAnimTime = 0f; lastRunnerX = sim.TargetX; lastRunnerFloor = sim.TargetFloor; walkHold = 0f; }
            if (sim.FallCount < seenFalls) { seenFalls = sim.FallCount; fallTime = -1f; }   // Reset으로 줄었음
            if (sim.FallCount > seenFalls) { seenFalls = sim.FallCount; fallTime = 0f; RunnerAnim = AnimFall; RunnerAnimTime = 0f; }

            // 일시정지 중에는 시간이 흐르지 않는다(그림이 멈춤). 브리핑·종료 대화 중에는 흐른다(떨어짐이 끝까지 재생됨)
            float dt = !v.GameFrozen ? Mathf.Min(Time.deltaTime, 0.1f) : 0f;
            string want;
            if (fallTime >= 0f)
            {
                fallTime += dt;
                string key = SheetKey(AnimFall, sim.TargetFacingRight);
                if (cv.IsSheet(key) && fallTime >= cv.SheetSeconds(key)) { fallTime = -1f; FallsPlayed++; want = null; }
                else want = AnimFall;
            }
            else want = null;
            // 실제로 위치가 바뀐 동안만 걷는다. 튜토리얼 멈춤·대화·결과 창처럼 진행(Step)이 멈춘 동안에는
            // 마지막 이동 값이 남아 있어도 기다림으로 돌아간다. 일시정지(dt 0)에는 유지돼 그림이 그대로 멈춘다
            bool moved = sim.TargetFloor != lastRunnerFloor || Mathf.Abs(sim.TargetX - lastRunnerX) > 0.0001f;
            lastRunnerX = sim.TargetX; lastRunnerFloor = sim.TargetFloor;
            if (moved) walkHold = WalkHoldSeconds;
            else walkHold = Mathf.Max(0f, walkHold - dt);
            if (want == null) want = sim.Outcome == Outcome.Running && sim.TargetMoving && walkHold > 0f ? AnimWalk : AnimWait;
            if (want != RunnerAnim) { RunnerAnim = want; RunnerAnimTime = 0f; }
            else RunnerAnimTime += dt;
        }

        void DrawRunner(GameSim sim, int tx, int ty)
        {
            string key = SheetKey(RunnerAnim, sim.TargetFacingRight);
            RunnerSheet = key;
            if (!cv.IsSheet(key))
            {
                cv.Blit(sim.TargetFacingRight ? "sprites/runner_right" : "sprites/runner_left", tx, ty);   // 시트가 없으면 이전 32px 그림
                return;
            }
            // 128px 프레임 = 논리 32x32. 이전 32px 그림과 같은 자리(몸 중심 x·바닥선)에 그린다.
            cv.BlitFrame(key, cv.FrameAt(key, RunnerAnimTime), tx, ty);
        }

        // ---------- 장면 ----------

        void DrawScene(GameView v)
        {
            GameSim sim = v.Sim;
            Board b = sim.Board;
            int cx = sim.CamX, cy = sim.CamY;

            cv.Fill(VX, VY, VW, VH, Pa);
            cv.SetClip(VX, VY, VW, VH);
            if (b.Layout != null) DrawLayout(sim, b, b.Layout, cx, cy);   // W-010: 방 레이어(L0~L3)
            else cv.BlitPart(b.BackgroundKey, cx, cy, VW, VH, VX, VY);

            // 현실 오브젝트(그림 아래 끝이 바닥선에 닿음). 방이 옮겨졌으면 오브젝트도 그 방과 함께(W-014)
            if (StepObjects == 0) StepObjects = ++envStep;
            foreach (SectorObject o in b.Objects)
            {
                if (!o.Def.drawSprite) continue;
                DrawObject(sim, b, o, cx, cy, RoomX(sim, o.Floor, o.Col) - b.SectorLeft(o.Col), RoomY(sim, o.Floor, o.Col) - b.SectorTop(o.Floor));
            }
            // 섹터 전체형: 지금 유효 상태에서 차단막이 켜져 있을 때만 그린다(꺼짐은 그리지 않음)
            for (int f = 0; f < b.Floors; f++)
                for (int c = 0; c < b.Cols; c++)
                {
                    if (!b.IsWhole(f, c)) continue;
                    int lt = LaserTransFrame(sim, b, f, c);
                    if (lt > 0)
                    {
                        string lk = Hi("objects/blocker_t" + lt);
                        if (cv.Has(lk)) { cv.Blit(lk, VX + RoomX(sim, f, c) - cx, VY + RoomY(sim, f, c) - cy); LastTransitionKey = lk; TransitionDraws++; continue; }
                    }
                    if (sim.SectorBlocked(f, c))
                        cv.Blit(Hi("objects/blocker_on"), VX + RoomX(sim, f, c) - cx, VY + RoomY(sim, f, c) - cy);
                }
            // W-010: 레이아웃의 L4 그림(주인공 방 문). 그림 아래 끝이 바닥선에 닿는다
            if (b.Layout != null)
            {
                SceneLayout.Prop[] props = b.Layout.Props;
                for (int i = 0; i < props.Length; i++)
                {
                    string pk = props[i].Key;
                    int dx = RoomX(sim, props[i].Floor, props[i].Col) - b.SectorLeft(props[i].Col), dy = RoomY(sim, props[i].Floor, props[i].Col) - b.SectorTop(props[i].Floor);
                    cv.Blit(pk, VX + b.SectorLeft(props[i].Col) + props[i].XPx / PixelCanvas.Z - cx + dx, VY + b.FloorLineY(props[i].Floor) - cv.HeightOf(pk) - cy + dy);
                }
            }

            DrawClockMarks(sim, b, cx, cy);   // W-035: 시계 표시(톱니)

            // 대상: 몸 중심 x를 가운데로, 그림 아래 끝이 바닥선에 닿음. 방과 함께 옮겨졌으면 방과 같이 미끄러진다(W-014)
            float runK = 1f - Progress(runStart);
            int tx = VX + Mathf.RoundToInt(sim.TargetX) - 16 - cx + Mathf.RoundToInt(runOffX * runK);
            int ty = VY + b.FloorLineY(sim.TargetFloor) - 32 - cy + Mathf.RoundToInt(runOffY * runK);
            if (StepRunner == 0) StepRunner = ++envStep;
            DrawRunner(sim, tx, ty);
            if (sim.AlertMarkLeft > 0f) DrawAlertMark(tx + 16, ty);   // W-016: 위험을 보고 돌아설 때·발각 때 머리 위 ! 0.5초
            DrawObstructFlash(sim, b, cx, cy);   // D-149: 방해 원인 방 빨간 테두리 깜빡임
            DrawWaitTag(sim, tx + 16, ty);       // D-149: 막혀 기다리는 동안 머리 위 원인 표지

            // 설계도 겹침(D-015): Shift를 누르는 동안 조준한 섹터 위에. 현실 그림은 아래에 그대로 보인다. 밀린 방은 현실 상태라 겹치지 않는다(W-014 R6).
            // W-028: Shift 누름은 4px 옆(+x)에서 들어오고, 뗌은 반대쪽(-x)으로 밀리며 2틱 더 그려진 뒤 사라진다
            Vector2Int aim = sim.Aim;
            int ax = RoomX(sim, aim.y, aim.x), ay = RoomY(sim, aim.y, aim.x);
            if (sim.IsBlueprint(aim.y, aim.x)) DrawBlueprint(b, aim, ax, ay, cx, cy, BlueprintOffsetX);
            else if (BlueprintGhost) DrawBlueprint(b, bpGhostCell, RoomX(sim, bpGhostCell.y, bpGhostCell.x), RoomY(sim, bpGhostCell.y, bpGhostCell.x), cx, cy, BlueprintOffsetX);
            // W-028 1-1: 조준틀은 이전 섹터에서 새 섹터로 보간 이동, 도착 틱에 모서리 4개 흰색 1px
            int cux = VX + CursorMapPos.x - cx, cuy = VY + CursorMapPos.y - cy;
            cv.Blit("objects/sector_cursor", cux, cuy);
            if (CursorFlash)
            {
                int cw = cv.WidthOf("objects/sector_cursor"), ch = cv.HeightOf("objects/sector_cursor");
                cv.Fill(cux, cuy, 1, 1, Wh); cv.Fill(cux + cw - 1, cuy, 1, 1, Wh);
                cv.Fill(cux, cuy + ch - 1, 1, 1, Wh); cv.Fill(cux + cw - 1, cuy + ch - 1, 1, 1, Wh);
            }
            DrawScan(sim, b, cx, cy, cux, cuy);   // D-145: 탐색 중 훑는 선·진행 막대, 탐색한 방 표시
            if (sim.ShiftHeld && sim.Outcome == Outcome.Running && b.HasClocks && b.HasClock(aim.y, aim.x) && !sim.Pushed) DrawPhasePreview(sim, ax - cx + VX, ay - cy + VY, b);   // W-035: 설계도 미리보기 +1·+2·+3박
            if (!v.InDialogue) DrawStartCount(sim);   // D-149: 출발 카운트 3·2·1 -> 출발!(D-150: 표지보다 먼저 그려 표지를 가리지 않음). D-153: 대화가 끝난 뒤에만 보임
            else StartCountDrawn = GoDrawn = false;
            DrawFeedback(sim, b, cx, cy, cux, cuy, cv.WidthOf("objects/sector_cursor"));   // W-030: 상태 표지·효과 없음·작동 링(설계도 겹침·조준틀 위)
            DrawTraceSpikes(sim, b, cx, cy);     // D-152: 한 번에 오른 추적도 「+N」(원인 칸 위, 설계도·표지보다 위)
            DrawChecks(sim, b, cx, cy, tx, ty);
            DrawFailRect(v, sim, b, cx, cy);
            if (b.HasClocks) DrawBeatBar(sim);   // W-035: 4칸 박자 표시
            cv.ClearClip();

            cv.Box(15, 47, 428, 308, Bb);
            DrawEdgeBand();
            markerTx = tx; markerTy = ty;   // W-051: 카운트다운 패널 위에 대상 표시를 다시 그릴 때 쓴다
            DrawTargetMarker(sim, tx, ty);
        }

        // ---------- 박자 시계·프레스(W-035, D-112). 임시 그림: 전부 코드로 그린다(정식 공장 그림은 S4) ----------

        /// <summary>자동 확인용: 박자 표시·톱니·프레스·미리보기를 그린 횟수(누계).</summary>
        public int BeatBarFrames { get; private set; }
        public int GearFrames { get; private set; }
        public int PressFrames { get; private set; }
        public int PreviewFrames { get; private set; }

        static readonly string[] GearRows =
        {
            "....#....",
            ".#.###.#.",
            "..#####..",
            ".###.###.",
            "####.####",
            ".###.###.",
            "..#####..",
            ".#.###.#.",
            "....#....",
        };

        /// <summary>시계 표시(톱니) 한 개: 한 줄씩 이어진 칸을 묶어 그린다.</summary>
        void DrawGear(int x, int y, Color32 c)
        {
            for (int r = 0; r < GearRows.Length; r++)
            {
                string row = GearRows[r];
                int c0 = -1;
                for (int i = 0; i <= row.Length; i++)
                {
                    bool on = i < row.Length && row[i] == '#';
                    if (on && c0 < 0) c0 = i;
                    else if (!on && c0 >= 0) { cv.Fill(x + c0, y + r, i - c0, 1, c); c0 = -1; }
                }
            }
        }

        /// <summary>시계 표시가 있는 방마다 오른쪽 위에 톱니. 조준한 방에서 Shift를 누르는 동안 노란색.</summary>
        void DrawClockMarks(GameSim sim, Board b, int cx, int cy)
        {
            if (!b.HasClocks) return;
            Vector2Int aim = sim.Aim;
            for (int f = 0; f < b.Floors; f++)
                for (int c = 0; c < b.Cols; c++)
                {
                    if (!b.HasClock(f, c) || !sim.TriggerShown(f, c)) continue;   // D-145: 탐색 규칙 의뢰는 찾은 방만
                    int sx = VX + RoomX(sim, f, c) - cx, sy = VY + RoomY(sim, f, c) - cy;
                    if (sy >= VY + VH || sy + b.SectorH <= VY || sx >= VX + VW || sx + b.SectorW <= VX) continue;
                    bool hot = sim.ShiftHeld && aim.x == c && aim.y == f;
                    DrawGear(sx + b.SectorW - 15, sy + 9, hot ? Yl : B3);
                    GearFrames++;
                }
        }

        /// <summary>프레스: 천장에서 내려온 막대 끝의 판. 올라가 있으면 머리 위, 내려오면 바닥선에 닿는다(내려온 쪽은 아래 가장자리에 빨간 선).</summary>
        void DrawPress(GameSim sim, Board b, SectorObject o, int cx, int cy, int roomDx, int roomDy)
        {
            PressFrames++;
            bool down = sim.PressDown(o);
            int half = Mathf.RoundToInt(BeatClock.PressHalfWidth);
            int mx = VX + Mathf.RoundToInt(o.AbsX) - cx + roomDx;
            int ceil = VY + b.SectorTop(o.Floor) + roomDy + CeilLogic - cy;
            int floorY = VY + b.FloorLineY(o.Floor) + roomDy - cy;
            const int plateH = 8;
            int top = down ? floorY - plateH : floorY - 42;
            if (top > ceil)
            {
                cv.Fill(mx - 2, ceil, 4, top - ceil, B4);
                cv.Fill(mx - 2, ceil, 1, top - ceil, B3);
            }
            cv.Fill(mx - half, top, half * 2, plateH, B3);
            cv.Box(mx - half, top, mx + half - 1, top + plateH - 1, K);
            for (int i = 1; i < half * 2 - 3; i += 6) cv.Fill(mx - half + i, top + plateH - 4, 3, 3, Yl);   // 위험 줄무늬
            if (down) cv.Fill(mx - half, floorY - 1, half * 2, 1, Rd);
        }

        /// <summary>작은 프레스 그림(미리보기·박자 표시용): 위 = 올라감(초록), 아래 = 내려옴(빨강).</summary>
        void DrawPressIcon(int x, int y, bool down, float alpha)
        {
            Color32 c = down ? Rd : Gn;
            cv.FillAlpha(x + 4, y, 2, down ? 6 : 2, c, alpha);
            cv.FillAlpha(x, y + (down ? 6 : 2), 10, 3, c, alpha);
        }

        /// <summary>작은 주기 레이저 그림(W-038): 양쪽 발사기 + 켜짐은 빨간 빔, 꺼짐은 점선(초록).</summary>
        void DrawLaserIcon(int x, int y, bool on, float alpha)
        {
            cv.FillAlpha(x, y, 2, 7, B3, alpha);
            cv.FillAlpha(x + 8, y, 2, 7, B3, alpha);
            if (on) cv.FillAlpha(x + 2, y + 2, 6, 3, Rd, alpha);
            else { cv.FillAlpha(x + 3, y + 3, 1, 1, Gn, alpha); cv.FillAlpha(x + 6, y + 3, 1, 1, Gn, alpha); }
        }

        /// <summary>박자 표시 막대의 칸 크기(W-038). 프레스가 있으면 프레스 줄, 주기 레이저가 있으면 레이저 줄을 더한다.</summary>
        static int BeatCellH(Board b, out bool press, out bool laser)
        {
            press = false; laser = b.HasPeriodicLasers;
            foreach (SectorObject o in b.Objects) if (o.Def.kind == ObjectKind.Press) { press = true; break; }
            return 4 + (press ? 9 : 0) + (laser ? 8 : 0) < 13 ? 13 : 4 + (press ? 9 : 0) + (laser ? 8 : 0);
        }

        /// <summary>튜토리얼 강조용: 박자 표시 막대 영역.</summary>
        RectInt BeatBarRect(Board b)
        {
            int ch = BeatCellH(b, out _, out _);
            return new RectInt(VX + 3, VY + 3, BeatClock.Beats * 17 + 1, ch + 2);
        }

        const int PreviewW = 26, PreviewH = 22, PreviewGap = 4;

        /// <summary>설계도 미리보기: 조준한 시계 방 위쪽에 「+1·+2·+3박 뒤」 프레스 상태 3칸(흐린 색). 숫자를 누르면 그 칸이 강조된다.</summary>
        void DrawPhasePreview(GameSim sim, int roomX, int roomY, Board b)
        {
            PreviewFrames++;
            int total = 3 * PreviewW + 2 * PreviewGap;
            int x0 = roomX + (b.SectorW - total) / 2, y0 = roomY + 4 + Fx.MarkerHeightPx + 3;
            for (int k = 1; k <= BeatClock.MaxPhase; k++)
            {
                int x = x0 + (k - 1) * (PreviewW + PreviewGap);
                bool sel = sim.PhaseN == k;
                cv.FillAlpha(x, y0, PreviewW, PreviewH, BpBack, sel ? 0.92f : 0.7f);
                cv.Box(x, y0, x + PreviewW - 1, y0 + PreviewH - 1, sel ? Wh : B3);
                cv.Text(x + (PreviewW - PixelCanvas.TextWidth("+" + k)) / 2, y0 + 3, "+" + k, sel ? Wh : B3);
                if (b.IsPeriodicLaser(sim.Aim.y, sim.Aim.x)) DrawLaserIcon(x + (PreviewW - 10) / 2, y0 + 12, sim.LaserOnAhead(k), sel ? 1f : 0.55f);   // W-038
                else DrawPressIcon(x + (PreviewW - 10) / 2, y0 + 12, sim.PressDownAhead(k), sel ? 1f : 0.55f);
            }
        }

        /// <summary>박자 표시: 장면 뷰 왼쪽 위에 4칸(주기). 칸마다 그 박의 프레스 상태, 지금 박은 파란 바탕·흰 테두리, 위상을 앞당기는 동안은 그 방이 보는 박에 노란 테두리를 더 그린다.</summary>
        void DrawBeatBar(GameSim sim)
        {
            BeatBarFrames++;
            const int cw = 16, gap = 1;
            int ch = BeatCellH(sim.Board, out bool hasPress, out bool hasLaser);
            int bx = VX + 4, by = VY + 4;
            int now = BeatClock.Slot(sim.Beat);
            int shifted = sim.PhaseN > 0 ? BeatClock.Slot(sim.Beat + sim.PhaseN) : -1;
            cv.Fill(bx - 1, by - 1, BeatClock.Beats * (cw + gap) + 1, ch + 2, K);
            for (int s = 0; s < BeatClock.Beats; s++)
            {
                int x = bx + s * (cw + gap);
                cv.Fill(x, by, cw, ch, s == now ? Bb : Pa);
                cv.Box(x, by, x + cw - 1, by + ch - 1, s == now ? Wh : B4);
                if (s == shifted) cv.Box(x + 1, by + 1, x + cw - 2, by + ch - 2, Yl);
                int iy = by + 2;
                if (hasPress) { DrawPressIcon(x + 3, iy, BeatClock.PressDownAt(s), 1f); iy += 9; }
                if (hasLaser) DrawLaserIcon(x + 3, iy, BeatClock.LaserOnAt(s), 1f);
            }
        }

        /// <summary>섹터 전체형 레이저 전환 프레임(1·2, 없으면 0): 누르는 순간 켜짐 -> 꺼짐이면 t1, t2 순으로, 뗀 순간 꺼짐 -> 켜짐이면 t2, t1 순으로.</summary>
        int LaserTransFrame(GameSim sim, Board b, int f, int c)
        {
            int tt = TransTick();
            if (tt < 0 || tt >= Fx.BlueprintSlideTicks) return 0;
            Vector2Int cell = BlueprintGhost ? bpGhostCell : sim.Aim;
            if (cell.y != f || cell.x != c || b.Blocked(f, c, false) == b.Blocked(f, c, true)) return 0;
            bool toBlocked = BlueprintGhost ? b.Blocked(f, c, false) : b.Blocked(f, c, true);
            return TransFrame(tt, !toBlocked);
        }

        void DrawBlueprint(Board b, Vector2Int cell, int ax, int ay, int cx, int cy, int off)
        {
            cv.Blit(Hi("objects/bp_sector"), VX + ax - cx + off, VY + ay - cy);
            if (b.IsWhole(cell.y, cell.x)) return;
            foreach (SectorObject o in b.Objects)
                if (o.Floor == cell.y && o.Col == cell.x) DrawBlueprintObject(b, o, cx, cy, ax - b.SectorLeft(cell.x) + off, ay - b.SectorTop(cell.y));
        }

        /// <summary>W-028 1-5·1-6: 장면 뷰 테두리 안쪽 띠. 1 = 빨간 디더 1px(한 칸 걸러 한 칸), 2 = 빨간 실선 2px.</summary>
        void DrawEdgeBand()
        {
            if (EdgeBand == 1)
            {
                const int z = PixelCanvas.Z;
                cv.TilePx("fx/dash_h_rd", VX * z, VY * z, VW * z, z, VX * z, VY * z);
                cv.TilePx("fx/dash_h_rd", VX * z, (VY + VH - 1) * z, VW * z, z, VX * z, (VY + VH - 1) * z);
                cv.TilePx("fx/dash_v_rd", VX * z, VY * z, z, VH * z, VX * z, VY * z);
                cv.TilePx("fx/dash_v_rd", (VX + VW - 1) * z, VY * z, z, VH * z, (VX + VW - 1) * z, VY * z);
            }
            else if (EdgeBand == 2)
            {
                int t = Fx.CountdownBandPx;
                cv.Fill(VX, VY, VW, t, Rd);
                cv.Fill(VX, VY + VH - t, VW, t, Rd);
                cv.Fill(VX, VY + t, t, VH - 2 * t, Rd);
                cv.Fill(VX + VW - t, VY + t, t, VH - 2 * t, Rd);
            }
        }

        /// <summary>W-028 1-8: 진행 중 완료된 미션의 지점(단말 등, 없으면 입장 섹터, 그것도 없으면 대상 머리 위)에 체크 아이콘이 4px 튀어 올랐다 사라진다.</summary>
        void DrawChecks(GameSim sim, Board b, int cx, int cy, int tx, int ty)
        {
            CheckActiveCount = 0;
            if (chkStart == null) return;
            for (int i = 0; i < chkStart.Length; i++)
            {
                if (chkStart[i] < -900f) continue;
                int k = FxTick(chkStart[i]);
                if (k < 0 || k >= Fx.CheckTicks) continue;
                MissionPoint(sim, b, i, cx, cy, tx, ty, out int x, out int y);
                int rise = Mathf.Min(Fx.CheckRisePx, k * Fx.CheckRisePx / Fx.CheckRiseTicks);
                cv.Blit("ui/checkbox_done", x, y - rise);
                CheckActiveCount++;
            }
        }

        void MissionPoint(GameSim sim, Board b, int i, int cx, int cy, int tx, int ty, out int x, out int y)
        {
            foreach (SectorObject o in b.Objects)
            {
                if (o.Def.mission != i || o.Def.kind == ObjectKind.Exit) continue;
                string key = Hi(ObjectKey(o));
                int w = key != null ? cv.WidthOf(key) : 9, h = key != null ? cv.HeightOf(key) : 0;
                int rx = RoomX(sim, o.Floor, o.Col) - b.SectorLeft(o.Col), ry = RoomY(sim, o.Floor, o.Col) - b.SectorTop(o.Floor);
                x = VX + o.DrawAbsX - cx + rx + w / 2 - 4;
                y = VY + b.FloorLineY(o.Floor) + ry - h - 11 - cy;
                return;
            }
            MissionDef m = sim.Missions[i];
            if (m.kind == MissionKind.EnterSector)
            {
                x = VX + RoomX(sim, m.floor, m.col) + b.SectorW / 2 - 4 - cx;
                y = VY + RoomY(sim, m.floor, m.col) + b.SectorH / 2 - 4 - cy;
                return;
            }
            x = tx + 16 - 4;   // 지점을 알 수 없으면 대상 머리 위
            y = ty - 12;
        }

        /// <summary>W-028 1-9: 실패 지점에 닿은 섹터 위에 빨간 반투명 사각형이 0.1초 켜짐·0.1초 꺼짐을 2번 깜빡인다(그 뒤 재시작은 GameView).</summary>
        void DrawFailRect(GameView v, GameSim sim, Board b, int cx, int cy)
        {
            FailRectOn = false;
            float fe = v.FailElapsed;
            if (fe < 0f) return;
            int k = Fx.TickOf(fe);
            FailRectOn = k < Fx.FailTotalTicks && k % (Fx.FailOnTicks + Fx.FailOffTicks) < Fx.FailOnTicks;
            if (!FailRectOn) return;
            FailRectFrames++;
            Vector2Int c = v.FailCell;
            cv.FillAlpha(VX + RoomX(sim, c.y, c.x) - cx, VY + RoomY(sim, c.y, c.x) - cy, b.SectorW, b.SectorH, Rd, Fx.FailAlpha);
        }

        const string CityKey = "backgrounds/city_night_composite";

        /// <summary>
        /// 방 레이어 그리기(W-010, 클립 안). 순서: L0 도시(시차 1/2) -> 지붕 띠 -> 땅 -> 섹터마다 L1 -> L2 -> 켜진 L3 전부(없으면 어둠).
        /// 보이는 섹터만 그리고, 그림 키는 SceneLayout이 미리 만든 문자열을 쓴다(프레임마다 문자열을 만들지 않음).
        /// </summary>
        void DrawLayout(GameSim sim, Board b, SceneLayout lay, int cx, int cy)
        {
            // L0: 도시 배경. 카메라 이동의 절반 속도. 640x360 그림 안에 머물게 잘라 경계에 빈칸이 생기지 않는다
            int px = Mathf.Clamp(cx / 2, 0, Mathf.Max(0, cv.WidthOf(CityKey) - VW));
            int py = Mathf.Clamp(cy / 2, 0, Mathf.Max(0, cv.HeightOf(CityKey) - VH));
            if (env != null)
            {
                // W-011: 하늘색(시간대·날씨별 위→아래 띠 디더) 위에 도시 건물 층(밤: 불 켜진 창 / 낮: 밝기 3단 색). 그리는 순서는 그대로 L0 단계
                env.DrawSky(cv, VX, VY, VW, VH);
                for (int ci = 0; ci < env.CityKeys.Length; ci++) cv.BlitPart(env.CityKeys[ci], px, py, VW, VH, VX, VY);
            }
            else cv.BlitPart(CityKey, px, py, VW, VH, VX, VY);

            // 지붕 띠(열마다)와 맵 아래 땅(earth 위쪽 groundHeight만큼, 열마다)
            int groundY = b.SectorTop(b.Floors);
            int groundH = lay.GroundPx / PixelCanvas.Z;
            for (int c = 0; c < b.Cols; c++)
            {
                int sx = VX + b.SectorLeft(c) - cx;
                if (sx >= VX + VW || sx + b.SectorW <= VX) continue;
                cv.Blit(lay.RoofKey, sx, VY - cy);
                cv.BlitPart(lay.EarthKey, 0, 0, b.SectorW, groundH, sx, VY + groundY - cy);
            }

            // W-014: 방이 없는 칸(원래 빈 칸, 또는 방이 밀려 나가 비어 있는 칸)은 어두운 바깥 배경 단색(팔레트 K)
            for (int f = 0; f < b.Floors; f++)
            {
                int sy = VY + b.SectorTop(f) - cy;
                if (sy >= VY + VH || sy + b.SectorH <= VY) continue;
                for (int c = 0; c < b.Cols; c++)
                {
                    int sx = VX + b.SectorLeft(c) - cx;
                    if (sx >= VX + VW || sx + b.SectorW <= VX) continue;
                    if (b.IsEmpty(f, c) || sim.RoomIndexAt(f, c) < 0) cv.Fill(sx, sy, b.SectorW, b.SectorH, K);
                }
            }

            // D-151: 엔진 조명을 쓰면 빛 그림(L3_light·L3_dark) 대신 빛 데이터를 모아 방 층을 다 그린 뒤 한 번에 입힌다
            bool engineLight = EngineLighting && cv.LightingSupported;
            elCount = 0; elRooms = 0;

            // 섹터(방): 정체(원래 자리)마다 지금 칸 위치에 그린다. 화면에 보이는 것만
            for (int f = 0; f < b.Floors; f++)
            {
                for (int c = 0; c < b.Cols; c++)
                {
                    SceneLayout.SectorView v = lay.Sector(f, c);
                    if (v == null) continue;
                    int sx = VX + RoomX(sim, f, c) - cx, sy = VY + RoomY(sim, f, c) - cy;
                    if (sy >= VY + VH || sy + b.SectorH <= VY || sx >= VX + VW || sx + b.SectorW <= VX) continue;
                    if (v.Room == null) { cv.Blit(v.Tile, sx, sy); continue; }
                    // W-011: 창 구멍이 있는 방은 L0 위·L1 아래에 환경 입자(LE), L1 위에 유리 물방울, 옥상(지붕 없는 방)은 L2 위에 입자 한 번 더.
                    // 환경 밝기(실내 어둠·창 빛)는 L2 위·L3 조명 아래(lighting-shading §4: 조명·어둠은 L4 아래).
                    int slot0 = 0, slotN = 0, ox = sx * PixelCanvas.Z, oy = sy * PixelCanvas.Z;
                    if (env != null) env.SlotRange(f, c, out slot0, out slotN);
                    for (int si = slot0; si < slot0 + slotN; si++)
                        if (env.DrawLe(cv, si, ox, oy) > 0 && StepLe == 0) StepLe = ++envStep;
                    cv.Blit(v.Room.L1, sx, sy);
                    for (int si = slot0; si < slot0 + slotN; si++) env.DrawGlass(cv, si, ox, oy);
                    cv.Blit(v.Room.L2, sx, sy);
                    for (int si = slot0; si < slot0 + slotN; si++)
                        if (env.DrawSecond(cv, si, ox, oy) > 0 && StepSecond == 0) StepSecond = ++envStep;
                    if (env != null) env.DrawRoomLight(cv, v.Room, ox, oy);
                    if (engineLight)
                    {
                        if (v.OnCount == 0) cv.Blit(v.Room.Dark, sx, sy);   // 불이 모두 꺼진 방의 어둠 그림은 엔진 조명에서도 그린다(빛이 아니라 어둠, T-039)
                        CollectLights(v, ox, oy, b);
                        continue;   // 레일은 조명을 입힌 뒤 그린다(빛·어둠 점이 레일을 덮지 않게)
                    }
                    for (int i = 0; i < v.LightKeys.Length; i++)
                        if (v.LightOn[i]) cv.Blit(v.LightKeys[i], sx, sy);
                    if (v.OnCount == 0) cv.Blit(v.Room.Dark, sx, sy);
                    if (b.HasRail(f, c) && sim.TriggerShown(f, c)) DrawRail(b, sx, sy);   // D-145: 탐색 규칙 의뢰는 찾은 방만
                }
            }
            if (engineLight)
            {
                const int Z = PixelCanvas.Z;
                cv.ApplyLighting(elA, elB, elCount, elR, elRooms, new Vector4(VX * Z, VY * Z, (VX + VW) * Z, (VY + VH) * Z),
                    new Vector4(LightDarkDensity, LightDotDensity, LightConeApexHalf, LightGain), Pa);
                EngineLightFrames++;
                for (int f = 0; f < b.Floors; f++)
                    for (int c = 0; c < b.Cols; c++)
                    {
                        if (!b.HasRail(f, c) || !sim.TriggerShown(f, c) || lay.Sector(f, c)?.Room == null) continue;
                        int sx = VX + RoomX(sim, f, c) - cx, sy = VY + RoomY(sim, f, c) - cy;
                        if (sy >= VY + VH || sy + b.SectorH <= VY || sx >= VX + VW || sx + b.SectorW <= VX) continue;
                        DrawRail(b, sx, sy);
                    }
            }

            // W-016: 켜진 감시 카메라의 구역마다 감시 빛(빨간 줄무늬·스캔라인). 방 레이어(L3·어둠·레일) 위, L4 오브젝트 아래. 구역은 카메라 방과 함께 옮겨진다
            if (cv.Has(ZoneKey))
                for (int i = 0; i < sim.CameraCount; i++)
                {
                    SectorObject cam = sim.CameraAt(i);
                    if (!sim.CameraOn(cam)) continue;
                    int zf = sim.CameraZone(cam, out float zl, out float zr);
                    int n = Mathf.RoundToInt((zr - zl) / b.SectorW);
                    int sy = VY + RoomY(sim, cam.Floor, cam.Col) - cy;
                    if (sy >= VY + VH || sy + b.SectorH <= VY) continue;
                    for (int k = 0; k < n; k++)
                    {
                        int sx = VX + RoomX(sim, cam.Floor, cam.Col) + k * b.SectorW - cx;
                        if (sx >= VX + VW || sx + b.SectorW <= VX) continue;
                        cv.Blit(ZoneKey, sx, sy);
                    }
                }
        }

        const string ZoneKey = "objects128/surveil_zone";
        static readonly Color32 Yl = new Color32(240, 210, 90, 255);   // 팔레트 Y

        /// <summary>조력자 머리 위 ! 표시(W-016): 어두운 상자 + 빨간 테두리 + 노란 ! 글자(기존 5x7 글꼴). cx는 조력자 몸 중심 x, top은 그림 위 끝.</summary>
        void DrawAlertMark(int cx, int top)
        {
            cv.Fill(cx - 4, top - 11, 9, 11, K);
            cv.Box(cx - 4, top - 11, cx + 4, top - 1, Rd);
            cv.Text(cx - 2, top - 9, "!", Yl);
        }

        const string RailKey = "rooms128/common/rail";

        // ---------- D-151 엔진 조명 ----------

        /// <summary>엔진 조명을 쓰는가(끄면 이전 방식: 방 그림의 빛·어둠 레이어). 셰이더를 못 쓰는 환경에서도 이전 방식으로 돌아간다.</summary>
        public static bool EngineLighting = true;
        /// <summary>빛이 없는 곳 어둠 점 밀도, 가장 밝은 곳 빛 점 밀도, 원뿔 꼭짓점 반폭(RT px), 세기 배율 [제안]</summary>
        public static float LightDarkDensity = 0.08f, LightDotDensity = 0.35f, LightConeApexHalf = 24f, LightGain = 1.3f;
        /// <summary>자동 확인용: 엔진 조명을 입힌 프레임 수.</summary>
        public int EngineLightFrames { get; private set; }
        readonly Vector4[] elA = new Vector4[PixelCanvas.MaxLights], elB = new Vector4[PixelCanvas.MaxLights], elR = new Vector4[PixelCanvas.MaxLightRooms];
        int elCount, elRooms;

        /// <summary>방 하나의 켜진 빛과 방 사각형(RT px)을 모은다. ox·oy = 방 그림 왼쪽 위 RT px.</summary>
        void CollectLights(SceneLayout.SectorView v, int ox, int oy, Board b)
        {
            const int Z = PixelCanvas.Z;
            if (elRooms < elR.Length) elR[elRooms++] = new Vector4(ox, oy, ox + b.SectorW * Z, oy + b.SectorH * Z);
            for (int i = 0; i < v.LightNames.Length && elCount < elA.Length; i++)
            {
                if (!v.LightOn[i] || !RoomLights.TryGet(v.Room.Name, v.LightNames[i], out var d)) continue;
                Color lin = ((Color)d.Col).linear;
                elA[elCount] = new Vector4(ox + d.X, oy + d.Y, d.A, d.B);
                elB[elCount] = new Vector4(lin.r, lin.g, lin.b, d.Cone ? -d.Intensity : d.Intensity);
                elCount++;
            }
        }

        /// <summary>
        /// 밀기 표시(레일) 최종 그림(W-015): 천장·바닥 슬래브 구역만 그린 640x384 그림을 섹터 위에 한 번 그린다.
        /// </summary>
        void DrawRail(Board b, int sx, int sy)
        {
            cv.Blit(RailKey, sx, sy);
        }

        /// <summary>자동 확인용(D-145): 지금 프레임에 탐색 중 연출을 그렸는가, 탐색 표시를 그린 방 수.</summary>
        public bool ScanFxDrawn { get; private set; }
        public int ScanMarksDrawn { get; private set; }

        /// <summary>
        /// D-145 탐색 연출: 탐색 중에는 조준틀 안을 위에서 아래로 훑는 선과 틀 위 진행 막대(민트).
        /// 탐색한 방에는 왼쪽 위에 작은 표시 — 찾음 = 민트 네모, 없음 = 회색 줄. 탐색 규칙이 없는 의뢰는 아무것도 그리지 않는다.
        /// </summary>
        void DrawScan(GameSim sim, Board b, int cx, int cy, int cux, int cuy)
        {
            ScanFxDrawn = false; ScanMarksDrawn = 0;
            if (!sim.ScanRule) return;
            for (int f = 0; f < b.Floors; f++)
                for (int c = 0; c < b.Cols; c++)
                {
                    if (!sim.Scanned(f, c)) continue;
                    int sx = VX + RoomX(sim, f, c) - cx, sy = VY + RoomY(sim, f, c) - cy;
                    if (sy >= VY + VH || sy + b.SectorH <= VY || sx >= VX + VW || sx + b.SectorW <= VX) continue;
                    // D-150: 9x9 아이콘(찾음 = 민트 체크, 없음 = 회색 빈 원, 함정 = 빨간 경고 삼각형)
                    DrawIcon(sim.ScanFound(f, c) ? IconFound : sim.ScanTrap(f, c) ? IconTrap : IconNone, sx + 5, sy + 6);
                    ScanMarksDrawn++;
                }
            int cw = cv.WidthOf("objects/sector_cursor"), ch = cv.HeightOf("objects/sector_cursor");
            // D-150: 탐색이 끝난 순간 결과 반짝임 0.3초(찾음 = 민트 모서리, 없음 = 회색 잡음 점)
            if (scanSim != sim) { scanSim = sim; scanDoneSeen = sim.ScanDoneSeq; scanDoneStart = -999f; }
            if (sim.ScanDoneSeq < scanDoneSeen) scanDoneSeen = sim.ScanDoneSeq;
            if (sim.ScanDoneSeq != scanDoneSeen) { scanDoneSeen = sim.ScanDoneSeq; scanDoneStart = frameNow; scanDoneFound = sim.Scan == GameSim.ScanPhase.Found; }
            float dt = frameNow - scanDoneStart;
            if (dt >= 0f && dt < 0.3f)
            {
                if (scanDoneFound) Corners(cux, cuy, cw, ch, 6, Gn);
                else
                {
                    int seed = Mathf.FloorToInt(dt * 30f) * 7919;
                    for (int i = 0; i < 40; i++)
                    {
                        int h = (seed + i * 2654435) & 0x7fffffff;
                        cv.Fill(cux + 2 + (h % Mathf.Max(1, cw - 6)) / 2 * 2, cuy + 2 + (h / 977 % Mathf.Max(1, ch - 6)) / 2 * 2, 2, 2, B3);
                    }
                }
            }
            if (sim.Scan != GameSim.ScanPhase.Scanning || sim.Outcome != Outcome.Running) return;
            float p = sim.ScanProgress;
            int ly = cuy + 2 + Mathf.RoundToInt((ch - 5) * p);
            // 훑는 선(2px 밝은 선 + 위로 디더 꼬리 4줄)
            for (int k = 1; k <= 4; k++)
            {
                int ty2 = ly - k * 2;
                if (ty2 <= cuy + 1) break;
                for (int x = cux + 2 + (k % 2) * 2; x < cux + cw - 2; x += 4) cv.Fill(x, ty2, 2, 1, k <= 2 ? Cy : Bb);
            }
            cv.Fill(cux + 2, ly, cw - 4, 2, Cy);
            // 모서리 괄호 깜빡임 + 진행 막대
            if (Mathf.FloorToInt(frameNow * 8f) % 2 == 0) Corners(cux, cuy, cw, ch, 6, Cy);
            cv.Fill(cux + 2, cuy - 5, cw - 4, 3, K);
            cv.Fill(cux + 3, cuy - 4, Mathf.RoundToInt((cw - 6) * p), 1, Cy);
            ScanFxDrawn = true;
        }

        // ---------- 튜토리얼 안내 상자(W-005) ----------

        /// <summary>
        /// 장면 패널 위쪽 안쪽에 안내 상자(ui/panel 9-slice + 글자 + 키 배지)를 띄운다. LOG 탭 대화가 아니다(D-045).
        /// 추적도가 최대치면 TRACE MAX 경고가 단계 문구를 대신한다.
        /// </summary>
        void DrawTutorial(GameView v)
        {
            // W-033: 단계 안내는 DrawTutorialStep(어둡게 + 네온 + 말풍선)이 맡는다. 이 상자는 실패 재시작 안내·추적도 최대 경고만 보인다
            GameSim sim = v.Sim;
            string text = v.Tut.Text(sim);
            if (string.IsNullOrEmpty(text)) return;
            int w = 8 + PixelCanvas.TextWidth(text) + 8, h = 21;
            int x = VX + (VW - w) / 2, y = VY + 6;
            cv.Nine("ui/panel", x, y, w, h);
            cv.Text(x + 8, y + 7, text, v.Tut.Warning(sim) ? Rd : Wh);
        }

        // ---------- 조작 튜토리얼 단계(W-033, D-122) ----------
        // 화면 전체에 검정 반투명(알파 0.55)을 덮고 강조 영역만 뚫는다. 영역 둘레에 시안 네온 2px(초당 1회 밝기 맥동) + 바깥 1px 흐린 빛,
        // 가까이(가리지 않는 쪽)에 말풍선 틀 + 문구 + 키 배지. 틀린 키를 누르면 배지가 2틱 흔들린다. 걷힐 때는 0.15초에 옅어진다.

        public const float TutorialDimAlpha = 0.55f;
        public const int MinFocusVisible = 16;
        static readonly Color32 NeonDim = new Color32(56, 150, 170, 255), NeonBright = new Color32(140, 210, 255, 255);   // 팔레트 c·C
        static readonly Color32 Black = new Color32(0, 0, 0, 255);

        /// <summary>자동 확인용: 마지막으로 그린 강조 영역(논리 좌표, 최대 2개)과 말풍선 사각형.</summary>
        public readonly List<RectInt> TutorialHoles = new List<RectInt>();
        public RectInt TutorialBubble { get; private set; }
        public int TutorialDimDraws { get; private set; }

        RectInt FocusRect(GameView v, TutorialFocus kind, int floor, int col)
        {
            Board b = v.Sim.Board;
            switch (kind)
            {
                case TutorialFocus.Scene: return new RectInt(VX, VY, VW, VH);
                case TutorialFocus.Trace: return new RectInt(62, 315, 152, 17);
                case TutorialFocus.Mission: return new RectInt(PX, PY, PW, 145);
                case TutorialFocus.Room:
                    int ci = v.Sim.CellIndexOf(floor * b.Cols + col);
                    return v.CellRect(new Vector2Int(ci % b.Cols, ci / b.Cols));
                case TutorialFocus.Cell: return v.CellRect(new Vector2Int(col, floor));
                case TutorialFocus.BeatBar: return BeatBarRect(b);
            }
            return new RectInt(0, 0, 0, 0);
        }

        static bool Overlaps(RectInt a, RectInt b, int pad) =>
            a.x < b.xMax + pad && a.xMax + pad > b.x && a.y < b.yMax + pad && a.yMax + pad > b.y;

        void DimExcept(List<RectInt> holes, float alpha)
        {
            var ys = new List<int> { 0, 360 };
            foreach (RectInt r in holes) { ys.Add(r.y); ys.Add(r.yMax); }
            ys.Sort();
            for (int i = 0; i + 1 < ys.Count; i++)
            {
                int y0 = ys[i], y1 = ys[i + 1];
                if (y1 <= y0) continue;
                var spans = new List<Vector2Int>();
                foreach (RectInt r in holes) if (r.y <= y0 && r.yMax >= y1) spans.Add(new Vector2Int(r.x, r.xMax));
                spans.Sort((p, q) => p.x.CompareTo(q.x));
                int x = 0;
                foreach (Vector2Int sp in spans)
                {
                    if (sp.x > x) cv.FillAlpha(x, y0, sp.x - x, y1 - y0, Black, alpha);
                    x = Mathf.Max(x, sp.y);
                }
                if (x < 640) cv.FillAlpha(x, y0, 640 - x, y1 - y0, Black, alpha);
            }
        }

        void DrawNeon(RectInt r, float alpha)
        {
            float k = 0.5f + 0.5f * Mathf.Cos((Fx.TickOf(Time.realtimeSinceStartup) % 30) / 30f * Mathf.PI * 2f);   // 초당 1회 맥동(30 FPS 틱 단위)
            Color32 c = Color32.Lerp(NeonDim, NeonBright, k);
            const int t = 2;
            int x0 = r.x - t, y0 = r.y - t, x1 = r.xMax + t, y1 = r.yMax + t;   // 안쪽(뚫린 영역)을 가리지 않게 바깥으로 두른다
            cv.FillAlpha(x0 - 1, y0 - 1, x1 - x0 + 2, 1, NeonBright, 0.35f * alpha);   // 바깥 1px 흐린 빛
            cv.FillAlpha(x0 - 1, y1, x1 - x0 + 2, 1, NeonBright, 0.35f * alpha);
            cv.FillAlpha(x0 - 1, y0, 1, y1 - y0, NeonBright, 0.35f * alpha);
            cv.FillAlpha(x1, y0, 1, y1 - y0, NeonBright, 0.35f * alpha);
            cv.FillAlpha(x0, y0, x1 - x0, t, c, alpha);
            cv.FillAlpha(x0, y1 - t, x1 - x0, t, c, alpha);
            cv.FillAlpha(x0, y0 + t, t, y1 - y0 - 2 * t, c, alpha);
            cv.FillAlpha(x1 - t, y0 + t, t, y1 - y0 - 2 * t, c, alpha);
        }

        static List<string> WrapText(string text, int maxChars)
        {
            var lines = new List<string>();
            string cur = "";
            foreach (string word in text.Split(' '))
            {
                if (cur.Length > 0 && cur.Length + 1 + word.Length > maxChars) { lines.Add(cur); cur = word; }
                else cur = cur.Length == 0 ? word : cur + " " + word;
            }
            if (cur.Length > 0) lines.Add(cur);
            return lines;
        }

        static string KeyArt(string k)
        {
            switch (k)
            {
                case "SHIFT": return "ui/tut_key_shift";
                case "ENTER": return "ui/tut_key_enter";
                case "←": return "ui/tut_key_left";
                case "↑": return "ui/tut_key_up";
                case "→": return "ui/tut_key_right";
                case "↓": return "ui/tut_key_down";
            }
            return null;
        }

        void DrawTutorialStep(GameView v)
        {
            Tutorial t = v.Tut;
            float dim = t.Dim;
            if (dim <= 0f) return;
            int idx = t.Frozen ? t.Index : t.FadingIndex;
            if (idx < 0 || idx >= t.StepCount) return;
            TutorialStep st = t.StepAt(idx);
            TutorialHoles.Clear();
            RectInt h1 = FocusRect(v, st.focus, st.focusFloor, st.focusCol);
            // 장면 뷰 밖이라 보이는 부분이 16px 미만인 영역은 그리지 않는다(왼쪽 끝 얇은 띠 방지)
            if (h1.width >= MinFocusVisible && h1.height >= MinFocusVisible) TutorialHoles.Add(h1);
            RectInt h2 = FocusRect(v, st.focus2, st.focus2Floor, st.focus2Col);
            if (h2.width >= MinFocusVisible && h2.height >= MinFocusVisible) TutorialHoles.Add(h2);
            // 선형 색 공간 프로젝트라 알파 블렌딩이 선형으로 일어난다: 화면에서 보이는 어둡기가 검정 55%가 되도록 알파를 보정한다(1 - 0.45^2.2)
            DimExcept(TutorialHoles, (1f - Mathf.Pow(1f - TutorialDimAlpha, 2.2f)) * dim);
            TutorialDimDraws++;
            foreach (RectInt r in TutorialHoles) DrawNeon(r, dim);
            if (!t.Frozen) return;   // 걷히는 동안에는 말풍선을 그리지 않는다

            // 말풍선: 문구(최대 30글자 줄) + 키 배지 줄
            List<string> lines = PixelCanvas.WrapPx(Loc.Tr(st.text), 30 * 6 - 1);
            string[] keys = Tutorial.KeysOf(st);
            int textW = 0;
            foreach (string ln in lines) textW = Mathf.Max(textW, PixelCanvas.TextWidth(ln));
            int keysW = 0;
            foreach (string k in keys) { string art = KeyArt(k); if (art != null) keysW += cv.WidthOf(art) + 3; }
            if (keysW > 0) keysW -= 3;
            int w = Mathf.Max(textW, keysW) + 14, h = 14 + lines.Count * PixelCanvas.LineStep - 2 + (keys.Length > 0 ? 15 : 0);
            RectInt p = TutorialHoles.Count > 0 ? TutorialHoles[0] : new RectInt(VX, VY, VW, VH);
            int cxp = p.x + p.width / 2, cyp = p.y + p.height / 2;
            // 후보: 아래, 위, 오른쪽, 왼쪽(꼬리가 붙는 변 방향). 강조 영역을 가리지 않고 화면 안에 들어오는 첫 후보
            int bx = 0, by = 0;
            string tail = null;
            var cand = new[]
            {
                (Mathf.Clamp(cxp - w / 2, 4, 636 - w), p.yMax + 9, "up"),
                (Mathf.Clamp(cxp - w / 2, 4, 636 - w), p.y - h - 9, "down"),
                (p.xMax + 9, Mathf.Clamp(cyp - h / 2, 4, 356 - h), "left"),
                (p.x - w - 9, Mathf.Clamp(cyp - h / 2, 4, 356 - h), "right"),
            };
            bool placed = false;
            foreach (var c in cand)
            {
                var r = new RectInt(c.Item1, c.Item2, w, h);
                if (r.x < 4 || r.y < 4 || r.xMax > 636 || r.yMax > 356) continue;
                bool hit = false;
                foreach (RectInt hole in TutorialHoles) if (Overlaps(r, hole, 4)) hit = true;
                if (hit) continue;
                bx = c.Item1; by = c.Item2; tail = c.Item3; placed = true;
                break;
            }
            if (!placed) { bx = Mathf.Clamp(p.x + (p.width - w) / 2, 4, 636 - w); by = Mathf.Clamp(p.yMax - h - 8, 4, 356 - h); tail = null; }   // 꼬리 없음: 영역 안쪽 아래
            TutorialBubble = new RectInt(bx, by, w, h);
            cv.Nine("ui/tut_bubble", bx, by, w, h);
            if (tail != null)
            {
                string tk = "ui/tut_tail_" + tail;
                int tw = cv.WidthOf(tk), th = cv.HeightOf(tk);
                switch (tail)
                {
                    case "up": cv.Blit(tk, Mathf.Clamp(cxp - tw / 2, bx + 6, bx + w - 6 - tw), by - th + 1); break;
                    case "down": cv.Blit(tk, Mathf.Clamp(cxp - tw / 2, bx + 6, bx + w - 6 - tw), by + h - 1); break;
                    case "left": cv.Blit(tk, bx - tw + 1, Mathf.Clamp(cyp - th / 2, by + 6, by + h - 6 - th)); break;
                    case "right": cv.Blit(tk, bx + w - 1, Mathf.Clamp(cyp - th / 2, by + 6, by + h - 6 - th)); break;
                }
            }
            int ty = by + 7;
            foreach (string ln in lines) { cv.Text(bx + 7, ty, ln, Wh); ty += PixelCanvas.LineStep; }
            if (keys.Length > 0)
            {
                int kx = bx + 7, ky = ty + 4;
                int shake = Fx.TickOf(Time.realtimeSinceStartup - t.WrongAt);   // 틀린 키: 2px, 2틱
                if (shake == 0) kx += 2; else if (shake == 1) kx -= 2;
                foreach (string k in keys)
                {
                    string art = KeyArt(k);
                    if (art == null) continue;
                    cv.Blit(art, kx, ky);
                    kx += cv.WidthOf(art) + 3;
                }
            }
        }

        // W-012: 오브젝트 그림은 objects128/(4배 그림)이 있으면 그것을, 없으면 예전 objects/(32px 확대)를 쓴다.
        // 키 문자열은 처음 한 번만 만들어 캐시한다(프레임마다 문자열을 만들지 않음).
        readonly Dictionary<string, string> hiKeys = new Dictionary<string, string>();

        string Hi(string key)
        {
            if (key == null) return null;
            if (!hiKeys.TryGetValue(key, out string r))
            {
                string hi = "objects128/" + key.Substring("objects/".Length);
                r = cv.Has(hi) ? hi : key;
                hiKeys[key] = r;
            }
            return r;
        }

        /// <summary>자동 확인용: 이 오브젝트의 현실 그림 키(objects128/ 우선).</summary>
        public string ResolveObjectKey(SectorObject o) => Hi(ObjectKey(o));
        /// <summary>자동 확인용: 이 오브젝트의 설계도 겹침 그림 키(없으면 null).</summary>
        public string ResolveBlueprintKey(SectorObject o) => Hi(BlueprintObjectKey(o));
        /// <summary>자동 확인용: 섹터 전체형 차단막 그림 키.</summary>
        public string ResolveBlockerKey() => Hi("objects/blocker_on");
        /// <summary>자동 확인용: 설계도 섹터 겹침 그림 키.</summary>
        public string ResolveBpSectorKey() => Hi("objects/bp_sector");

        static string ObjectKey(SectorObject o)
        {
            switch (o.Def.kind)
            {
                case ObjectKind.Door:
                    if (!string.IsNullOrEmpty(o.Def.artKey)) return "objects/" + o.Def.artKey + (o.Def.realityOn ? "_open" : "_closed");   // W-033: 셔터 전용 그림
                    return o.Def.realityOn ? "objects/door_open" : "objects/door_closed";
                case ObjectKind.Stairs: return o.Def.realityOn ? "objects/shutter_open" : "objects/shutter_closed";
                case ObjectKind.Hatch: return o.Def.realityOn ? "objects/hatch_open" : "objects/hatch_closed";
                case ObjectKind.Elevator: return o.Def.realityOn ? "objects/elevator_running" : "objects/elevator_stopped";
                case ObjectKind.Terminal: return "objects/terminal";
                case ObjectKind.Relay: return "objects/relay_box";
                case ObjectKind.Exit: return "objects/exit_sign";
                case ObjectKind.Camera: return CamKey(o, o.Def.realityOn);
            }
            return null;
        }

        /// <summary>감시 카메라 그림 키: objects/ + 종류의 artKey + _on·_off(W-016). 처음 한 번만 만들어 캐시한다.</summary>
        static readonly Dictionary<string, string[]> camKeys = new Dictionary<string, string[]>();

        static string CamKey(SectorObject o, bool on)
        {
            string art = o.Def.surveillance != null && !string.IsNullOrEmpty(o.Def.surveillance.artKey) ? o.Def.surveillance.artKey : "camera";
            if (!camKeys.TryGetValue(art, out string[] k))
            {
                k = new[] { "objects/" + art + "_off", "objects/" + art + "_on" };
                camKeys[art] = k;
            }
            return on ? k[1] : k[0];
        }

        /// <summary>천장선(방 그림 y 28px = 논리 7)에서 카메라 그림 위 끝까지의 위치.</summary>
        const int CeilLogic = 7;

        /// <summary>설계도 상태 그림(있는 것만): 문·계단·엘리베이터. 현실과 다른 상태일 때 겹쳐 그린다.</summary>
        static string BlueprintObjectKey(SectorObject o)
        {
            if (o.Def.realityOn == o.Def.blueprintOn) return null;
            switch (o.Def.kind)
            {
                // W-008: 설계도 상태(blueprintOn)에 맞춤. 열림·작동이면 *_open·running, 닫힘·멈춤이면 *_closed·stopped
                case ObjectKind.Door:
                    if (!string.IsNullOrEmpty(o.Def.artKey)) return "objects/bp_" + o.Def.artKey + (o.Def.blueprintOn ? "_open" : "_closed");
                    return o.Def.blueprintOn ? "objects/bp_door_open" : "objects/bp_door_closed";
                case ObjectKind.Stairs: return o.Def.blueprintOn ? "objects/bp_shutter_open" : "objects/bp_shutter_closed";
                case ObjectKind.Hatch: return o.Def.blueprintOn ? "objects/bp_hatch_open" : "objects/bp_hatch_closed";
                case ObjectKind.Elevator: return o.Def.blueprintOn ? "objects/bp_elevator_running" : "objects/bp_elevator_stopped";
            }
            return null;
        }

        void DrawObject(GameSim sim, Board b, SectorObject o, int cx, int cy, int roomDx, int roomDy)
        {
            if (o.Def.kind == ObjectKind.Press) { DrawPress(sim, b, o, cx, cy, roomDx, roomDy); return; }   // W-035
            if (o.Def.kind == ObjectKind.Camera)
            {
                // W-016: 천장에 달린 카메라. 켜짐·꺼짐은 지금 유효 상태(Shift로 조준한 방은 꺼짐). 위 끝이 천장선에 닿는다
                string ck = Hi(CamKey(o, sim.CameraOn(o)));
                cv.Blit(ck, VX + o.DrawAbsX - cx + roomDx, VY + b.SectorTop(o.Floor) + roomDy + CeilLogic - cy);
                return;
            }
            string key = Hi(ObjectKey(o));
            if (key == null) return;
            int fy = b.FloorLineY(o.Floor) + roomDy;
            int x = VX + o.DrawAbsX - cx + roomDx;
            if (o.Def.kind == ObjectKind.Exit)
            {
                // 초록 문(시안 scene_building.py: 섹터 x 14~30, 높이 40) + 표지(문 위 58px)
                cv.Fill(x + 6, VY + fy - 40 - cy, 17, 40, Gd);
                cv.Blit(key, x, VY + fy - 58 - cy);
                return;
            }
            cv.Blit(key, x, VY + fy - cv.HeightOf(key) - cy);
        }

        // ---------- 전환 중간 프레임(W-033, vfx-direction §2-2) ----------
        // Shift를 누르는 순간(설계도 겹침이 들어오는 2틱)과 뗀 순간(잔상이 나가는 2틱)에, 현실↔설계도 상태가 다른 문·셔터·해치는 설계도 그림 자리에
        // 닫힘→열림 1/3·2/3 지점 그림(_t1·_t2)을 재생하고, 레이저(섹터 전체)는 빔이 끊어지는 그림(blocker_t1·t2)을 재생한다. 엘리베이터는 표시등 색만(그대로).

        /// <summary>자동 확인용: 마지막으로 그린 전환 프레임 그림 키(없으면 null)와 그린 횟수(누계).</summary>
        public string LastTransitionKey { get; private set; }
        public int TransitionDraws { get; private set; }
        public void LastTransitionKeyReset() => LastTransitionKey = null;
        int TransTick() => BlueprintOffsetX != 0 && !BlueprintGhost ? FxTick(bpInStart) : (BlueprintGhost ? FxTick(bpOutStart) : -1);

        /// <summary>전환 프레임 번호(1·2). 목표 상태가 열림(true)이면 t1 -> t2, 닫힘이면 t2 -> t1 순서.</summary>
        static int TransFrame(int tick, bool toOpen) => toOpen ? tick + 1 : 2 - tick;

        static string TransitionBase(SectorObject o)
        {
            switch (o.Def.kind)
            {
                case ObjectKind.Door: return string.IsNullOrEmpty(o.Def.artKey) ? null : o.Def.artKey;
                case ObjectKind.Stairs: return "shutter";
                case ObjectKind.Hatch: return "hatch";
            }
            return null;
        }

        void DrawBlueprintObject(Board b, SectorObject o, int cx, int cy, int roomDx, int roomDy)
        {
            string key = Hi(BlueprintObjectKey(o));
            if (key == null) return;
            int tt = TransTick();
            string tb = tt >= 0 && tt < Fx.BlueprintSlideTicks ? TransitionBase(o) : null;
            if (tb != null)
            {
                string tk = Hi("objects/bp_" + tb + "_t" + TransFrame(tt, BlueprintGhost ? o.Def.realityOn : o.Def.blueprintOn));
                if (cv.Has(tk)) { key = tk; LastTransitionKey = tk; TransitionDraws++; }
            }
            // 설계도 그림은 실루엣보다 사방 1px 크다
            cv.Blit(key, VX + o.DrawAbsX - 1 - cx + roomDx, VY + b.FloorLineY(o.Floor) + roomDy + 1 - cv.HeightOf(key) - cy);
        }

        /// <summary>대상이 장면 뷰 밖이면 그 방향 가장자리에 빨간 표시(◀ TARGET 등). 가로로 벗어나면 가로를 우선한다.</summary>
        void DrawTargetMarker(GameSim sim, int tx, int ty)
        {
            const int body = 9;                       // 몸통 절반 폭(Board.BodyHalf)
            int bx0 = tx + 16 - body, bx1 = tx + 16 + body, by0 = ty, by1 = ty + 32;
            bool outLeft = bx1 < VX, outRight = bx0 >= VX + VW, outUp = by1 < VY, outDown = by0 >= VY + VH;
            if (!(outLeft || outRight || outUp || outDown)) return;

            string label = Loc.T("game.target");
            int tw = PixelCanvas.TextWidth(label);
            int yc = Mathf.Clamp(ty + 32, VY + 8, VY + VH - 8);
            int xc = Mathf.Clamp(tx + 16, VX + 8, VX + VW - 8);
            if (outLeft || outRight)
            {
                for (int i = 0; i < 5; i++)
                {
                    int x = outLeft ? VX + 4 + i : VX + VW - 5 - i;
                    cv.Fill(x, yc - i, 1, 2 * i + 1, Rd);
                }
                if (outLeft) cv.Text(VX + 14, yc - 3, label, Rd);
                else cv.Text(VX + VW - 14 - tw, yc - 3, label, Rd);
            }
            else
            {
                for (int i = 0; i < 5; i++)
                {
                    int y = outUp ? VY + 4 + i : VY + VH - 5 - i;
                    cv.Fill(xc - i, y, 2 * i + 1, 1, Rd);
                }
                int tx0 = Mathf.Clamp(xc - tw / 2, VX + 2, VX + VW - tw - 2);
                if (outUp) cv.Text(tx0, VY + 12, label, Rd);
                else cv.Text(tx0, VY + VH - 20, label, Rd);
            }
        }

        // ---------- 카운트다운 패널(W-051) ----------
        // 장면 뷰 오른쪽 위, 붉은 경고선(최대 두께 Fx.CountdownBandPx) 안쪽에 패널을 둔다. 숫자는 7-세그먼트(12x20, 두께 3)를 Fill로 그린다.
        const int CdMargin = 6, CdDigitW = 12, CdDigitH = 20, CdSegT = 3, CdGap = 2, CdDotSize = 3, CdBand = 14, CdMinW = 68;
        static readonly Color32 CdOff = new Color32(44, 14, 28, 255);      // 꺼진 세그먼트(아주 어두운 붉은색)
        static readonly Color32 CdPop = new Color32(255, 190, 200, 255);   // 강조: 흰빛 도는 붉은색
        static readonly Color32 CdFlash = new Color32(255, 235, 240, 255); // 테두리 깜빡임
        // 세그먼트 비트: 0 a(위) 1 b(오른쪽 위) 2 c(오른쪽 아래) 3 d(아래) 4 e(왼쪽 아래) 5 f(왼쪽 위) 6 g(가운데)
        static readonly int[] CdMask = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

        // a, b, c, d, e, f, g 세그먼트의 (x, y, 폭, 높이): 12x20, 두께 3
        static readonly int[][] CdSeg =
        {
            new[] { 1, 0, CdDigitW - 2, CdSegT },
            new[] { CdDigitW - CdSegT, 1, CdSegT, 7 },
            new[] { CdDigitW - CdSegT, 11, CdSegT, 6 },
            new[] { 1, CdDigitH - CdSegT, CdDigitW - 2, CdSegT },
            new[] { 0, 11, CdSegT, 6 },
            new[] { 0, 1, CdSegT, 7 },
            new[] { 1, 8, CdDigitW - 2, CdSegT },
        };

        void DrawSegDigit(int x, int y, int digit, Color32 on)
        {
            int m = digit >= 0 && digit <= 9 ? CdMask[digit] : 0;
            for (int i = 0; i < 7; i++) cv.Fill(x + CdSeg[i][0], y + CdSeg[i][1], CdSeg[i][2], CdSeg[i][3], (m & (1 << i)) != 0 ? on : CdOff);
        }

        int markerTx, markerTy;

        void DrawCountdown(GameSim sim)
        {
            string s = sim.Countdown.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string label = Loc.T("game.countdown_label");
            int digitsW = 0;
            foreach (char c in s) digitsW += (c == '.' ? CdDotSize : CdDigitW) + CdGap;
            digitsW -= CdGap;
            int pw = Mathf.Max(CdMinW, Mathf.Max(PixelCanvas.TextWidth(label) + 14, digitsW + 16));
            int ph = CdBand + 4 + CdDigitH + 6;
            int t = Fx.CountdownBandPx;
            int px = VX + VW - t - CdMargin - pw, py = VY + t + CdMargin;
            cv.Nine("ui/countdown_panel", px, py, pw, ph);
            cv.Text(px + (pw - PixelCanvas.TextWidth(label)) / 2, py + (Loc.Current == Language.Korean ? 2 : 4), label, Rd);

            Color32 on = CountdownPop ? CdPop : Rd;
            int dx = px + (pw - digitsW) / 2, dy = py + CdBand + 4;
            CountdownDigitsRect = new RectInt(dx, dy, digitsW, CdDigitH);
            foreach (char c in s)
            {
                if (c == '.') { cv.Fill(dx, dy + CdDigitH - CdDotSize, CdDotSize, CdDotSize, on); dx += CdDotSize + CdGap; }
                else { DrawSegDigit(dx, dy, c - '0', on); dx += CdDigitW + CdGap; }
            }
            if (CountdownFlash) cv.Box(px + 1, py + 1, px + pw - 2, py + ph - 2, CdFlash);   // 안쪽 1px라 패널 밖으로 넘치지 않는다
            CountdownPanelRect = new RectInt(px, py, pw, ph);
            CountdownText = s;
        }

        // ---------- 오른쪽 위 패널 ----------

        void DrawRightPanel(GameView v)
        {
            bool mission = v.CurrentTab == GameView.Tab.Mission;
            // 탭을 먼저 그리고 패널 틀이 탭 아래 줄을 덮는다(목업과 같은 순서)
            cv.Nine(mission ? "ui/tab_active" : "ui/tab_inactive", PX, PY, 70, 14);
            cv.Text(PX + 8, PY + 4, Loc.T("game.tab_mission"), mission ? Wh : B4);
            cv.Nine(mission ? "ui/tab_inactive" : "ui/tab_active", PX + 72, PY, 46, 14);
            cv.Text(PX + 81, PY + 4, Loc.T("game.tab_log"), mission ? B4 : Wh);
            cv.Nine("ui/panel", PX, PY + 13, PW, 132);
            cv.Blit("ui/icon_tabswitch", PX + PW - 26, PY + 1);
            cv.Blit("ui/badge_bracket", PX + PW - 26 + 6, PY + 1 + 6);

            if (mission) DrawMission(v);
            else DrawLog(v);
        }

        /// <summary>자동 확인용(D-153): 미션 패널에 켠 별 수.</summary>
        public int PanelStars { get; private set; } = -1;
        /// <summary>자동 확인용(D-153): 결과 창에 그린 미션 줄 수.</summary>
        public int ResultMissionRows { get; private set; }

        void DrawMission(GameView v)
        {
            GameSim sim = v.Sim;
            RequestEntry e = v.Desk.Entry(v.ActiveIndex);
            // 미션 목록 순서: 0번 = 최종 미션(RequestEntry.missionNames와 같은 순서). 실패 확정 미션은 빨간 X + 흐린 글자(W-007).
            int n = Mathf.Min(sim.MissionCount, e.missionNames.Length);
            for (int i = 0; i < n; i++)
            {
                int y = PY + 24 + i * 16;
                bool done = sim.MissionDone(i), failed = sim.MissionFailed(i);
                cv.Blit(done ? "ui/checkbox_done" : "ui/checkbox_empty", PX + 8, y);
                if (failed) DrawRedX(PX + 8, y);
                string name = Loc.Tr(e.missionNames[i]);
                cv.Text(PX + 22, y + 1, name, failed ? B4 : (done ? B3 : Wh));
                if (sim.Missions[i].kind == MissionKind.TraceLimit) DrawTraceMeter(sim, sim.Missions[i].limit, PX + 22, y + 11, failed);   // D-148: 숫자 대신 막대
            }
            if (sim.Board.Tutorial) return;   // W-008: 튜토리얼 의뢰는 별(RATING)이 없다
            cv.Text(PX + 8, PY + 82, Loc.T("game.rating"), Cy);
            // D-153: 들어올 때는 모두 빈 별, 목표를 달성할 때마다 켜진다(예상 별을 미리 켜 두지 않음). 게임오버면 빈 별
            int stars = sim.EarnedStars;
            PanelStars = stars;
            for (int i = 0; i < 3; i++)
                cv.Blit(i < stars ? "ui/star_full" : "ui/star_empty", PX + 52 + i * 12, PY + 81);
        }

        /// <summary>자동 확인용(D-148): 마지막으로 그린 추적도 미션 막대의 채운 폭(px)과 전체 폭.</summary>
        public int TraceMeterFill { get; private set; } = -1;
        public const int TraceMeterW = 120;

        /// <summary>
        /// D-148: 추적도 미션 아래 작은 막대. 채움 = 이번 시도의 최고 추적도 / 기준(판정과 같은 값이라 내려가도 줄지 않음).
        /// 기준의 75%까지 민트, 그 위 노랑, 넘어서 실패하면 빨강으로 가득 찬다.
        /// </summary>
        void DrawTraceMeter(GameSim sim, float limit, int x, int y, bool failed)
        {
            cv.Fill(x, y, TraceMeterW, 2, B4);
            float r = limit > 0f ? Mathf.Clamp01(sim.PeakTracking / limit) : 1f;
            int fill = failed ? TraceMeterW : Mathf.RoundToInt(TraceMeterW * r);
            if (fill > 0) cv.Fill(x, y, fill, 2, failed ? Rd : (r > 0.75f ? Yl : Gn));
            TraceMeterFill = fill;
        }

        // ---------- D-150 아이콘·모서리 도우미 ----------

        GameSim scanSim;
        int scanDoneSeen;
        float scanDoneStart = -999f;
        bool scanDoneFound;

        /// <summary>사각형(x, y, w, h)의 네 모서리에 길이 len, 굵기 1px의 괄호를 그린다.</summary>
        void Corners(int x, int y, int w, int h, int len, Color32 c)
        {
            cv.Fill(x, y, len, 1, c); cv.Fill(x, y, 1, len, c);
            cv.Fill(x + w - len, y, len, 1, c); cv.Fill(x + w - 1, y, 1, len, c);
            cv.Fill(x, y + h - 1, len, 1, c); cv.Fill(x, y + h - len, 1, len, c);
            cv.Fill(x + w - len, y + h - 1, len, 1, c); cv.Fill(x + w - 1, y + h - len, 1, len, c);
        }

        // 9x9 아이콘 글자판: '.' 투명, 'k' 외곽(K), 'g' 민트, 'w' 흰색, 'r' 빨강, 'y' 노랑, 'b' 회청(B3), 'd' 바탕(Pa)
        static readonly string[] IconFound =
        {
            "kkkkkkkkk",
            "kgggggggk",
            "kggggggwk",
            "kgggggwgk",
            "kgwggwggk",
            "kggwwgggk",
            "kgggwgggk",
            "kgggggggk",
            "kkkkkkkkk",
        };
        static readonly string[] IconNone =
        {
            "..kkkkk..",
            ".kbbbbbk.",
            "kbdddddbk",
            "kbdddddbk",
            "kbdbbbdbk",
            "kbdddddbk",
            "kbdddddbk",
            ".kbbbbbk.",
            "..kkkkk..",
        };
        static readonly string[] IconTrap =
        {
            "....k....",
            "...krk...",
            "...krk...",
            "..krwrk..",
            "..krwrk..",
            ".krrwrrk.",
            ".krrrrrk.",
            "krrrwrrrk",
            "kkkkkkkkk",
        };

        void DrawIcon(string[] rows, int x, int y)
        {
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    char ch = rows[r][c];
                    if (ch == '.') continue;
                    Color32 col = ch == 'k' ? K : ch == 'g' ? Gn : ch == 'w' ? Wh : ch == 'r' ? Rd : ch == 'y' ? Yl : ch == 'b' ? B3 : Pa;
                    cv.Fill(x + c, y + r, 1, 1, col);
                }
        }

        // ---------- D-149 시작·방해 피드백 ----------

        GameSim obSim;
        int obSeen;
        float obStart = -999f;
        Vector2Int obCell;
        float goStart = -999f, prevStartLeft = -1f;
        public const float ObstructFlashSeconds = 0.6f, GoSeconds = 0.8f;
        /// <summary>자동 확인용: 이번 프레임에 그린 것.</summary>
        public bool StartCountDrawn { get; private set; }
        public bool GoDrawn { get; private set; }
        public bool ObstructFlashDrawn { get; private set; }
        public string WaitTagText { get; private set; }

        /// <summary>방해 사건이 생기면 원인 칸(지금 칸 기준)에 빨간 2px 테두리를 0.6초 동안 0.1초 간격으로 깜빡인다.</summary>
        void DrawObstructFlash(GameSim sim, Board b, int cx, int cy)
        {
            ObstructFlashDrawn = false;
            if (obSim != sim) { obSim = sim; obSeen = sim.ObstructSeq; obStart = -999f; }
            if (sim.ObstructSeq < obSeen) obSeen = sim.ObstructSeq;   // 다시 시작
            if (sim.ObstructSeq != obSeen) { obSeen = sim.ObstructSeq; obStart = frameNow; obCell = sim.LastObstructCell; }
            float t = frameNow - obStart;
            if (t < 0f || t >= ObstructFlashSeconds || Mathf.FloorToInt(t / 0.1f) % 2 == 1) return;
            int x = VX + b.SectorLeft(obCell.x) - cx, y = VY + b.SectorTop(obCell.y) - cy;
            // D-150: 두꺼운 모서리 괄호 + 처음 0.2초는 방 안 성긴 빨간 디더(경고 번쩍)
            Corners(x, y, b.SectorW, b.SectorH, 14, Rd);
            Corners(x + 2, y + 2, b.SectorW - 4, b.SectorH - 4, 10, Rd);
            cv.Box(x, y, x + b.SectorW - 1, y + b.SectorH - 1, Rd);
            if (t < 0.2f)
                for (int yy = y + 4; yy < y + b.SectorH - 4; yy += 6)
                    for (int xx = x + 4 + (yy / 6 % 2) * 3; xx < x + b.SectorW - 4; xx += 6) cv.Fill(xx, yy, 2, 2, Rd);
            DrawIcon(IconTrap, x + b.SectorW / 2 - 4, y + 6);   // 원인 칸 위쪽 가운데 경고 아이콘
            ObstructFlashDrawn = true;
        }

        // ---------- D-152 한 번에 오른 추적도 알림 ----------

        public const float SpikePopupSeconds = 0.9f, SpikeGaugeSeconds = 0.4f;
        struct SpikePopup { public Vector2Int Cell; public float Amount, Start; public bool Big; }
        readonly List<SpikePopup> spikes = new List<SpikePopup>();
        GameSim spikeSim;
        int spikeSeen;
        float spikeGaugeStart = -999f, spikeGaugeFrom;
        /// <summary>자동 확인용: 이번 프레임에 그린 「+N」 글(없으면 null)과 게이지 새 칸 번쩍임 여부.</summary>
        public string SpikeText { get; private set; }
        public bool SpikeGaugeDrawn { get; private set; }

        /// <summary>
        /// 게이지를 늘 볼 수 없으므로, 행동 비용·함정·발각으로 추적도가 한 번에 오르면 원인 칸 가운데 높이에 「+N TRACE」를 0.9초 띄운다(위로 8px 떠오름, 끝 0.2초 깜빡임).
        /// 같은 칸에서 0.2초 안에 이어진 사건(조작 시작 + 밀기 등)은 한 글로 합친다. 5 이상은 빨강, 그 아래는 노랑.
        /// </summary>
        void DrawTraceSpikes(GameSim sim, Board b, int cx, int cy)
        {
            SpikeText = null;
            if (spikeSim != sim || sim.TraceSpikeSeq < spikeSeen) { spikeSim = sim; spikeSeen = sim.TraceSpikeSeq; spikes.Clear(); spikeGaugeStart = -999f; }
            if (sim.TraceSpikeSeq != spikeSeen)
            {
                spikeSeen = sim.TraceSpikeSeq;
                int last = spikes.Count - 1;
                if (last >= 0 && spikes[last].Cell == sim.LastSpikeCell && frameNow - spikes[last].Start < 0.2f)
                {
                    var p = spikes[last]; p.Amount += sim.LastSpikeAmount; p.Big = p.Amount >= 5f; spikes[last] = p;
                }
                else
                {
                    spikes.Add(new SpikePopup { Cell = sim.LastSpikeCell, Amount = sim.LastSpikeAmount, Start = frameNow, Big = sim.LastSpikeAmount >= 5f });
                    if (frameNow - spikeGaugeStart >= SpikeGaugeSeconds) spikeGaugeFrom = sim.LastSpikeFrom;
                }
                spikeGaugeStart = frameNow;
            }
            for (int i = spikes.Count - 1; i >= 0; i--)
            {
                SpikePopup p = spikes[i];
                float t = frameNow - p.Start;
                if (t >= SpikePopupSeconds || t < 0f) { spikes.RemoveAt(i); continue; }
                if (t > SpikePopupSeconds - 0.2f && Mathf.FloorToInt(t / 0.05f) % 2 == 1) continue;
                string text = "+" + Mathf.RoundToInt(p.Amount) + " " + Loc.T("marker.trace");
                int w = PixelCanvas.TextWidth(text) + 8, h = Fx.MarkerHeightPx;
                int mx = VX + b.SectorLeft(p.Cell.x) - cx + b.SectorW / 2;
                int y = VY + b.SectorTop(p.Cell.y) - cy + 40 - Mathf.RoundToInt(8f * Mathf.Min(1f, t / 0.4f));   // 방 위쪽 표지(MOVED 등)와 겹치지 않게 가운데 높이에서 떠오름
                int x = Mathf.Clamp(mx - w / 2, VX + 1, VX + VW - w - 1);
                y = Mathf.Clamp(y, VY + 1, VY + VH - h - 1);
                Color32 c = p.Big ? Rd : Yl;
                cv.Fill(x, y, w, h, K);
                cv.Box(x, y, x + w - 1, y + h - 1, c);
                cv.Text(x + 4, y + 2, text, c);
                SpikeText = text;
            }
        }

        /// <summary>대상이 문·레이저·프레스에 막혀 기다리는 동안 머리 위에 빨간 표지(원인 이름).</summary>
        void DrawWaitTag(GameSim sim, int cx, int top)
        {
            WaitTagText = null;
            if (!sim.TargetWaiting || sim.Outcome != Outcome.Running || sim.StartWaitLeft > 0f) return;
            // 키를 Loc.T 호출 안에 글자 그대로 적는다(W-034 미사용 문구 검사)
            string text = sim.WaitCause == GameSim.Obstruct.Door ? Loc.T("marker.wait_door")
                : sim.WaitCause == GameSim.Obstruct.Laser ? Loc.T("marker.wait_laser")
                : sim.WaitCause == GameSim.Obstruct.Press ? Loc.T("marker.wait_press") : null;
            if (text == null) return;
            int w = PixelCanvas.TextWidth(text) + 16, h = Fx.MarkerHeightPx;
            int x = Mathf.Clamp(cx - w / 2, VX + 1, VX + VW - w - 1), y = Mathf.Max(VY + 1, top - h - 2);
            bool on = Mathf.FloorToInt(frameNow * 3f) % 2 == 0;   // D-150: 테두리 깜빡임(약 0.33초)
            cv.Fill(x, y, w, h, RdDim);
            cv.Box(x, y, x + w - 1, y + h - 1, on ? Rd : K);
            // 왼쪽 「!」 (2px 폭)
            cv.Fill(x + 4, y + 2, 2, h - 7, Wh);
            cv.Fill(x + 4, y + h - 4, 2, 2, Wh);
            cv.Text(x + 10, y + 2, text, Wh);
            // 아래로 꼭지(말풍선처럼 조력자를 가리킴)
            cv.Fill(Mathf.Clamp(cx - 1, x + 2, x + w - 4), y + h, 3, 1, Rd);
            cv.Fill(Mathf.Clamp(cx, x + 3, x + w - 3), y + h + 1, 1, 1, Rd);
            WaitTagText = text;
        }

        /// <summary>의뢰 시작 뒤 대상이 출발할 때까지 장면 가운데 위쪽에 안내 + 큰 숫자(3·2·1), 출발 순간 「출발!」 0.8초.</summary>
        void DrawStartCount(GameSim sim)
        {
            StartCountDrawn = GoDrawn = false;
            float left = sim.StartWaitLeft;
            if (prevStartLeft > 0f && left <= 0f) goStart = frameNow;
            if (left > prevStartLeft + 0.01f) goStart = -999f;   // 다시 시작
            prevStartLeft = left;
            if (sim.Outcome != Outcome.Running) return;
            int mx = VX + VW / 2, top = VY + 6;   // D-150: 장면 맨 위(방 가림 최소)
            if (left > 0f)
            {
                string label = Loc.T("game.start_in"), num = Mathf.CeilToInt(left).ToString();
                int w = Mathf.Max(PixelCanvas.TextWidth(label), PixelCanvas.TextWidth(num, 3)) + 20;
                int bx = mx - w / 2;
                cv.Fill(bx, top, w, 42, K);
                for (int yy = top + 1; yy < top + 41; yy += 2) cv.Fill(bx + 1, yy, w - 2, 1, Pa);   // D-150: CRT 줄무늬
                cv.Box(bx, top, bx + w - 1, top + 41, Cy);
                Corners(bx - 2, top - 2, w + 4, 46, 6, Wh);
                cv.Text(mx - PixelCanvas.TextWidth(label) / 2, top + 5, label, Cy);
                // 숫자: 새 숫자가 뜬 처음 0.1초는 위로 2px 튀어 오른 뒤 자리에 앉는다 + 아래 그림자
                float frac = left - Mathf.Floor(left);
                int pop = frac > 0.9f || frac == 0f ? -2 : 0;
                cv.Text(mx - PixelCanvas.TextWidth(num, 3) / 2 + 1, top + 18 + pop, num, Bb, 3);
                cv.Text(mx - PixelCanvas.TextWidth(num, 3) / 2, top + 17 + pop, num, Wh, 3);
                // 남은 시간 막대(줄어듦)
                int bw = Mathf.RoundToInt((w - 8) * Mathf.Clamp01(left / Mathf.Max(0.01f, sim.StartDelay)));
                cv.Fill(bx + 4, top + 37, bw, 2, Cy);
                StartCountDrawn = true;
            }
            else if (frameNow - goStart < GoSeconds)
            {
                string go = Loc.T("game.go");
                float gt = frameNow - goStart;
                int sc = gt < 0.1f ? 4 : 3;   // D-150: 처음 0.1초 한 단계 크게(튀어나옴)
                int w = PixelCanvas.TextWidth(go, sc) + 20, hgt = 8 * sc + 8;
                int gy = top + 22 - hgt / 2;
                cv.Fill(mx - w / 2, gy, w, hgt, K);
                cv.Box(mx - w / 2, gy, mx - w / 2 + w - 1, gy + hgt - 1, Gn);
                if (Mathf.FloorToInt(gt * 10f) % 2 == 0) Corners(mx - w / 2 - 2, gy - 2, w + 4, hgt + 4, 6, Wh);
                cv.Text(mx - PixelCanvas.TextWidth(go, sc) / 2, gy + 4, go, Gn, sc);
                // 양옆 화살표(>>)가 밖으로 퍼짐
                int spread = Mathf.RoundToInt(gt * 40f);
                for (int k = 0; k < 2; k++)
                {
                    int ax = mx + w / 2 + 4 + spread + k * 6, bx2 = mx - w / 2 - 8 - spread - k * 6, ay = gy + hgt / 2 - 3;
                    for (int r2 = 0; r2 < 3; r2++) { cv.Fill(ax + r2, ay + r2, 2, 1, Gn); cv.Fill(ax + r2, ay + 6 - r2, 2, 1, Gn); cv.Fill(bx2 + 2 - r2, ay + r2, 2, 1, Gn); cv.Fill(bx2 + 2 - r2, ay + 6 - r2, 2, 1, Gn); }
                }
                GoDrawn = true;
            }
        }

        /// <summary>체크 상자(9x9) 위에 빨간 X를 코드로 그린다(팔레트 R).</summary>
        void DrawRedX(int x, int y)
        {
            for (int i = 1; i <= 7; i++)
            {
                cv.Fill(x + i, y + i, 1, 1, Rd);
                cv.Fill(x + 8 - i, y + i, 1, 1, Rd);
            }
        }

        // 말풍선 한 개의 배치 정보
        struct Bubble
        {
            public DialogueLine line;
            public List<string> rows;
            public int h => 13 + 7 + PixelCanvas.LineStep * (rows.Count - 1);
        }

        void DrawLog(GameView v)
        {
            bool next = v.InDialogue;
            int top = PY + 20;
            int bottom = next ? PY + 122 : PY + 13 + 132 - 4;   // 이 선보다 아래로 내려가면 오래된 말풍선부터 밀어 올림
            var items = new List<Bubble>();
            foreach (DialogueLine line in v.Shown)
                items.Add(new Bubble { line = line, rows = PixelCanvas.WrapPx(Loc.Tr(line.text), MaxBubbleChars * 6 - 1) });

            int first = 0;
            while (first < items.Count - 1 && TotalHeight(items, first) > bottom - top) first++;

            int y = top;
            for (int i = first; i < items.Count; i++)
            {
                Bubble bb = items[i];
                bool me = bb.line.speaker == Speaker.Me;
                string who = me ? Loc.T("dlg.me") : (string.IsNullOrEmpty(bb.line.speakerName) ? ClientName(v) : Loc.Tr(bb.line.speakerName).ToUpperInvariant());
                string label = who + "  " + bb.line.time;
                int tw = 0;
                foreach (string r in bb.rows) tw = Mathf.Max(tw, PixelCanvas.TextWidth(r));
                int bw = tw + 16;   // 말풍선 그림 폭 = 글자 폭 + 꼬리 4 + 안쪽 여백 6 + 6
                int by = y + 9;
                if (me)
                {
                    int bx = PX + PW - 6 - bw;
                    cv.Text(PX + PW - 17 - PixelCanvas.TextWidth(label), y, label, Cy);
                    cv.Nine("ui/bubble_right", bx, by, bw, bb.h);
                    for (int r = 0; r < bb.rows.Count; r++) cv.Text(bx + 6, by + 7 + r * PixelCanvas.LineStep, bb.rows[r], Wh);
                }
                else
                {
                    int bx = PX + 6;
                    cv.Text(PX + 8, y, label, B3);
                    cv.Nine("ui/bubble_left", bx, by, bw, bb.h);
                    for (int r = 0; r < bb.rows.Count; r++) cv.Text(bx + 10, by + 7 + r * PixelCanvas.LineStep, bb.rows[r], Wh);
                }
                y += 9 + bb.h + 7;
            }

            if (next)
            {
                int nx = PX + PW - 78, ny = PY + 124;
                cv.Nine("ui/button_selected", nx, ny, 44, 13);
                cv.Text(nx + 6, ny + 3, Loc.T("dlg.next"), Wh);
                cv.Blit("ui/badge_enter", nx + 39, ny + 8);
            }
        }

        /// <summary>의뢰인 자리 화자 이름(의뢰 목록의 client). 비어 있으면 CLIENT.</summary>
        static string ClientName(GameView v)
        {
            string c = v.Desk.Entry(v.ActiveIndex).client;
            return string.IsNullOrEmpty(c) ? Loc.T("dlg.client") : Loc.Tr(c).ToUpperInvariant();
        }

        static int TotalHeight(List<Bubble> items, int from)
        {
            int total = 0;
            for (int i = from; i < items.Count; i++) total += 9 + items[i].h + (i > from ? 7 : 0);
            return total;
        }

        /// <summary>단어 단위로 maxChars 글자 안에서 줄바꿈한다.</summary>
        static List<string> Wrap(string text, int maxChars)
        {
            var rows = new List<string>();
            var sb = new StringBuilder();
            foreach (string word in (text ?? "").Split(' '))
            {
                if (sb.Length > 0 && sb.Length + 1 + word.Length > maxChars)
                {
                    rows.Add(sb.ToString());
                    sb.Clear();
                }
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(word);
            }
            rows.Add(sb.ToString());
            return rows;
        }

        // ---------- 오른쪽 아래 얼굴 ----------

        void DrawFace(GameView v)
        {
            // W-041: 해커 초상은 v2, 러너 대사 줄에서는 러너 초상(표정은 그 줄의 값). 없는 표정은 neutral
            string who = v.FaceIsRunner ? "portraits/runner_v4_x6_" : "portraits/hacker_v4_x6_";
            string key = who + v.FaceKey;
            if (!cv.Has(key)) key = who + "neutral";
            // W-050: 의뢰 화면은 매 프레임 다시 그리므로 초상 칸도 매 프레임 그려진다(별도 갱신 표시 불필요).
            // 눈 깜빡임(닫힌 눈 그림 <표정>_blink, 없으면 그대로), 숨쉬기(1px 아래)·말할 때(2px 위로 튐)는 같은 그림을 위아래로만 옮긴다
            faceFx.Advance(Mathf.Min(Time.deltaTime, 0.1f), v.FaceCue);
            if (faceFx.EyesClosed && cv.Has(key + "_blink")) key += "_blink";
            // D-144: 그림(96px)이 틀 안쪽(98px)보다 작아 튀거나 숨쉴 때 아래에 틈이 생겼다 →
            // 3px 내려 그리고(튀어도 아래 끝이 틀 안쪽 끝 아래), 틀 안쪽(PX+8, 196, 98×98)만 보이게 자른다
            cv.SetClip(PX + 8, 196, 98, 98);
            cv.Blit(key, PX + 9, 200 + faceFx.YOffset);
            cv.ClearClip();
            if (v.FaceIsRunner)
            {
                // W-041: 이름표는 장면 틀(고정 그림)에 구워져 있어서, 러너 줄에서만 그 자리를 바탕색으로 덮고 러너 이름을 쓴다
                cv.Fill(PX + 112, 194, PW - 120, 22, new Color32(20, 20, 40, 255));
                cv.Text(PX + 114, 196, Loc.Tr("DASH"), Cy);
            }
        }

        // ---------- 아래 줄 ----------

        void DrawBottom(GameView v)
        {
            GameSim sim = v.Sim;
            // 추적도 게이지: 칸 나뉜 빨간 막대(ui_mvp.py gauge()와 같은 모양)
            int gx = 66, gy = 319, gw = 140;
            cv.Fill(gx, gy, gw, 9, K);
            cv.Box(gx + 1, gy + 1, gx + gw - 2, gy + 7, Bb);
            cv.Fill(gx + 2, gy + 2, gw - 4, 5, Pa);
            int fill = Mathf.RoundToInt((gw - 4) * Mathf.Clamp01(sim.Tracking / sim.TrackingMax));
            for (int i = 0; i < fill; i++)
                if (i % 4 != 3) cv.Fill(gx + 2 + i, gy + 2, 1, 5, Rd);
            if (fill > 2) cv.Fill(gx + 2, gy + 2, fill, 1, Wh);
            // D-152: 한 번에 오른 부분을 0.4초 동안 흰색으로(0.1초 간격 깜빡임)
            SpikeGaugeDrawn = false;
            float st = frameNow - spikeGaugeStart;
            if (st >= 0f && st < SpikeGaugeSeconds && spikeSim == sim && Mathf.FloorToInt(st / 0.1f) % 2 == 0)
            {
                int from = Mathf.RoundToInt((gw - 4) * Mathf.Clamp01(spikeGaugeFrom / sim.TrackingMax));
                for (int i = from; i < fill; i++)
                    if (i % 4 != 3) cv.Fill(gx + 2 + i, gy + 2, 1, 5, Wh);
                SpikeGaugeDrawn = fill > from;
            }
            if (GaugeBlinkOff && fill > 0)
            {
                // W-028 1-4: 채워진 끝 칸 1개(4px 묶음)가 깜빡인다.
                // D-143: 꺼진 쪽을 빈 바탕색으로 덮으면 차오르는 중에 막대가 4px씩 되돌아가 보였다 → 어두운 빨강으로만 바꿔 길이는 그대로 둔다
                int g0 = (fill - 1) / Fx.GaugeCellPx * Fx.GaugeCellPx;
                for (int i = g0; i < fill; i++)
                    if (i % 4 != 3) cv.Fill(gx + 2 + i, gy + 2, 1, 5, RdDim);
            }

            // 명령 기록 줄: 칸에 들어가는 만큼 최근 것만
            const int maxWidth = 406 - 16;
            IReadOnlyList<string> log = v.CommandLog;
            int start = 0;
            while (start < log.Count - 1 && JoinedWidth(v, log.Count, start) > maxWidth) start++;
            // W-030: 장치 이용 사건 줄(CARRIED 등)은 흰색, 조작 줄은 지금처럼 민트(G). 한 줄로 이어 쓰는 간격은 그대로(항목 사이 공백 3칸)
            int lx = 228;
            for (int i = start; i < log.Count; i++)
            {
                string shown = v.CommandLogText(i);
                cv.Text(lx, 325, shown, v.CommandLogIsWarn(i) ? Rd : (v.CommandLogIsUse(i) ? Wh : Gn));   // D-149: 방해·막힘 줄은 빨강
                lx += PixelCanvas.TextWidth(shown) + 19;
            }
        }

        static int JoinedWidth(GameView v, int count, int from)
        {
            int w = 0;
            for (int i = from; i < count; i++) w += PixelCanvas.TextWidth(v.CommandLogText(i)) + (i > from ? 19 : 0);
            return w;
        }

        // ---------- 일시정지·결과 창 ----------

        void Hint(int x, int y, params string[] items)
        {
            for (int i = 0; i < items.Length; i += 2)
            {
                string key = items[i], label = items[i + 1];
                int kw;
                string img = key == "ENTER" ? "ui/badge_enter" : key == "ESC" ? "ui/badge_esc" : null;
                if (img != null) { cv.Blit(img, x, y); kw = cv.WidthOf(img); }
                else
                {
                    kw = PixelCanvas.TextWidth5x7(key) + 6;   // 그림이 없는 키(↑↓)는 같은 규격으로 직접 그림. 키 이름은 두 언어 모두 5x7
                    cv.Fill(x, y, kw, 11, K);
                    cv.Box(x, y, x + kw - 1, y + 10, B3);
                    cv.Text5x7(x + 3, y + 2, key, Wh);
                }
                x += kw + 3;
                x += cv.Text(x, y + 2, label, B3) + 10;
            }
        }

        void Button(int x, int y, int w, string label, bool selected)
        {
            cv.Nine(selected ? "ui/button_selected" : "ui/button", x, y, w, 13);
            cv.Text(x + (w - PixelCanvas.TextWidth(label)) / 2, y + 3, label, Wh);
        }

        static string PauseLabel(int i)
        {
            switch (i)
            {
                case 0: return Loc.T("pause.continue");
                case 1: return Loc.T("pause.restart");
                case 2: return Loc.T("pause.settings");
                case 3: return Loc.T("pause.guide");
                default: return Loc.T("pause.desktop");
            }
        }

        const int PauseCount = GameView.PauseItemCount;   // W-049: GUIDE 추가로 5개

        void DrawPause(GameView v)
        {
            const int w = 160, h = 148;   // 항목 5개(W-049)
            int x = 222 - w / 2, y = 171 - h / 2;
            cv.Nine("ui/window_frame", x, y, w, h);
            cv.Text(x + 8, y + 7, Loc.T("pause.title"), Wh);
            for (int i = 0; i < PauseCount; i++)
                Button(x + (w - 110) / 2, y + 30 + i * 18, 110, PauseLabel(i), i == v.PauseIndex);
            Hint(x + 10, y + h - 17, "↑↓", Loc.T("hint.select"), "ENTER", Loc.T("hint.ok"));
        }

        /// <summary>결과 창이 올라오는 중의 아래 어긋남(px, 자동 확인용)과 TRAPPED 도장을 그리는 중인지.</summary>
        public int ResultOffsetY { get; private set; }
        public bool TrappedDrawn { get; private set; }

        /// <summary>W-028 1-10: 챕터 0 가두기 성공, 결과 창 직전에 장면 가운데에 TRAPPED 글자 도장(2배, 초록, 1px 상자) 0.3초.</summary>
        void DrawTrapped()
        {
            string text = Loc.T("result.trapped");
            int sc = Fx.TrappedScale, pad = Fx.TrappedPadding;
            int w = PixelCanvas.TextWidth(text, sc) + pad * 2, h = 7 * sc + pad * 2;
            int x = VX + (VW - w) / 2, y = VY + (VH - h) / 2;
            cv.Fill(x, y, w, h, Pa);
            cv.Box(x, y, x + w - 1, y + h - 1, Gn);
            cv.Text(x + pad, y + pad, text, Gn, sc);
        }

        /// <summary>결과 창 미션 줄 글: 미션 이름, 추적도 미션은 뒤에 「최고/기준」.</summary>
        static string ResultMissionText(GameSim sim, RequestEntry e, int i)
        {
            string name = Loc.Tr(e.missionNames[i]);
            if (sim.Missions[i].kind == MissionKind.TraceLimit)
                name += "  " + Mathf.CeilToInt(sim.PeakTracking - 0.001f) + "/" + Mathf.RoundToInt(sim.Missions[i].limit);
            return name;
        }

        void DrawResult(GameView v)
        {
            GameSim sim = v.Sim;
            TrappedDrawn = v.TrappedShowing;
            if (TrappedDrawn) { ResultOffsetY = Fx.ResultRisePx; DrawTrapped(); return; }
            float ws = v.ResultSeconds;
            int off = Fx.ResultOffset(ws);   // W-028 1-7: 아래 8px에서 0.1초 동안 제자리로 올라온다(성공·게임오버 모두)
            ResultOffsetY = off;
            string hint = v.ResultHint;   // 튜토리얼 의뢰를 ★★로 끝냈을 때만 한 줄 덧붙임(글자 폭 때문에 창을 넓힘)
            int w = hint != null ? 272 : 200;
            // D-153: 성공 결과 창에 미션별 판정(✓/✗, 추적도 미션은 최고/기준)을 줄마다 보여 준다
            RequestEntry re = v.Desk.Entry(v.ActiveIndex);
            int rows = sim.Outcome == Outcome.Complete && !sim.Board.Tutorial && re != null ? Mathf.Min(sim.MissionCount, re.missionNames.Length) : 0;
            for (int i = 0; i < rows; i++) w = Mathf.Max(w, PixelCanvas.TextWidth(ResultMissionText(sim, re, i)) + 40);
            int h = 112 + rows * 12;
            ResultMissionRows = rows;
            int x = 222 - w / 2, y = 171 - h / 2 + off;
            bool clear = sim.Outcome == Outcome.Complete;
            cv.Nine("ui/window_frame", x, y, w, h);
            if (clear)
            {
                cv.Text(x + 8, y + 7, Loc.T("result.complete"), Wh);
                if (sim.Board.Tutorial)
                {
                    // W-008: 튜토리얼 의뢰는 별 대신 CLEAR 글자
                    string clearText = Loc.T("result.clear");
                    if (Fx.TickOf(ws) >= Fx.ResultRiseTicks) cv.Text(x + (w - PixelCanvas.TextWidth(clearText, 2)) / 2, y + 40, clearText, Wh, 2);   // 1-7: 올라온 뒤 표시
                }
                else
                {
                    int stars = Mathf.Min(sim.Stars, v.StarsShown);   // 1-7: 별은 하나씩 0.15초 간격으로 찍힌다(아직 안 찍힌 별은 빈 별)
                    int sx = x + (w - (3 * 18 + 2 * 4)) / 2;
                    for (int i = 0; i < 3; i++)
                        cv.BlitScaled(i < stars ? "ui/star_full" : "ui/star_empty", sx + i * 22, y + 32, 2);
                    string s = Loc.T("result.stars", sim.Stars);
                    cv.Text(x + (w - PixelCanvas.TextWidth(s)) / 2, y + 58, s, Wh);
                    for (int i = 0; i < rows; i++)
                    {
                        int ry = y + 72 + i * 12;
                        bool done = sim.MissionDone(i);
                        cv.Blit(done ? "ui/checkbox_done" : "ui/checkbox_empty", x + 14, ry);
                        if (!done) DrawRedX(x + 14, ry);
                        cv.Text(x + 28, ry + 1, ResultMissionText(sim, re, i), done ? Wh : B4);
                    }
                }
                if (hint != null) { hint = Loc.Tr(hint); cv.Text(x + (w - PixelCanvas.TextWidth(hint)) / 2, y + 70 + rows * 12, hint, Cy); }
            }
            else
            {
                cv.Text(x + 8, y + 7, Loc.T("result.game_over"), Wh);
                string a = Loc.T("result.traced"), b = Loc.T("result.failed");
                cv.Text(x + (w - PixelCanvas.TextWidth(a, 2)) / 2, y + 32, a, Rd, 2);
                cv.Text(x + (w - PixelCanvas.TextWidth(b)) / 2, y + 56, b, B3);
            }
            int by = y + h - 30;
            if (clear)
            {
                int bw = 110, bx = x + (w - bw) / 2;
                Button(bx, by, bw, Loc.T("result.btn_desktop"), true);
                cv.Blit("ui/badge_enter", bx + bw - 5, by + 8);
            }
            else
            {
                // W-052: 게임오버 창은 RESTART / DESKTOP 두 버튼(←→·↑↓로 고르고 Enter). 기본 선택은 RESTART
                const int bw2 = 88, gap = 8;
                int bx0 = x + (w - (bw2 * 2 + gap)) / 2;
                int sel = v.GameOverChoice;
                Button(bx0, by, bw2, Loc.T("result.btn_restart"), sel == 0);
                Button(bx0 + bw2 + gap, by, bw2, Loc.T("result.btn_desktop"), sel == 1);
                // ENTER 배지는 선택한 버튼 아래 가운데(버튼 오른쪽에 붙이면 옆 버튼이나 창 밖으로 나간다)
                cv.Blit("ui/badge_enter", bx0 + sel * (bw2 + gap) + (bw2 - cv.WidthOf("ui/badge_enter")) / 2, by + 14);
            }
        }
    }

    /// <summary>
    /// W-050: 눈 깜빡임 시계. 시작 뒤 minSec~maxSec 사이 무작위(시드 고정) 간격마다 closedSec 동안 눈을 감는다.
    /// 화면 시간(Time)에 묶이지 않고 Advance(dt)로만 진행해, 자동 확인이 시간을 직접 흘려 볼 수 있다.
    /// </summary>
    public sealed class BlinkClock
    {
        readonly System.Random rng;
        readonly float minSec, maxSec, closedSec;
        float untilBlink, closedLeft;

        public BlinkClock(int seed, float minSec, float maxSec, float closedSec)
        {
            rng = new System.Random(seed);
            this.minSec = minSec; this.maxSec = maxSec; this.closedSec = closedSec;
            untilBlink = NextInterval();
        }

        float NextInterval() => minSec + (maxSec - minSec) * (float)rng.NextDouble();

        public bool Closed => closedLeft > 0f;
        /// <summary>지금까지 눈을 감은 횟수.</summary>
        public int BlinkCount { get; private set; }

        public void Advance(float dt)
        {
            if (closedLeft > 0f) closedLeft -= dt;
            untilBlink -= dt;
            if (untilBlink <= 0f)
            {
                closedLeft = closedSec;
                BlinkCount++;
                untilBlink = NextInterval();
            }
        }
    }

    /// <summary>
    /// W-050(D-052·D-053): 대화·의뢰 화면 오른쪽 아래 초상의 작은 움직임. 눈 깜빡임(3~5초 간격, 0.1초), 숨쉬기(2.4초 주기, 절반 동안 1px 아래),
    /// 말할 때(새 줄·표정 바뀜, 0.15초 동안 2px 위). 초상 칸(그림 틀 안쪽 3px 여백) 밖으로 나가지 않는 값이다. 시간은 Advance(dt)로만 진행한다.
    /// </summary>
    public sealed class PortraitFx
    {
        public const float BlinkMinSeconds = 3f, BlinkMaxSeconds = 5f, BlinkClosedSeconds = 0.1f;
        public const float BreathPeriodSeconds = 2.4f, BounceSeconds = 0.15f;
        public const int BreathDownPx = 1, BounceUpPx = 2;

        readonly BlinkClock blink = new BlinkClock(5001, BlinkMinSeconds, BlinkMaxSeconds, BlinkClosedSeconds);
        float elapsed, bounceLeft;
        int lastCue;

        public bool EyesClosed => blink.Closed;
        public int BlinkCount => blink.BlinkCount;
        /// <summary>말할 때 튀는 중인가.</summary>
        public bool Bouncing => bounceLeft > 0f;
        /// <summary>그림을 옮길 세로 값(논리 px). 튀는 중 -2, 숨쉬기 아래쪽 반주기 +1, 그 밖 0.</summary>
        public int YOffset => bounceLeft > 0f ? -BounceUpPx : (elapsed % BreathPeriodSeconds >= BreathPeriodSeconds * 0.5f ? BreathDownPx : 0);
        /// <summary>튄 횟수(새 줄·표정 바뀜).</summary>
        public int BounceCount { get; private set; }

        /// <summary>cue는 0이 아닌 값. 이전과 다르면 말할 때 튐을 시작한다(GameView.FaceCue).</summary>
        public void Advance(float dt, int cue)
        {
            elapsed += dt;
            blink.Advance(dt);
            if (bounceLeft > 0f) bounceLeft -= dt;
            if (cue != lastCue)
            {
                lastCue = cue;
                bounceLeft = BounceSeconds;
                BounceCount++;
            }
        }
    }
}
