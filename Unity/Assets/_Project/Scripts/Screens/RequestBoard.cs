using System.Collections.Generic;
using GameOff.Data;

namespace GameOff.Game
{
    public enum RequestState { Locked, New, Clear }

    /// <summary>의뢰 목록 + 진행 저장을 묶어 챕터·의뢰 잠금과 수락 가능 여부를 계산한다(챕터 폴더는 W-005, 02-03 §5-3).</summary>
    public sealed class RequestBoard
    {
        /// <summary>바탕화면에 보이는 챕터 폴더 수(챕터 0~4, W-047: 챕터 3·4는 의뢰 없는 예고 폴더).</summary>
        public const int ChapterCount = 5;

        /// <summary>
        /// 챕터별 예정 의뢰 수(W-047, D-125). 데이터에 없는 의뢰는 바탕화면이 잠긴 줄로만 그린다.
        /// 챕터 4는 예고뿐이라 0이다. 범위 밖 챕터도 0.
        /// </summary>
        public static int PlannedCount(int chapter)
        {
            switch (chapter)
            {
                case 0: return 2;
                case 1: return 6;
                case 2: return 6;
                case 3: return 6;
                default: return 0;
            }
        }

        /// <summary>의뢰가 하나도 없어 예고 칸으로 그리는 챕터인가(W-047).</summary>
        public bool IsTeaserChapter(int chapter) => InChapter(chapter).Count == 0;

        /// <summary>
        /// 이 의뢰를 처음 끝낸 뒤 보여 줄 챕터 끝 예고 화면의 챕터 번호(W-047). 해당 없으면 -1.
        /// 지금은 2-3(챕터 2의 3번째 정식 의뢰) 뒤에 챕터 3 예고 하나뿐이다.
        /// </summary>
        public int PreviewChapterAfter(int i) => !list.entries[i].testEntry && ChapterOf(i) == 2 && IndexInChapter(i) == 2 ? 3 : -1;

        readonly RequestList list;
        readonly ProgressStore progress;

        public RequestBoard(RequestList list, ProgressStore progress)
        {
            this.list = list;
            this.progress = progress;
        }

        public int Count => list.entries.Length;
        public RequestEntry Entry(int i) => list.entries[i];
        public int Best(int i) => progress.GetBest(list.entries[i].id);

        /// <summary>
        /// D-154: 그 의뢰의 m번 미션을 한 번이라도 달성했는가(스테이지 선택 상세의 미션별 별).
        /// 미션 기록이 없는 이전 저장은 최고 별로 짐작한다: ★3이면 모두, ★1 이상이면 최종 미션만.
        /// </summary>
        public bool MissionAchieved(int i, int m)
        {
            int mask = progress.GetMissions(list.entries[i].id);
            if (mask == 0)
            {
                int best = Best(i);
                if (best >= 3) return true;
                return best >= 1 && m == 0;
            }
            return (mask & (1 << m)) != 0;
        }

        /// <summary>튜토리얼 의뢰(별 없음, D-074).</summary>
        public bool IsTutorial(int i) => list.entries[i].level != null && list.entries[i].level.tutorial;

        /// <summary>클리어한 의뢰인가(W-008). 클리어 기록이 있거나, 이전 저장의 별이 1개 이상이면 클리어.</summary>
        public bool IsCleared(int i) => progress.IsCleared(list.entries[i].id) || Best(i) >= 1;

        // ---------- 챕터 ----------

        /// <summary>폴더 아이콘 이름: CH0_HOME(W-007), 아직 없는 챕터는 CH1_???.</summary>
        public static string ChapterName(int chapter) => chapter == 0 ? "CH0_HOME" : "CH" + chapter + "_???";

        public int ChapterOf(int i) => list.entries[i].chapter;

        /// <summary>그 챕터에 속한 의뢰의 목록 번호(목록 순서대로).</summary>
        public List<int> InChapter(int chapter)
        {
            var r = new List<int>();
            for (int i = 0; i < list.entries.Length; i++)
                if (list.entries[i].chapter == chapter && !list.entries[i].testEntry) r.Add(i);   // W-038: 시험 의뢰는 챕터 목록·번호에 세지 않는다
            return r;
        }

        /// <summary>챕터 안 몇 번째 의뢰인가(0부터).</summary>
        public int IndexInChapter(int i) => InChapter(ChapterOf(i)).IndexOf(i);

        /// <summary>"0-1" 같은 의뢰 번호(챕터-순서, 1부터).</summary>
        public string Number(int i) => list.entries[i].testEntry ? ChapterOf(i) + "-0" : ChapterOf(i) + "-" + (IndexInChapter(i) + 1);   // W-035: 시험 의뢰는 챕터-0

        /// <summary>바탕화면 아이콘 이름: REQ_0-1.</summary>
        public string RequestName(int i) => (list.entries[i].testEntry ? "TEST_" : "REQ_") + Number(i);

        /// <summary>
        /// 챕터가 열려 있는가: 플레이할 수 있는 의뢰(레벨)가 있고, 앞 챕터의 의뢰가 모두 클리어.
        /// 의뢰가 없는 챕터는 항상 잠김.
        /// </summary>
        public bool ChapterOpen(int chapter)
        {
            bool any = false;
            for (int i = 0; i < list.entries.Length; i++)
            {
                RequestEntry e = list.entries[i];
                if (e.testEntry) continue;   // W-038: 시험 의뢰는 챕터 잠금에 영향을 주지 않는다
                if (e.chapter == chapter && e.level != null) any = true;
                if (e.chapter < chapter && !IsCleared(i)) return false;
            }
            return any;
        }

        // ---------- 의뢰 ----------

        /// <summary>챕터가 열려 있고, 챕터 안 앞 의뢰가 클리어면 열린다(챕터의 첫 의뢰는 항상 열림).</summary>
        public bool IsUnlocked(int i)
        {
            if (!ChapterOpen(ChapterOf(i))) return false;
            if (list.entries[i].testEntry) return true;   // W-035: 시험 의뢰는 잠금 없음
            int pos = IndexInChapter(i);
            if (pos == 0) return true;
            return IsCleared(InChapter(ChapterOf(i))[pos - 1]);
        }

        /// <summary>레벨이 있고 열려 있어야 수락할 수 있다.</summary>
        public bool IsPlayable(int i) => list.entries[i].level != null && IsUnlocked(i);

        public RequestState State(int i)
        {
            if (!IsPlayable(i)) return RequestState.Locked;
            return IsCleared(i) ? RequestState.Clear : RequestState.New;
        }
    }
}
