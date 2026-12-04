using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FourSeasons
{
    /// <summary>
    /// 오픈월드 퀘스트. NPC에게서 퀘스트를 받아 동시에 최대 3개까지 진행한다.
    /// 계절 맵마다 챕터가 있고, 퀘스트가 갈수록 어려운 사냥터(1→2→3단계 몬스터)를 요구한다.
    /// 챕터의 퀘스트를 모두 끝내야 「수호자」 퀘스트가 열리고, 그걸 끝내면 다음 계절의 분수 포탈이 열린다.
    /// 화면 UI: 진행 중 퀘스트 목록, 목표 마커, NPC 머리 위 ! / ?, 대화창 (미니맵은 GameUI가 그린다).
    /// </summary>
    public class QuestManager : MonoBehaviour
    {
        public static QuestManager Instance { get; private set; }
        public const int MaxActive = 3;

        public Material beaconMat;            // 목표 빛기둥

        static readonly bool[] open = { true, false, false, false };
        public static bool IsOpen(int s) { return s < 0 || s > 3 || open[s]; }

        // ---- 이름표 (빌더·퀘스트 공용)
        public static readonly string[] ItemNames = { "빛나는 벚꽃 송이", "반딧불 병", "붉은 감", "눈꽃 결정" };
        public static readonly string[] BossNames = { "벚꽃 노목", "거대 수박", "호박 대왕", "눈꽃 눈사람" };
        static readonly string[] LampNames = { "벚꽃 등불", "연꽃 등불", "단풍 등불", "눈꽃 등불" };
        static readonly string[,] MonNames =
        {
            { "아기 벚꽃 정령", "벚꽃 수호병", "벚꽃 파수꾼" },
            { "아기 수박 정령", "수박 수호병", "수박 파수꾼" },
            { "아기 호박 정령", "호박 수호병", "호박 파수꾼" },
            { "아기 눈토끼 정령", "눈꽃 수호병", "눈꽃 파수꾼" },
        };
        public static string MonsterName(int s, int t) { return MonNames[s, t]; }
        // 계절 마을 사람 두 명: a = 마을 대표(전투 의뢰), b = 마을 주민(수집·등불 의뢰)
        public static readonly string[] NpcA = { "레온", "마레", "모란 할머니", "노아" };
        public static readonly string[] NpcB = { "릴리", "솔", "단이", "한스 할아버지" };
        public static readonly string[] NpcATitle = { "벚꽃 마을 기사단장", "반딧불 마을 순찰대장", "단풍 마을 촌장", "설화 마을 파수대장" };
        public static readonly string[] NpcBTitle = { "꽃집 주인", "등불 장수", "감 농장 일꾼", "눈꽃 공예가" };
        public static string NpcId(int s, char ab) { return "s" + s + ab; }

        class Obj
        {
            public string kind, npc, label; public int season, tier = -1, need = 1, have; public Vector3 pos; public float radius = 7f;
            public bool Done { get { return have >= need; } }
        }
        class Step
        {
            public Obj[] objs; public string[] dialog;
            public System.Action onDone;
        }
        enum QState { Hidden, Available, Active, Done }
        class Quest
        {
            public string id, title, giver; public int chapter, reward; public bool main;
            public string[] prereq = new string[0];
            public string[] offer;
            public List<Step> steps = new List<Step>();
            public int cur; public QState state;
            public Step Cur { get { return cur < steps.Count ? steps[cur] : null; } }
        }

        readonly List<Quest> quests = new List<Quest>();
        readonly Dictionary<string, Quest> byId = new Dictionary<string, Quest>();
        readonly List<Quest> active = new List<Quest>();
        int tracked;

        // ---- 자동 점검·외부 조회용
        public int ActiveCount { get { return active.Count; } }
        public string ActiveTitles { get { var s = new List<string>(); foreach (var q in active) s.Add(q.title + "(" + (q.cur + 1) + "/" + q.steps.Count + ")"); return string.Join(", ", s); } }
        public string State(string id) { return byId.TryGetValue(id, out var q) ? q.state.ToString() : "?"; }
        public bool AllDone { get { foreach (var q in quests) if (q.state != QState.Done) return false; return true; } }
        public string ChapterProgress(int s) { int d = 0, n = 0; foreach (var q in quests) if (q.chapter == s) { n++; if (q.state == QState.Done) d++; } return d + "/" + n; }
        public string[] AvailableAt(string npc) { var l = new List<string>(); foreach (var q in quests) if (q.state == QState.Available && q.giver == npc) l.Add(q.id); return l.ToArray(); }
        public string[] ActiveIds { get { var l = new List<string>(); foreach (var q in active) l.Add(q.id); return l.ToArray(); } }
        public string CurStepDesc(string id) { if (!byId.TryGetValue(id, out var q) || q.Cur == null) return "-"; var l = new List<string>(); foreach (var o in q.Cur.objs) l.Add(o.kind + ":" + o.have + "/" + o.need); return string.Join(",", l); }

        // 대화
        string[] dlgLines; int dlgIdx; float dlgStart; System.Action dlgDone; Npc dlgNpc;
        public bool InDialog { get { return dlgLines != null; } }
        bool reenableNext;

        LineRenderer beacon;
        float blockedMsgCd;
        string stepToast; float stepToastUntil;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < 4; i++) open[i] = i == 0;
            BuildQuests();
            foreach (var q in quests) byId[q.id] = q;
            Accept(byId["prologue"], false);
            RefreshAvailable();
        }

        void Start()
        {
            foreach (var it in new List<QuestItem>(FindAllItems())) it.gameObject.SetActive(IsOpen(it.season));
            if (ZoneDirector.Instance != null) ZoneDirector.Instance.SpawnZone(0);

            var go = new GameObject("QuestBeacon");
            beacon = go.AddComponent<LineRenderer>();
            beacon.positionCount = 2; beacon.useWorldSpace = true;
            beacon.widthMultiplier = 1.1f;
            beacon.sharedMaterial = beaconMat;
            beacon.startColor = new Color(1f, 0.85f, 0.4f, 0.75f);
            beacon.endColor = new Color(1f, 0.85f, 0.4f, 0f);
            beacon.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static QuestItem[] FindAllItems() { return Resources.FindObjectsOfTypeAll<QuestItem>(); }

        // ------------------------------------------------------------ 퀘스트 구성
        static Obj Talk(string npc, string label) { return new Obj { kind = "talk", npc = npc, label = label }; }
        static Obj Kill(int s, int tier, int need, string label) { return new Obj { kind = "kill", season = s, tier = tier, need = need, label = label }; }

        void BuildQuests()
        {
            // ---- 서막: 별빛 광장
            var pro = new Quest { id = "prologue", title = "별빛 분수의 부름", chapter = -1, main = true, reward = 30 };
            pro.steps.Add(new Step
            {
                objs = new[] { Talk("guide", "길잡이 세라핀과 이야기하기") },
                dialog = new[]
                {
                    "세라핀|어서 오세요, 계절의 기사님. 저는 별빛 광장의 길잡이 세라핀이에요.",
                    "세라핀|천구의를 움직이던 네 개의 계절 조각이 흩어지면서, 정원의 계절들이 각자의 섬으로 떨어져 나갔어요.",
                    "세라핀|광장 둘레에 계절의 문이 네 개 있어요. 문 앞에서 [F]를 누르면 그 계절 마을로 건너가요. 지금은 북서쪽 봄의 문만 열려 있어요.",
                    "세라핀|지금 열려 있는 건 봄의 섬 하나뿐이에요. 다녀오면 성 앞마당의 수호자가 기다리고 있을 거예요.",
                    "세라핀|몬스터를 쓰러뜨리면 코인이 나와요. 광장의 상인 모리 할아버지(또는 [K])에게서 스킬과 능력을 강화해 가세요!",
                },
            });
            pro.steps.Add(new Step { objs = new[] { new Obj { kind = "reach", pos = WorldMap.ArrivalPos(0), radius = 12f, label = "봄의 문으로 벚꽃 마을에 도착하기" } } });
            quests.Add(pro);

            string[] ItemDir = { "마을 바깥 들판", "반딧불 호숫가", "단풍 숲길", "눈 덮인 언덕" };
            for (int s = 0; s < 4; s++)
            {
                string sn = WorldMap.SeasonNames[s];
                string a = NpcId(s, 'a'), b = NpcId(s, 'b');
                string An = NpcA[s], Bn = NpcB[s];
                string prev = s == 0 ? "prologue" : "c" + (s - 1) + "_guardian";
                int S = s;
                int tierBase = s * 3;

                // 1) 마을 대표의 첫 번째 의뢰: 1단계 사냥터
                var q1 = new Quest
                {
                    id = "c" + s + "_q1", title = sn + "의 첫 걸음", giver = a, chapter = s, main = true, prereq = new[] { prev }, reward = 50 + 40 * s,
                    offer = new[] { An + "|어서 와요, 기사님. " + NpcATitle[s] + " " + An + "입니다.", An + "|마을 바깥 첫 번째 사냥터에서 " + MonsterName(s, 0) + "(Lv." + (tierBase + 1) + ")이 늘어나고 있어요. " + (5 + s) + "마리만 쫓아 주세요." },
                };
                q1.steps.Add(new Step { objs = new[] { Kill(s, 0, 5 + s, MonsterName(s, 0) + " 쓰러뜨리기") } });
                q1.steps.Add(new Step { objs = new[] { Talk(a, An + "에게 보고하기") }, dialog = new[] { An + "|고마워요! 이제 마을이 조금은 안전해졌어요.", An + "|사례를 드릴게요. 코인으로 [K] 강화소에서 장비를 단단히 하고 오세요." } });
                quests.Add(q1);

                // 2) 주민의 수집 의뢰
                var q2 = new Quest
                {
                    id = "c" + s + "_q2", title = ItemNames[s] + " 모으기", giver = b, chapter = s, prereq = new[] { prev }, reward = 50 + 40 * s,
                    offer = new[] { Bn + "|안녕하세요, " + NpcBTitle[s] + " " + Bn + "예요.", Bn + "|" + ItemDir[s] + "에 " + ItemNames[s] + "이(가) 떨어져 있대요. 다섯 개만 모아 주실래요?" },
                };
                q2.steps.Add(new Step { objs = new[] { new Obj { kind = "collect", season = s, need = 5, label = ItemNames[s] + " 모으기" } } });
                q2.steps.Add(new Step { objs = new[] { Talk(b, Bn + "에게 전해 주기") }, dialog = new[] { Bn + "|와, 정말 고마워요! 이걸로 마을 축제 준비를 할 수 있겠어요.", Bn + "|기사님 덕분에 " + sn + "의 빛이 마을에 퍼지겠네요." } });
                quests.Add(q2);

                // 3) 두 번째 사냥터 (2단계 몬스터)
                var q3 = new Quest
                {
                    id = "c" + s + "_q3", title = "깊은 숲의 " + MonsterName(s, 1), giver = a, chapter = s, main = true, prereq = new[] { "c" + s + "_q1" }, reward = 90 + 70 * s,
                    offer = new[] { An + "|첫 번째 사냥터를 정리해 줘서 고마워요. 그런데 더 안쪽에 더 센 녀석들이 있어요.", An + "|" + MonsterName(s, 1) + "(Lv." + (tierBase + 2) + ") " + (6 + s) + "마리를 부탁해요. 이전보다 훨씬 단단하니 준비하고 가세요." },
                };
                q3.steps.Add(new Step { objs = new[] { Kill(s, 1, 6 + s, MonsterName(s, 1) + " 쓰러뜨리기") } });
                q3.steps.Add(new Step { objs = new[] { Talk(a, An + "에게 보고하기") }, dialog = new[] { An + "|대단해요! 그 녀석들을 이렇게 빨리…", An + "|남은 건 가장 안쪽 사냥터예요. 등불 일은 " + Bn + "이(가) 부탁할 거예요." } });
                quests.Add(q3);

                // 4) 등불 + 세 번째 사냥터 (3단계 몬스터)
                var q4 = new Quest
                {
                    id = "c" + s + "_q4", title = sn + "의 등불 밝히기", giver = b, chapter = s, prereq = new[] { "c" + s + "_q2", "c" + s + "_q3" }, reward = 110 + 80 * s,
                    offer = new[] { Bn + "|마지막 부탁이에요. 사냥터마다 꺼진 " + LampNames[s] + "이 있어요.", Bn + "|가장 안쪽 등불 곁에는 " + MonsterName(s, 2) + "(Lv." + (tierBase + 3) + ")이 지키고 있어요. " + (3 + s) + "마리를 쓰러뜨리고 세 등불을 모두 밝혀 주세요." },
                };
                var lampObjs = LampObjs(s);
                var q4objs = new List<Obj>(lampObjs); q4objs.Add(Kill(s, 2, 3 + s, MonsterName(s, 2) + " 쓰러뜨리기"));
                q4.steps.Add(new Step { objs = q4objs.ToArray() });
                q4.steps.Add(new Step { objs = new[] { Talk(b, Bn + "에게 알리기") }, dialog = new[] { Bn + "|멀리서도 불빛이 보여요! 길손들이 안심하겠어요.", Bn + "|이제 성 앞마당의 수호자에게 갈 수 있을 거예요." } });
                quests.Add(q4);

                // 5) 수호자
                string[] back;
                if (s == 0) back = new[] { An + "|봄의 조각이군요! 정말 해냈어요!", An + "|세라핀에게 알려 주세요. 광장 북동쪽에 여름의 문이 열렸을 거예요." };
                else if (s == 1) back = new[] { An + "|여름의 조각까지! 정원이 한층 따뜻해졌어요.", An + "|광장 남동쪽에 가을의 문이 열렸어요. 단풍 마을의 몬스터는 더 강하니 조심하세요." };
                else if (s == 2) back = new[] { An + "|가을의 조각도 찾았군요. 이제 마지막 하나 남았어요.", An + "|광장 남서쪽에 겨울의 문이 열렸어요. 가장 어려운 길이 될 거예요." };
                else back = new[] { An + "|네 개의 조각이 모두 모였어요! 천구의가 깨어나 정원에 계절이 돌아왔어요.", An + "|정말 고마워요, 계절의 기사님. 이제 정원을 마음껏 거닐고, 더 강해져 보세요." };
                var g = new Quest
                {
                    id = "c" + s + "_guardian", title = sn + "의 수호자", giver = a, chapter = s, main = true, reward = 200 + 150 * s,
                    prereq = new[] { "c" + s + "_q1", "c" + s + "_q2", "c" + s + "_q3", "c" + s + "_q4" },
                    offer = new[] { An + "|모든 준비가 끝났어요. " + sn + "의 성 앞마당으로 가세요!", An + "|수호자 " + BossNames[s] + "(Lv." + (tierBase + 4) + ")을(를) 물리치고 조각을 되찾아 주세요." },
                };
                g.steps.Add(new Step
                {
                    objs = new[] { new Obj { kind = "reach", pos = WorldMap.CourtPos(s), radius = 11f, label = sn + "의 성 앞마당으로 가기" } },
                    onDone = () => { if (ZoneDirector.Instance != null) ZoneDirector.Instance.SpawnBoss(S); },
                });
                g.steps.Add(new Step { objs = new[] { new Obj { kind = "boss", season = s, label = "수호자 · " + BossNames[s] + " 물리치기" } } });
                g.steps.Add(new Step { objs = new[] { new Obj { kind = "shard", season = s, label = sn + "의 조각 줍기" } } });
                g.steps.Add(new Step
                {
                    objs = new[] { Talk(a, An + "에게 " + sn + "의 조각 보여주기") },
                    dialog = back,
                    onDone = () => { if (S < 3) OpenZone(S + 1); },
                });
                quests.Add(g);
            }
        }

        Obj[] LampObjs(int s)
        {
            var lm = WorldMap.Landmarks(s);
            var r = new Obj[lm.Length];
            for (int i = 0; i < lm.Length; i++) r[i] = new Obj { kind = "reach", pos = lm[i], radius = 4f, label = LampNames[s] + " " + (i + 1) + " 밝히기" };
            return r;
        }

        // ------------------------------------------------------------ 상태
        bool PrereqDone(Quest q) { foreach (var p in q.prereq) if (!byId.TryGetValue(p, out var pq) || pq.state != QState.Done) return false; return true; }

        void RefreshAvailable()
        {
            foreach (var q in quests)
                if (q.state == QState.Hidden && (q.chapter < 0 || IsOpen(q.chapter)) && PrereqDone(q)) q.state = QState.Available;
        }

        void Accept(Quest q, bool toast)
        {
            if (q.state == QState.Active || q.state == QState.Done) return;
            q.state = QState.Active; q.cur = 0;
            foreach (var st in q.steps) foreach (var o in st.objs) o.have = 0;
            active.Add(q);
            tracked = active.Count - 1;
            if (toast) ShowStepToast("퀘스트 수락 · " + q.title);
        }

        void Complete(Quest q)
        {
            q.state = QState.Done;
            active.Remove(q);
            if (tracked >= active.Count) tracked = Mathf.Max(0, active.Count - 1);
            RefreshAvailable();
            string rew = "";
            var pr = PlayerProgress.Instance;
            if (q.reward > 0 && pr != null) { pr.AddCoins(q.reward); rew = "  (+" + q.reward + " 코인)"; }
            ShowStepToast("퀘스트 완료 · " + q.title + rew);
            var pl = ThirdPersonController.Instance;
            if (pl != null) { Fx.Burst(pl.transform.position + Vector3.up * 1.2f, new Color(1f, 0.85f, 0.4f), 36, 4f, 0.25f, -0.03f); Fx.Ring(pl.transform.position, 3.5f, new Color(1f, 0.85f, 0.4f), 0.7f); }
            if (q.chapter >= 0 && q.chapter < 4)
            {
                bool chapterLeft = false;
                foreach (var o in quests) if (o.chapter == q.chapter && o.state != QState.Done && !o.id.EndsWith("_guardian")) chapterLeft = true;
                Quest gq; byId.TryGetValue("c" + q.chapter + "_guardian", out gq);
                if (!chapterLeft && gq != null && gq.state == QState.Available && GameFlow.Instance != null)
                    GameFlow.Instance.Toast(WorldMap.SeasonNames[q.chapter] + "의 의뢰를 모두 끝냈어요! " + NpcA[q.chapter] + "에게서 「" + gq.title + "」을 받으세요", 4.5f);
            }
        }

        // ------------------------------------------------------------ 진행 처리
        void Progress(string kind, int season, string npc = null, Quest only = null, int tier = -1)
        {
            foreach (var q in new List<Quest>(active))
            {
                if (only != null && q != only) continue;
                var st = q.Cur; if (st == null) continue;
                bool changed = false;
                foreach (var o in st.objs)
                {
                    if (o.Done || o.kind != kind) continue;
                    if (kind == "talk" && o.npc != npc) continue;
                    if (kind != "talk" && kind != "reach" && o.season != season) continue;
                    if (kind == "kill" && o.tier >= 0 && o.tier != tier) continue;
                    o.have++; changed = true;
                }
                if (changed) CheckStep(q);
            }
        }

        void CheckStep(Quest q)
        {
            var st = q.Cur; if (st == null) return;
            foreach (var o in st.objs) if (!o.Done) return;
            q.cur++;
            if (st.onDone != null) st.onDone();
            if (q.cur >= q.steps.Count) Complete(q);
            else if (q.state == QState.Active) ShowStepToast(q.title + " · " + q.Cur.objs[0].label);
        }

        void ShowStepToast(string msg) { stepToast = msg; stepToastUntil = Time.time + 3.5f; }

        public void OnKill(int season, int tier, bool boss) { Progress(boss ? "boss" : "kill", season, null, null, tier); }

        /// <summary>수집 퀘스트가 진행 중일 때만 수집품을 주울 수 있다.</summary>
        public bool WantsItem(int season)
        {
            foreach (var q in active) { var st = q.Cur; if (st == null) continue; foreach (var o in st.objs) if (o.kind == "collect" && o.season == season && !o.Done) return true; }
            return false;
        }

        public void OnCollect(int season, string itemName)
        {
            Progress("collect", season);
            int have = 0, need = 0;
            foreach (var q in quests) foreach (var st in q.steps) foreach (var o in st.objs) if (o.kind == "collect" && o.season == season && q.state == QState.Active) { have = o.have; need = o.need; }
            if (GameFlow.Instance != null) GameFlow.Instance.Toast(itemName + " 획득" + (need > 0 ? " (" + Mathf.Min(have, need) + "/" + need + ")" : ""), 2f);
        }
        public void OnShard(int season) { Progress("shard", season); }

        public void OpenZone(int s)
        {
            if (s < 0 || s > 3 || open[s]) return;
            open[s] = true;
            foreach (var it in FindAllItems()) if (it.season == s) it.gameObject.SetActive(true);
            if (ZoneDirector.Instance != null) ZoneDirector.Instance.SpawnZone(s);
            RefreshAvailable();
            if (GameFlow.Instance != null) GameFlow.Instance.Toast("별빛 광장에 " + WorldMap.SeasonNames[s] + "의 문이 열렸어요!", 4f);
        }

        // ------------------------------------------------------------ 대화
        public void Talk(Npc npc)
        {
            if (InDialog || npc == null) return;
            string id = npc.id;
            // 1) 진행 중 퀘스트의 대화 목표
            foreach (var q in active)
            {
                var st = q.Cur; if (st == null) continue;
                foreach (var o in st.objs)
                    if (o.kind == "talk" && !o.Done && o.npc == id)
                    {
                        var qq = q;
                        StartDialog(st.dialog ?? new[] { npc.displayName + "|고마워요!" }, npc, () => Progress("talk", 0, id, qq));
                        return;
                    }
            }
            // 2) 줄 수 있는 퀘스트
            foreach (var q in quests)
            {
                if (q.state != QState.Available || q.giver != id) continue;
                if (active.Count >= MaxActive)
                {
                    StartDialog(new[] { npc.displayName + "|부탁할 일이 있지만… 지금 맡은 일이 너무 많아 보여요.", npc.displayName + "|퀘스트는 한 번에 " + MaxActive + "개까지예요. 하나를 끝내고 다시 와 주세요!" }, npc, null);
                    return;
                }
                var qq = q;
                StartDialog(q.offer ?? new[] { npc.displayName + "|부탁이 있어요." }, npc, () => Accept(qq, true));
                return;
            }
            // 3) 상인: 강화소
            if (id == "merchant")
            {
                StartDialog(new[] { npc.displayName + "|허허, 어서 오게. 모험에서 번 코인으로 스킬과 장비를 단단히 하고 가게나.", npc.displayName + "|[K]를 눌러도 언제든 강화소를 열 수 있다네." }, npc,
                    () => { if (GameUI.Instance != null) GameUI.Instance.OpenShop(); });
                return;
            }
            // 4) 평소 대사
            string line = npc.idleLines != null && npc.idleLines.Length > 0 ? npc.idleLines[Random.Range(0, npc.idleLines.Length)] : "…";
            var tq = Tracked;
            string hint = tq != null ? "지금은 「" + tq.title + "」부터 해 볼까요?" : "";
            var lines = string.IsNullOrEmpty(hint) ? new[] { npc.displayName + "|" + line } : new[] { npc.displayName + "|" + line, npc.displayName + "|" + hint };
            StartDialog(lines, npc, null);
        }

        void StartDialog(string[] lines, Npc npc, System.Action done)
        {
            dlgLines = lines; dlgIdx = 0; dlgStart = Time.unscaledTime; dlgDone = done; dlgNpc = npc;
            var p = ThirdPersonController.Instance; if (p != null) p.controlEnabled = false;
            if (npc != null) npc.SetTalking(true);
        }

        void AdvanceDialog()
        {
            string text = DialogText(dlgLines[dlgIdx]);
            int shown = Mathf.FloorToInt((Time.unscaledTime - dlgStart) * 38f);
            if (shown < text.Length) { dlgStart = -999f; return; }
            dlgIdx++; dlgStart = Time.unscaledTime;
            if (dlgIdx >= dlgLines.Length) EndDialog();
        }

        void EndDialog()
        {
            var done = dlgDone;
            if (dlgNpc != null) dlgNpc.SetTalking(false);
            dlgLines = null; dlgDone = null; dlgNpc = null;
            reenableNext = true;
            if (done != null) done();
        }

        /// <summary>자동 점검용: 대화를 바로 끝낸다.</summary>
        public void DebugFinishDialog() { int guard = 0; while (InDialog && guard++ < 50) { dlgStart = -999f; AdvanceDialog(); } }

        static string DialogName(string l) { int i = l.IndexOf('|'); return i > 0 ? l.Substring(0, i) : ""; }
        static string DialogText(string l) { int i = l.IndexOf('|'); return i > 0 ? l.Substring(i + 1) : l; }

        Npc NearNpc()
        {
            Npc best = null; float bd = float.MaxValue;
            var p = ThirdPersonController.Instance; if (p == null) return null;
            foreach (var n in Npc.All)
            {
                if (!n.PlayerNear) continue;
                float d = (n.transform.position - p.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        char NpcMark(string id)
        {
            foreach (var q in active) { var st = q.Cur; if (st == null) continue; foreach (var o in st.objs) if (o.kind == "talk" && !o.Done && o.npc == id) return '?'; }
            foreach (var q in quests) if (q.state == QState.Available && q.giver == id) return '!';
            return ' ';
        }

        Quest Tracked { get { return active.Count == 0 ? null : active[Mathf.Clamp(tracked, 0, active.Count - 1)]; } }

        void Update()
        {
            var gf = GameFlow.Instance;
            var p = ThirdPersonController.Instance;
            if (gf == null || p == null) return;
            var ui = GameUI.Instance;
            bool uiBusy = ui != null && ui.Busy;
            if (reenableNext && !InDialog) { reenableNext = false; if (gf.IsPlaying && !uiBusy && !(PlayerStats.Instance != null && PlayerStats.Instance.Dead)) p.controlEnabled = true; }

            var k = Keyboard.current; var g = Gamepad.current; var m = Mouse.current;
            if (InDialog)
            {
                bool adv = (k != null && (k.fKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame))
                        || (m != null && m.leftButton.wasPressedThisFrame)
                        || (g != null && (g.buttonSouth.wasPressedThisFrame || g.buttonNorth.wasPressedThisFrame));
                if (adv) AdvanceDialog();
            }
            else if (gf.IsPlaying && p.controlEnabled && !uiBusy)
            {
                bool interact = (k != null && (k.fKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame)) || (g != null && g.buttonNorth.wasPressedThisFrame);
                if (interact) { var n = NearNpc(); if (n != null) Talk(n); }
                bool cycle = (k != null && k.tabKey.wasPressedThisFrame) || (g != null && g.dpad.right.wasPressedThisFrame);
                if (cycle && active.Count > 0) tracked = (tracked + 1) % active.Count;
            }

            // 도착 목표
            if (gf.IsPlaying)
                foreach (var q in new List<Quest>(active))
                {
                    var st = q.Cur; if (st == null) continue;
                    foreach (var o in st.objs)
                        if (o.kind == "reach" && !o.Done)
                        {
                            Vector3 d = p.transform.position - o.pos; d.y = 0;
                            if (d.sqrMagnitude < o.radius * o.radius)
                            {
                                o.have = o.need;
                                Fx.Burst(o.pos + Vector3.up * 2f, new Color(1f, 0.85f, 0.45f), 30, 5f, 0.3f, -0.03f);
                                Fx.Ring(o.pos, 3f, new Color(1f, 0.85f, 0.45f), 0.6f);
                                if (LampLit != null) LampLit(o.pos);
                                CheckStep(q);
                                break;
                            }
                        }
                }

            // 빛기둥: 추적 중인 퀘스트
            if (beacon != null)
            {
                Vector3 t;
                bool has = TryTarget(out t);
                beacon.enabled = has && gf.IsPlaying;
                if (has)
                {
                    float w = 0.9f + 0.25f * Mathf.Sin(Time.time * 3f);
                    beacon.widthMultiplier = w;
                    beacon.SetPosition(0, t + Vector3.up * 0.2f);
                    beacon.SetPosition(1, t + Vector3.up * 38f);
                }
            }

            // 미니맵 표시
            GameUI.Marks.Clear();
            if (gf.IsPlaying)
            {
                foreach (var n in Npc.All)
                {
                    char mk = NpcMark(n.id);
                    GameUI.Marks.Add(new GameUI.MapMark { pos = n.transform.position, col = mk == '!' ? new Color(1f, 0.82f, 0.35f) : mk == '?' ? new Color(0.55f, 0.85f, 1f) : new Color(0.45f, 1f, 0.55f), size = mk == ' ' ? 4f : 6f, ring = mk != ' ' });
                }
                var trq = Tracked;
                foreach (var q in active)
                {
                    Vector3 t;
                    if (!TargetOf(q, out t)) continue;
                    bool tr = q == trq;
                    GameUI.Marks.Add(new GameUI.MapMark { pos = t, col = tr ? new Color(1f, 0.8f, 0.3f) : new Color(0.55f, 0.85f, 1f), size = (tr ? 7f : 5f) + 1.5f * Mathf.Sin(Time.time * 5f), ring = tr });
                }
            }
        }

        public static System.Action<Vector3> LampLit;

        public bool TryTarget(out Vector3 pos) { return TargetOf(Tracked, out pos); }

        bool TargetOf(Quest q, out Vector3 pos)
        {
            pos = Vector3.zero;
            if (q == null) return false;
            var st = q.Cur; if (st == null) return false;
            var p = ThirdPersonController.Instance;
            Vector3 from = p != null ? p.transform.position : Vector3.zero;
            float bestD = float.MaxValue; bool found = false;
            foreach (var o in st.objs)
            {
                if (o.Done) continue;
                Vector3 c; bool ok = true;
                switch (o.kind)
                {
                    case "talk":
                        ok = false; c = Vector3.zero;
                        foreach (var n in Npc.All) if (n.id == o.npc) { c = n.transform.position; ok = true; break; }
                        break;
                    case "reach": c = o.pos; break;
                    case "kill":
                    {
                        Enemy best = null; float bd = float.MaxValue;
                        foreach (var e in Enemy.All) if (!e.Dead && !e.boss && e.season == o.season && (o.tier < 0 || e.tier == o.tier)) { float d = (e.transform.position - from).sqrMagnitude; if (d < bd) { bd = d; best = e; } }
                        c = best != null ? best.transform.position : WorldMap.FieldCenter(o.season, Mathf.Max(0, o.tier));
                        break;
                    }
                    case "collect":
                    {
                        QuestItem best = null; float bd = float.MaxValue;
                        foreach (var it in QuestItem.All) if (it.season == o.season && it.gameObject.activeInHierarchy) { float d = (it.transform.position - from).sqrMagnitude; if (d < bd) { bd = d; best = it; } }
                        ok = best != null; c = ok ? best.transform.position : Vector3.zero; c.y = 0f;
                        break;
                    }
                    case "boss":
                        c = WorldMap.CourtPos(o.season);
                        foreach (var e in Enemy.All) if (e.boss && !e.Dead && e.season == o.season) { c = e.transform.position; break; }
                        break;
                    case "shard":
                        c = WorldMap.CourtPos(o.season);
                        if (ZoneDirector.Instance != null && ZoneDirector.Instance.shards[o.season] != null && ZoneDirector.Instance.shards[o.season].gameObject.activeInHierarchy)
                        { c = ZoneDirector.Instance.shards[o.season].transform.position; c.y = 0f; }
                        break;
                    default: ok = false; c = Vector3.zero; break;
                }
                if (!ok) continue;
                // 다른 맵에 있으면 현재 맵의 포탈을 안내
                if (p != null && WorldMap.MapIndex(c) != WorldMap.MapIndex(from))
                {
                    int mp = WorldMap.MapIndex(from);
                    c = mp == WorldMap.Plaza ? WorldMap.HubPortalPos(WorldMap.MapIndex(c)) : WorldMap.PortalPos(mp);
                }
                float dd = (c - from).sqrMagnitude;
                if (dd < bestD) { bestD = dd; pos = c; found = true; }
            }
            return found;
        }

        // ------------------------------------------------------------ 화면
        static readonly Color Gold = new Color(1f, 0.82f, 0.35f, 1f);
        static readonly Color Sky = new Color(0.55f, 0.85f, 1f, 1f);

        void OnGUI()
        {
            var gf = GameFlow.Instance;
            if (gf == null || !gf.IsPlaying) return;
            GUI.depth = -5;
            float W = Screen.width, H = Screen.height, s = H / 1080f;
            GameUI.S = s;
            var cam = Camera.main;
            var ui = GameUI.Instance;
            bool busy = ui != null && ui.win != GameUI.Win.None;

            var pl = ThirdPersonController.Instance;
            var trackedQ = Tracked;

            // ---- 퀘스트 목록 (최대 3개)
            float qx = W - 440 * s, qy = (ui != null ? ui.mapBottom : 340 * s) + 6 * s, qw = 400 * s;
            if (!busy)
            {
                int chapter = 0; for (int z = 3; z >= 0; z--) if (IsOpen(z)) { chapter = z; break; }
                GameUI.Txt(new Rect(qx, qy, qw, 26 * s), "퀘스트 " + active.Count + "/" + MaxActive + "   ·   " + WorldMap.SeasonNames[chapter] + " 챕터 " + ChapterProgress(chapter), 19, new Color(1f, 0.95f, 0.85f, 0.95f), TextAnchor.MiddleLeft, true);
                qy += 32 * s;
                foreach (var q in active)
                {
                    var st = q.Cur; if (st == null) continue;
                    bool tr = q == trackedQ;
                    float hgt = (46 + st.objs.Length * 28) * s;
                    var qr = new Rect(qx - 14 * s, qy - 6 * s, qw + 28 * s, hgt);
                    GameUI.Panel(qr, new Color(0.08f, 0.07f, 0.16f, tr ? 0.78f : 0.55f), 16 * s);
                    GameUI.Frame(qr, q.main ? new Color(Gold.r, Gold.g, Gold.b, tr ? 0.9f : 0.4f) : new Color(Sky.r, Sky.g, Sky.b, tr ? 0.9f : 0.4f), 2 * s, 16 * s);
                    GameUI.Txt(new Rect(qx, qy, qw, 32 * s), (tr ? "▶ " : "") + (q.main ? "★ " : "◆ ") + q.title, 23, q.main ? new Color(1f, 0.86f, 0.45f, 1f) : new Color(0.7f, 0.9f, 1f, 1f), TextAnchor.MiddleLeft, true);
                    float y = qy + 36 * s;
                    foreach (var o in st.objs)
                    {
                        string cnt = o.need > 1 ? "  " + Mathf.Min(o.have, o.need) + "/" + o.need : "";
                        GameUI.Txt(new Rect(qx + 6 * s, y, qw, 28 * s), (o.Done ? "● " : "○ ") + o.label + cnt, 19, o.Done ? new Color(0.7f, 1f, 0.7f, 0.9f) : Color.white);
                        y += 28 * s;
                    }
                    qy += hgt + 8 * s;
                }
                if (active.Count > 1) GameUI.Txt(new Rect(qx, qy, qw, 24 * s), "[Tab] 추적 퀘스트 바꾸기", 17, new Color(1, 1, 1, 0.7f));
            }

            // ---- NPC 머리 위 ! / ?
            if (cam != null && pl != null && !busy)
                foreach (var n in Npc.All)
                {
                    char mk = NpcMark(n.id); if (mk == ' ') continue;
                    if ((n.transform.position - pl.transform.position).sqrMagnitude > 60f * 60f) continue;
                    Vector3 sp = cam.WorldToScreenPoint(n.transform.position + Vector3.up * (2.6f + 0.12f * Mathf.Sin(Time.time * 3f)));
                    if (sp.z <= 0) continue;
                    var r = new Rect(sp.x - 30 * s, H - sp.y - 30 * s, 60 * s, 60 * s);
                    GameUI.Txt(r, mk.ToString(), 46, mk == '!' ? Gold : Sky, TextAnchor.MiddleCenter, true);
                }

            // ---- 화면 목표 마커 (추적 퀘스트)
            Vector3 tgt;
            bool hasT = TryTarget(out tgt);
            if (hasT && cam != null && !InDialog && !busy)
            {
                Vector3 wp = tgt + Vector3.up * 2.5f;
                Vector3 sp = cam.WorldToScreenPoint(wp);
                bool behind = sp.z < 0f;
                Vector2 c = new Vector2(sp.x, H - sp.y);
                if (behind) c = new Vector2(W - c.x, H - c.y);
                float m = 60f * s;
                bool off = behind || c.x < m || c.x > W - m || c.y < m || c.y > H - m;
                if (off)
                {
                    Vector2 ctr = new Vector2(W / 2, H / 2), d = (c - ctr);
                    if (behind) d = -d * 1f + new Vector2(0, 1f);
                    if (d.sqrMagnitude < 1f) d = Vector2.down;
                    float k = Mathf.Min((W / 2 - m) / Mathf.Max(1f, Mathf.Abs(d.x)), (H / 2 - m) / Mathf.Max(1f, Mathf.Abs(d.y)));
                    c = ctr + d * k;
                }
                float dist = pl != null ? Vector3.Distance(new Vector3(tgt.x, 0, tgt.z), new Vector3(pl.transform.position.x, 0, pl.transform.position.z)) : 0f;
                float sz = 24f * s;
                GameUI.Panel(new Rect(c.x - sz / 2 - 3 * s, c.y - sz / 2 - 3 * s, sz + 6 * s, sz + 6 * s), new Color(0.2f, 0.12f, 0.02f, 0.85f), sz / 2 + 3 * s);
                GameUI.Panel(new Rect(c.x - sz / 2, c.y - sz / 2, sz, sz), Gold, sz / 2);
                GameUI.Txt(new Rect(c.x - 80 * s, c.y + sz * 0.7f, 160 * s, 26 * s), Mathf.RoundToInt(dist) + "m", 18, Color.white, TextAnchor.MiddleCenter, true);
            }

            // ---- NPC 대화 안내
            if (!InDialog && cam != null && !busy)
            {
                var n = NearNpc();
                if (n != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(n.transform.position + Vector3.up * 2.2f);
                    if (sp.z > 0)
                    {
                        var r = new Rect(sp.x - 150 * s, H - sp.y + 10 * s, 300 * s, 44 * s);
                        GameUI.Panel(r, new Color(0.08f, 0.07f, 0.16f, 0.82f), 22 * s);
                        GameUI.Frame(r, new Color(1f, 0.82f, 0.4f, 0.6f), 2 * s, 22 * s);
                        GameUI.Txt(r, "[F] 대화 · " + n.displayName, 20, Color.white, TextAnchor.MiddleCenter, true);
                    }
                }
            }

            // ---- 알림
            if (Time.time < stepToastUntil)
            {
                float a = Mathf.Clamp01((stepToastUntil - Time.time) / 0.6f) * Mathf.Clamp01((3.5f - (stepToastUntil - Time.time)) / 0.3f);
                var r = new Rect(W / 2 - 400 * s, H * 0.27f, 800 * s, 58 * s);
                GameUI.Panel(r, new Color(0.1f, 0.06f, 0.02f, 0.72f * a), 29 * s);
                GameUI.Frame(r, new Color(1f, 0.82f, 0.4f, 0.7f * a), 2 * s, 29 * s);
                GameUI.Txt(r, stepToast, 25, new Color(1f, 0.86f, 0.45f, a), TextAnchor.MiddleCenter, true);
            }

            // ---- 대화창
            if (InDialog)
            {
                string line = dlgLines[dlgIdx];
                string nm = DialogName(line), tx = DialogText(line);
                int shown = Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - dlgStart) * 38f), 0, tx.Length);
                float bw = Mathf.Min(1200f * s, W - 80 * s), bh = 190f * s;
                var r = new Rect(W / 2 - bw / 2, H - bh - 40 * s, bw, bh);
                GameUI.Panel(new Rect(r.x, r.y + 6 * s, r.width, r.height), new Color(0, 0, 0, 0.4f), 28 * s);
                GameUI.Panel(r, new Color(0.07f, 0.06f, 0.14f, 0.95f), 28 * s);
                GameUI.Frame(r, new Color(1f, 0.82f, 0.4f, 0.85f), 3 * s, 28 * s);
                if (!string.IsNullOrEmpty(nm))
                {
                    var nr = new Rect(r.x + 28 * s, r.y - 28 * s, 240 * s, 52 * s);
                    GameUI.Panel(nr, new Color(0.55f, 0.3f, 0.6f, 1f), 26 * s);
                    GameUI.Frame(nr, new Color(1f, 0.9f, 0.7f, 0.9f), 2 * s, 26 * s);
                    GameUI.Txt(nr, nm, 26, Color.white, TextAnchor.MiddleCenter, true);
                }
                GameUI.Txt(new Rect(r.x + 44 * s, r.y + 44 * s, r.width - 88 * s, r.height - 64 * s), tx.Substring(0, shown), 27, Color.white, TextAnchor.UpperLeft);
                if (shown >= tx.Length && Mathf.Sin(Time.unscaledTime * 6f) > -0.3f)
                    GameUI.Txt(new Rect(r.xMax - 220 * s, r.yMax - 44 * s, 200 * s, 30 * s), "▼ F / 클릭", 17, new Color(1f, 0.85f, 0.5f, 1f), TextAnchor.MiddleRight);
            }
        }
    }
}
