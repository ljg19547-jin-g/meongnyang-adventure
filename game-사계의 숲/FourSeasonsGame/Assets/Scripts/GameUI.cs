using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FourSeasons
{
    /// <summary>
    /// 게임 화면 UI(IMGUI): HUD(체력·코인·스킬 바·미니맵), 분수 포탈 창, 강화소(스킬·능력치·회복약), 코인 팝업, 화면 전환 페이드.
    /// 둥근 모서리 패널과 계절 색 포인트로 통일감을 준다.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        public enum Win { None, Portal, Shop }
        public Win win { get; private set; }
        bool portalIsHub;

        // ------------------------------------------------------------ 공통 도구
        public static float S = 1f;
        static Texture2D white;
        static Font font;
        static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();

        static readonly Color Ink = new Color(0.07f, 0.06f, 0.14f, 1f);
        static readonly Color Panel1 = new Color(0.09f, 0.08f, 0.18f, 0.88f);
        static readonly Color Panel2 = new Color(0.16f, 0.14f, 0.28f, 0.92f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.35f, 1f);
        static readonly Color Cream = new Color(1f, 0.96f, 0.88f, 1f);
        static readonly Color Dim = new Color(1f, 1f, 1f, 0.55f);
        static readonly Color Good = new Color(0.55f, 1f, 0.65f, 1f);
        static readonly Color Bad = new Color(1f, 0.5f, 0.5f, 1f);

        static void EnsureBase()
        {
            if (white != null) return;
            white = Texture2D.whiteTexture;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "NanumGothic", "Apple SD Gothic Neo", "Arial" }, 32);
        }

        static GUIStyle St(int size, bool bold, TextAnchor a)
        {
            int key = size * 100 + (bold ? 50 : 0) + (int)a;
            if (!styles.TryGetValue(key, out var s))
            {
                s = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, alignment = a, wordWrap = true, richText = false };
                styles[key] = s;
            }
            return s;
        }

        public static float F(float v) { return v * S; }

        public static void Panel(Rect r, Color c, float rad)
        {
            EnsureBase();
            GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true, 0f, c, Vector4.zero, new Vector4(rad, rad, rad, rad));
        }

        public static void Frame(Rect r, Color c, float w, float rad)
        {
            EnsureBase();
            GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true, 0f, c, new Vector4(w, w, w, w), new Vector4(rad, rad, rad, rad));
        }

        /// <summary>그림자가 있는 글자. size는 1080p 기준 픽셀.</summary>
        public static void Txt(Rect r, string s, float size, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false)
        {
            EnsureBase();
            var st = St(Mathf.Max(8, Mathf.RoundToInt(size * S)), bold, a);
            var old = st.normal.textColor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.6f * c.a);
            GUI.Label(new Rect(r.x + 1.5f * S, r.y + 1.5f * S, r.width, r.height), s, st);
            st.normal.textColor = c;
            GUI.Label(r, s, st);
            st.normal.textColor = old;
        }

        public static void Bar(Rect r, float frac, Color fill, Color back)
        {
            float rad = r.height * 0.5f;
            Panel(r, back, rad);
            frac = Mathf.Clamp01(frac);
            if (frac > 0.002f) Panel(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * frac), r.height), fill, rad);
        }

        bool Btn(Rect r, string label, bool enabled, Color accent, float size = 24f)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Color bg = enabled ? Color.Lerp(accent * 0.55f, accent, hover ? 0.9f : 0.35f) : new Color(0.25f, 0.25f, 0.3f, 0.9f);
            bg.a = 1f;
            Panel(new Rect(r.x, r.y + 3 * S, r.width, r.height), new Color(0, 0, 0, 0.35f), 10 * S);
            Panel(r, bg, 10 * S);
            Frame(r, new Color(1f, 1f, 1f, enabled ? (hover ? 0.7f : 0.25f) : 0.1f), 2 * S, 10 * S);
            Txt(r, label, size, enabled ? Color.white : new Color(1, 1, 1, 0.45f), TextAnchor.MiddleCenter, true);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // ------------------------------------------------------------ 코인 팝업
        struct Pop { public Vector3 pos; public int n; public float t0; }
        static readonly List<Pop> pops = new List<Pop>();
        public static void CoinPopup(Vector3 world, int n) { pops.Add(new Pop { pos = world, n = n, t0 = Time.time }); if (pops.Count > 40) pops.RemoveAt(0); }

        // ------------------------------------------------------------ 상태
        float fadeA;            // 화면 전환 페이드
        float coinPulse;
        float shown;            // 표시용 코인(숫자가 올라가는 연출)
        string travelNote; float travelNoteUntil;
        Portal nearPortal;
        readonly Dictionary<int, Texture2D> maps = new Dictionary<int, Texture2D>();
        int shopTab;
        string shopMsg; float shopMsgUntil;

        void Awake() { Instance = this; }

        void Start()
        {
            EnsureBase();
            var pr = PlayerProgress.Instance;
            if (pr != null) { shown = pr.coins; pr.OnCoins += n => coinPulse = 0.5f; }
        }

        public bool Busy { get { return win != Win.None || fadeA > 0.01f; } }

        // ------------------------------------------------------------ 창 열기/닫기
        public void OpenPortal(bool hub) { if (win != Win.None) return; portalIsHub = hub; Open(Win.Portal); }
        public void OpenShop() { if (win != Win.None) return; shopTab = 0; Open(Win.Shop); }

        /// <summary>포탈 사용: 광장의 계절 문은 그 계절로, 마을의 귀환 포탈은 광장으로 바로 이동한다.</summary>
        public void UsePortal(Portal po)
        {
            if (po == null || win != Win.None) return;
            if (!po.hub) { Travel(WorldMap.Plaza); return; }
            if (po.Open) { Travel(po.season); return; }
            int s = po.season;
            if (GameFlow.Instance != null)
                GameFlow.Instance.Toast(WorldMap.SeasonNames[s] + "의 문은 아직 잠겨 있어요 · " + WorldMap.SeasonNames[Mathf.Max(0, s - 1)] + "의 수호자를 물리치면 열려요", 2.6f);
        }

        void Open(Win w)
        {
            win = w;
            var gf = GameFlow.Instance;
            if (gf != null) { if (gf.tpc != null) gf.tpc.controlEnabled = false; if (gf.player != null) gf.player.controlEnabled = false; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        public void Close()
        {
            if (win == Win.None) return;
            win = Win.None;
            var gf = GameFlow.Instance;
            var st = PlayerStats.Instance;
            if (gf != null && gf.IsPlaying && !(st != null && st.Dead))
            {
                if (gf.tpc != null) gf.tpc.controlEnabled = true;
                if (gf.player != null) gf.player.controlEnabled = true;
            }
        }

        // ------------------------------------------------------------ 이동(페이드)
        /// <summary>맵 m(0~3 계절, 4 광장)으로 이동. 화면이 어두워진 사이에 옮긴다.</summary>
        public void Travel(int m) { if (fadeA > 0.01f) return; StartCoroutine(TravelRoutine(m)); }

        IEnumerator TravelRoutine(int m)
        {
            Close();
            var gf = GameFlow.Instance; var p = ThirdPersonController.Instance;
            if (p == null) yield break;
            p.controlEnabled = false; if (gf != null && gf.tpc != null) gf.tpc.controlEnabled = false;
            Fx.Ring(p.transform.position, 3f, m < 4 ? Fx.SeasonColors[m] : Gold, 0.5f);
            for (float t = 0; t < 0.45f; t += Time.unscaledDeltaTime) { fadeA = t / 0.45f; yield return null; }
            fadeA = 1f;
            int from = WorldMap.MapIndex(p.transform.position);
            Vector3 dest = m >= WorldMap.Plaza ? (from < WorldMap.Plaza ? WorldMap.HubArrival(from) : WorldMap.PlazaSpawn) : WorldMap.ArrivalPos(m);
            p.Teleport(dest);
            float yaw = m >= WorldMap.Plaza ? Mathf.Atan2(-dest.x, -dest.z) * Mathf.Rad2Deg : 90f;
            if (p.model != null) p.model.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (gf != null && gf.tpc != null) gf.tpc.SnapBehind(p.transform, yaw);
            if (m < 4 && ZoneDirector.Instance != null) ZoneDirector.Instance.SpawnZone(m);
            Enemy.ResetAll();
            travelNote = WorldMap.MapTitles[m]; travelNoteUntil = Time.unscaledTime + 3.2f;
            yield return new WaitForSecondsRealtime(0.25f);
            for (float t = 0; t < 0.6f; t += Time.unscaledDeltaTime) { fadeA = 1f - t / 0.6f; yield return null; }
            fadeA = 0f;
            var st = PlayerStats.Instance;
            if (gf != null && gf.IsPlaying && !(st != null && st.Dead))
            {
                p.controlEnabled = true; if (gf.tpc != null) gf.tpc.controlEnabled = true;
            }
            Fx.Burst(p.transform.position + Vector3.up, m < 4 ? Fx.SeasonColors[m] : Gold, 30, 4f, 0.25f, -0.05f);
        }

        // ------------------------------------------------------------ 입력
        void Update()
        {
            var gf = GameFlow.Instance; var p = ThirdPersonController.Instance;
            if (gf == null || !gf.IsPlaying || p == null) { nearPortal = null; return; }
            shown = Mathf.MoveTowards(shown, PlayerProgress.Instance != null ? PlayerProgress.Instance.coins : 0, Mathf.Max(30f * Time.unscaledDeltaTime, Mathf.Abs(shown - (PlayerProgress.Instance != null ? PlayerProgress.Instance.coins : 0)) * 6f * Time.unscaledDeltaTime));
            coinPulse -= Time.unscaledDeltaTime;

            var k = Keyboard.current; var g = Gamepad.current;
            if (win != Win.None)
            {
                if (k != null && (k.escapeKey.wasPressedThisFrame || (win == Win.Shop && k.kKey.wasPressedThisFrame) || (win == Win.Portal && k.fKey.wasPressedThisFrame)))
                    Close();
                else if (g != null && g.buttonEast.wasPressedThisFrame) Close();
                return;
            }
            if (QuestManager.Instance != null && QuestManager.Instance.InDialog) { nearPortal = null; return; }
            if (!p.controlEnabled) { nearPortal = null; return; }

            nearPortal = null; float bd = float.MaxValue;
            foreach (var po in Portal.All)
            {
                float d = Flat(po.transform.position - p.transform.position);
                if (d < po.radius && d < bd) { bd = d; nearPortal = po; }
            }
            bool interact = (k != null && k.fKey.wasPressedThisFrame) || (g != null && g.buttonNorth.wasPressedThisFrame);
            if (interact && nearPortal != null && !AnyNpcNear()) UsePortal(nearPortal);
            if ((k != null && k.kKey.wasPressedThisFrame) || (g != null && g.selectButton.wasPressedThisFrame)) OpenShop();
            if (k != null && k.rKey.wasPressedThisFrame)
            {
                var pr = PlayerProgress.Instance;
                if (pr != null && !pr.UsePotion())
                    gf.Toast(pr.potions <= 0 ? "회복약이 없어요. [K] 강화소에서 살 수 있어요" : "체력이 가득해요", 1.8f);
            }
        }

        static bool AnyNpcNear() { foreach (var n in Npc.All) if (n.PlayerNear) return true; return false; }
        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        // ------------------------------------------------------------ 미니맵
        public const float MapHalfX = 190f, MapHalfZ = 142f, PlazaHalfX = 68f, PlazaHalfZ = 51f;
        public static void MapHalf(int m, out float hx, out float hz)
        {
            if (m >= WorldMap.Plaza) { hx = PlazaHalfX; hz = PlazaHalfZ; } else { hx = MapHalfX; hz = MapHalfZ; }
        }

        Texture2D MapTex(int m)
        {
            if (maps.TryGetValue(m, out var t)) return t;
            MapHalf(m, out float hx, out float hz);
            float ppm = m >= WorldMap.Plaza ? 1.2f : 0.5f;     // 픽셀/미터
            int w = Mathf.RoundToInt(hx * 2f * ppm), h = Mathf.RoundToInt(hz * 2f * ppm);
            t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            Color land = m >= WorldMap.Plaza ? new Color(0.46f, 0.5f, 0.62f, 1f) : Color.Lerp(Fx.SeasonColors[m], new Color(0.2f, 0.2f, 0.28f), 0.62f);
            Color rim = Color.Lerp(land, Color.black, 0.5f);
            Color road = new Color(0.86f, 0.78f, 0.6f, 1f);
            Vector2[] rd = m < 4 ? WorldMap.Road(m) : null;
            Vector3 o = WorldMap.Origin(m);
            Vector2 o2 = new Vector2(o.x, o.z);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float wx = (x + 0.5f) / ppm - hx, wz = (y + 0.5f) / ppm - hz;
                    float ang = Mathf.Atan2(wz, wx);
                    float r = Mathf.Sqrt(wx * wx + wz * wz), lim = WorldMap.Radius(m, ang);
                    Color c = new Color(0, 0, 0, 0);
                    if (r < lim)
                    {
                        c = land;
                        float e = lim - r;
                        if (e < 3f / ppm * 0.8f) c = rim;
                        else if (rd != null)
                        {
                            var wp = new Vector2(o2.x + wx, o2.y + wz);
                            if (WorldMap.DistToPolyline(wp, rd) < 3.4f) c = road;
                            else
                            {
                                if ((wp - new Vector2(WorldMap.VillageCenter(m).x, WorldMap.VillageCenter(m).z)).magnitude < WorldMap.VillageR) c = Color.Lerp(land, new Color(0.75f, 0.85f, 1f), 0.45f);
                                for (int tt = 0; tt < 3; tt++)
                                {
                                    var fc = WorldMap.FieldCenter(m, tt);
                                    if ((wp - new Vector2(fc.x, fc.z)).magnitude < 17f) c = Color.Lerp(land, new Color(0.9f, 0.3f + 0.15f * tt, 0.25f), 0.25f + 0.13f * tt);
                                }
                                var cp = WorldMap.CourtPos(m);
                                if ((wp - new Vector2(cp.x, cp.z)).magnitude < 14f) c = Color.Lerp(land, Gold, 0.5f);
                            }
                        }
                        else if (r < 9f) c = Color.Lerp(land, new Color(0.6f, 0.9f, 1f), 0.6f);
                    }
                    px[y * w + x] = c;
                }
            t.SetPixels(px); t.Apply();
            maps[m] = t;
            return t;
        }

        public struct MapMark { public Vector3 pos; public Color col; public float size; public bool ring; }
        public static readonly List<MapMark> Marks = new List<MapMark>();

        void DrawMinimap(float W)
        {
            var p = ThirdPersonController.Instance; if (p == null) return;
            int m = WorldMap.MapIndex(p.transform.position);
            MapHalf(m, out float hx, out float hz);
            float mw = (m >= WorldMap.Plaza ? 250f : 320f) * S, mh = mw * hz / hx;
            var mr = new Rect(W - mw - 34 * S, 30 * S, mw, mh);
            var frame = new Rect(mr.x - 8 * S, mr.y - 8 * S, mr.width + 16 * S, mr.height + 16 * S);
            Panel(new Rect(frame.x, frame.y + 4 * S, frame.width, frame.height), new Color(0, 0, 0, 0.35f), 18 * S);
            Panel(frame, Panel1, 18 * S);
            Frame(frame, new Color(1f, 0.82f, 0.4f, 0.5f), 2 * S, 18 * S);
            var tex = MapTex(m);
            GUI.DrawTexture(mr, tex, ScaleMode.StretchToFill, true);
            Vector3 org = WorldMap.Origin(m);
            Vector2 Pt(Vector3 w) { return new Vector2(mr.x + (w.x - org.x + hx) / (2 * hx) * mr.width, mr.y + (1f - (w.z - org.z + hz) / (2 * hz)) * mr.height); }
            bool InMap(Vector3 w) { return WorldMap.MapIndex(w) == m; }

            foreach (var po in Portal.All)
                if (InMap(po.transform.position)) { var q = Pt(po.transform.position); Color pc = po.Open ? po.color : new Color(0.45f, 0.45f, 0.5f, 1f); pc.a = 1f; Panel(new Rect(q.x - 6 * S, q.y - 6 * S, 12 * S, 12 * S), pc, 6 * S); Frame(new Rect(q.x - 6 * S, q.y - 6 * S, 12 * S, 12 * S), Color.white, 1.5f * S, 6 * S); }
            foreach (var mk in Marks)
            {
                if (!InMap(mk.pos)) continue;
                var q = Pt(mk.pos); float sz = mk.size * S;
                var rr = new Rect(q.x - sz, q.y - sz, sz * 2, sz * 2);
                Panel(rr, mk.col, sz);
                if (mk.ring) Frame(new Rect(rr.x - 3 * S, rr.y - 3 * S, rr.width + 6 * S, rr.height + 6 * S), new Color(mk.col.r, mk.col.g, mk.col.b, 0.6f), 2 * S, sz + 3 * S);
            }
            var pt = Pt(p.transform.position);
            Panel(new Rect(pt.x - 8 * S, pt.y - 8 * S, 16 * S, 16 * S), new Color(0.05f, 0.05f, 0.15f, 1f), 8 * S);
            Panel(new Rect(pt.x - 5.5f * S, pt.y - 5.5f * S, 11 * S, 11 * S), Color.white, 6 * S);
            if (p.model != null)
            {
                Vector3 f = p.model.forward; Vector2 d = new Vector2(f.x, -f.z).normalized * 13f * S;
                Panel(new Rect(pt.x + d.x - 3 * S, pt.y + d.y - 3 * S, 6 * S, 6 * S), Gold, 3 * S);
            }
            Txt(new Rect(frame.x, frame.yMax + 2 * S, frame.width, 26 * S), WorldMap.MapTitles[m], 20, Cream, TextAnchor.MiddleCenter, true);
            mapBottom = frame.yMax + 30 * S;
        }
        /// <summary>미니맵 아래 y좌표(퀘스트 목록이 이어서 그린다).</summary>
        public float mapBottom = 300f;

        // ------------------------------------------------------------ OnGUI
        void OnGUI()
        {
            var gf = GameFlow.Instance;
            S = Screen.height / 1080f;
            EnsureBase();
            GUI.depth = -8;
            float W = Screen.width, H = Screen.height;
            bool playing = gf != null && (gf.IsPlaying);
            bool dlg = QuestManager.Instance != null && QuestManager.Instance.InDialog;

            if (playing)
            {
                DrawMinimap(W);
                DrawStatus(W, H);
                if (!dlg) DrawSkillBar(W, H);
                DrawLocation(W, H);
                DrawPortalPrompt(W, H);
                DrawPops();
            }
            if (win == Win.Portal && playing) DrawPortalWindow(W, H);
            else if (win == Win.Shop && playing) DrawShopWindow(W, H);

            if (Time.unscaledTime < travelNoteUntil)
            {
                float a = Mathf.Clamp01((travelNoteUntil - Time.unscaledTime) / 0.8f) * Mathf.Clamp01((3.2f - (travelNoteUntil - Time.unscaledTime)) / 0.5f);
                var r = new Rect(W / 2 - 380 * S, H * 0.36f, 760 * S, 120 * S);
                Panel(r, new Color(0.05f, 0.04f, 0.12f, 0.55f * a), 24 * S);
                Txt(new Rect(r.x, r.y + 8 * S, r.width, 70 * S), travelNote, 56, new Color(1f, 0.93f, 0.7f, a), TextAnchor.MiddleCenter, true);
                Txt(new Rect(r.x, r.y + 76 * S, r.width, 36 * S), "· · ·", 24, new Color(1, 1, 1, a * 0.8f), TextAnchor.MiddleCenter);
            }

            if (fadeA > 0.002f)
            {
                GUI.color = new Color(0.03f, 0.02f, 0.08f, fadeA);
                GUI.DrawTexture(new Rect(0, 0, W, H), white);
                GUI.color = Color.white;
            }
        }

        // ---- 왼쪽 위: 캐릭터 · 체력 · 코인
        void DrawStatus(float W, float H)
        {
            var st = PlayerStats.Instance; var pr = PlayerProgress.Instance;
            if (st == null) return;
            var gf = GameFlow.Instance;
            var panel = new Rect(30 * S, 26 * S, 470 * S, 150 * S);
            Panel(new Rect(panel.x, panel.y + 4 * S, panel.width, panel.height), new Color(0, 0, 0, 0.35f), 22 * S);
            Panel(panel, Panel1, 22 * S);
            Frame(panel, new Color(1f, 0.82f, 0.4f, 0.45f), 2 * S, 22 * S);

            // 레벨 배지
            int power = pr != null ? 1 + pr.atkLv + pr.hpLv + SumSkill(pr) : 1;
            var badge = new Rect(panel.x + 16 * S, panel.y + 16 * S, 84 * S, 84 * S);
            Panel(badge, Gold * 0.85f, 42 * S);
            Frame(badge, Color.white, 3 * S, 42 * S);
            Txt(new Rect(badge.x, badge.y + 8 * S, badge.width, 24 * S), "LV", 18, new Color(0.3f, 0.18f, 0.02f, 1f), TextAnchor.MiddleCenter, true);
            Txt(new Rect(badge.x, badge.y + 26 * S, badge.width, 54 * S), power.ToString(), 44, new Color(0.25f, 0.13f, 0.0f, 1f), TextAnchor.MiddleCenter, true);

            float bx = badge.xMax + 18 * S, bw = panel.xMax - bx - 20 * S;
            Txt(new Rect(bx, panel.y + 12 * S, bw, 28 * S), gf != null && gf.player != null && gf.player.charAnim != null ? CharTitle(gf) : "기사", 22, Cream, TextAnchor.MiddleLeft, true);
            var hb = new Rect(bx, panel.y + 46 * S, bw, 26 * S);
            float hf = st.hp / st.maxHp;
            Bar(hb, hf, Color.Lerp(new Color(0.95f, 0.25f, 0.35f), new Color(0.45f, 0.95f, 0.5f), hf * hf), new Color(0, 0, 0, 0.6f));
            Txt(hb, Mathf.CeilToInt(st.hp) + " / " + Mathf.CeilToInt(st.maxHp), 18, Color.white, TextAnchor.MiddleCenter, true);

            // 코인
            float pulse = coinPulse > 0f ? 1f + 0.18f * Mathf.Sin(coinPulse / 0.5f * Mathf.PI) : 1f;
            var cr = new Rect(bx, panel.y + 84 * S, 36 * S * pulse, 36 * S * pulse);
            Panel(cr, new Color(1f, 0.78f, 0.15f), 18 * S); Frame(cr, new Color(1f, 0.95f, 0.6f), 2.5f * S, 18 * S);
            Txt(cr, "●", 14, new Color(0.85f, 0.55f, 0.05f), TextAnchor.MiddleCenter, true);
            Txt(new Rect(bx + 46 * S, panel.y + 82 * S, 170 * S, 40 * S), Mathf.RoundToInt(shown).ToString("N0"), 30, Gold, TextAnchor.MiddleLeft, true);
            if (pr != null)
                Txt(new Rect(bx + 190 * S, panel.y + 86 * S, bw - 180 * S, 32 * S), "회복약 " + pr.potions + "  [R]", 20, pr.potions > 0 ? Good : Dim, TextAnchor.MiddleRight, true);

            Txt(new Rect(panel.x + 8 * S, panel.yMax + 6 * S, 700 * S, 26 * S), "[K] 강화소 · [F] 대화/포탈 · [Tab] 퀘스트 · Esc 마우스 해제", 17, new Color(1, 1, 1, 0.65f));
            Txt(new Rect(panel.x + 8 * S, panel.yMax + 30 * S, 500 * S, 26 * S), "계절 조각 " + (gf != null ? gf.Shards : 0) + " / 4", 20, Cream, TextAnchor.MiddleLeft, true);
        }

        static int SumSkill(PlayerProgress p) { int n = 0; for (int i = 0; i < 4; i++) n += p.skillLv[i] - 1; return n; }
        static string CharTitle(GameFlow gf) { return gf.SelectedTitle; }

        // ---- 위쪽 가운데: 장소
        void DrawLocation(float W, float H)
        {
            var p = ThirdPersonController.Instance; if (p == null) return;
            int m = WorldMap.MapIndex(p.transform.position);
            var r = new Rect(W / 2 - 230 * S, 24 * S, 460 * S, 64 * S);
            Color c = m < 4 ? Fx.SeasonColors[m] : Gold;
            Panel(r, new Color(0.08f, 0.07f, 0.16f, 0.8f), 32 * S);
            Frame(r, new Color(c.r, c.g, c.b, 0.85f), 3 * S, 32 * S);
            Panel(new Rect(r.x + 14 * S, r.y + 18 * S, 28 * S, 28 * S), c, 14 * S);
            string sub = m < 4 ? WorldMap.SeasonNames[m] + "의 정원 · 몬스터 Lv." + (m * 3 + 1) + "~" + (m * 3 + 3) : "계절로 가는 문";
            Txt(new Rect(r.x + 54 * S, r.y + 4 * S, r.width - 60 * S, 34 * S), WorldMap.MapTitles[m], 28, Cream, TextAnchor.MiddleLeft, true);
            Txt(new Rect(r.x + 54 * S, r.y + 34 * S, r.width - 60 * S, 26 * S), sub, 17, new Color(1, 1, 1, 0.75f), TextAnchor.MiddleLeft);
        }

        // ---- 아래 가운데: 스킬 바
        void DrawSkillBar(float W, float H)
        {
            var pc = PlayerCombat.Instance; var pr = PlayerProgress.Instance; if (pc == null) return;
            float size = 92 * S, gap = 16 * S;
            float tot = 5 * size + 4 * gap;
            float x0 = W / 2f - tot / 2f, y = H - 150 * S;
            var bg = new Rect(x0 - 26 * S, y - 24 * S, tot + 52 * S, size + 62 * S);
            Panel(new Rect(bg.x, bg.y + 4 * S, bg.width, bg.height), new Color(0, 0, 0, 0.3f), 26 * S);
            Panel(bg, Panel1, 26 * S);
            Frame(bg, new Color(1f, 0.82f, 0.4f, 0.35f), 2 * S, 26 * S);
            for (int i = 0; i < 5; i++)
            {
                var r = new Rect(x0 + i * (size + gap), y, size, size);
                if (i < 4)
                {
                    Color c = Fx.SeasonColors[i];
                    bool un = pc.unlocked[i];
                    Panel(r, un ? Color.Lerp(Ink, c, 0.55f) : new Color(0.17f, 0.17f, 0.21f, 1f), 18 * S);
                    Frame(r, un ? new Color(c.r, c.g, c.b, 0.95f) : new Color(1, 1, 1, 0.12f), 3 * S, 18 * S);
                    if (un && pc.CdLeft[i] > 0f)
                    {
                        float cd = pc.cooldown[i] * (pr != null ? pr.SkillCdMul(i) : 1f);
                        float f = Mathf.Clamp01(pc.CdLeft[i] / Mathf.Max(0.1f, cd));
                        Panel(new Rect(r.x + 3 * S, r.y + 3 * S, r.width - 6 * S, (r.height - 6 * S) * f), new Color(0, 0, 0, 0.62f), 14 * S);
                        Txt(r, pc.CdLeft[i].ToString("0.0"), 26, Color.white, TextAnchor.MiddleCenter, true);
                    }
                    else
                    {
                        Txt(new Rect(r.x, r.y + 28 * S, r.width, 40 * S), un ? PlayerCombat.SkillNames[i] : "잠김", un ? 22 : 20, un ? Color.white : Dim, TextAnchor.MiddleCenter, true);
                    }
                    // 키 번호 배지
                    var kb = new Rect(r.x + 5 * S, r.y + 5 * S, 26 * S, 26 * S);
                    Panel(kb, new Color(0, 0, 0, 0.6f), 8 * S);
                    Txt(kb, (i + 1).ToString(), 18, Cream, TextAnchor.MiddleCenter, true);
                    // 스킬 레벨 점
                    if (pr != null && un)
                        for (int l = 0; l < PlayerProgress.MaxSkill; l++)
                        {
                            float dx = r.x + r.width / 2f - (PlayerProgress.MaxSkill * 11f * S) / 2f + l * 11f * S;
                            Panel(new Rect(dx, r.yMax - 17 * S, 8 * S, 8 * S), l < pr.skillLv[i] ? Gold : new Color(1, 1, 1, 0.2f), 4 * S);
                        }
                }
                else
                {
                    bool has = pr != null && pr.potions > 0;
                    Panel(r, has ? new Color(0.17f, 0.32f, 0.22f, 1f) : new Color(0.17f, 0.17f, 0.21f, 1f), 18 * S);
                    Frame(r, has ? new Color(0.5f, 1f, 0.6f, 0.9f) : new Color(1, 1, 1, 0.12f), 3 * S, 18 * S);
                    Txt(new Rect(r.x, r.y + 20 * S, r.width, 36 * S), "회복약", 20, has ? Good : Dim, TextAnchor.MiddleCenter, true);
                    Txt(new Rect(r.x, r.y + 48 * S, r.width, 36 * S), "× " + (pr != null ? pr.potions : 0), 26, Color.white, TextAnchor.MiddleCenter, true);
                    var kb = new Rect(r.x + 5 * S, r.y + 5 * S, 26 * S, 26 * S);
                    Panel(kb, new Color(0, 0, 0, 0.6f), 8 * S);
                    Txt(kb, "R", 18, Cream, TextAnchor.MiddleCenter, true);
                }
            }
            Txt(new Rect(bg.x, bg.yMax - 40 * S, bg.width, 28 * S), "클릭 / J 공격   ·   Shift 달리기   ·   Space 점프", 17, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleCenter);
        }

        // ---- 코인 팝업
        void DrawPops()
        {
            var cam = Camera.main; if (cam == null) return;
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var po = pops[i]; float age = Time.time - po.t0;
                if (age > 1.3f) { pops.RemoveAt(i); continue; }
                Vector3 sp = cam.WorldToScreenPoint(po.pos + Vector3.up * (age * 1.4f));
                if (sp.z < 0) continue;
                float a = 1f - Mathf.Clamp01((age - 0.7f) / 0.6f);
                float sc = 1f + 0.4f * Mathf.Clamp01(1f - age * 5f);
                var r = new Rect(sp.x - 70 * S, Screen.height - sp.y - 18 * S, 140 * S, 36 * S);
                Txt(r, "+" + po.n + " ●", 26 * sc, new Color(1f, 0.85f, 0.25f, a), TextAnchor.MiddleCenter, true);
            }
        }

        // ---- 포탈 안내
        void DrawPortalPrompt(float W, float H)
        {
            if (win != Win.None || nearPortal == null || AnyNpcNear()) return;
            var r = new Rect(W / 2 - 220 * S, H * 0.60f, 440 * S, 54 * S);
            Panel(r, new Color(0.1f, 0.07f, 0.22f, 0.85f), 27 * S);
            var po = nearPortal;
            Color c = po.color;
            Frame(r, new Color(c.r, c.g, c.b, 0.95f), 2.5f * S, 27 * S);
            string label;
            if (!po.hub) label = "[F]  별빛 광장으로 돌아가기";
            else if (po.Open) label = "[F]  " + WorldMap.SeasonNames[po.season] + "의 문 · " + WorldMap.MapTitles[po.season] + "  (Lv." + (po.season * 3 + 1) + "~" + (po.season * 3 + 3) + ")";
            else label = WorldMap.SeasonNames[po.season] + "의 문 · 잠김";
            Txt(r, label, 26, po.Open ? Color.white : new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleCenter, true);
        }

        // ------------------------------------------------------------ 포탈 창
        void DrawDim(float W, float H)
        {
            GUI.color = new Color(0.02f, 0.02f, 0.06f, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, W, H), white);
            GUI.color = Color.white;
        }

        void DrawPortalWindow(float W, float H)
        {
            DrawDim(W, H);
            var qm = QuestManager.Instance;
            float ww = portalIsHub ? 1460 * S : 760 * S, wh = portalIsHub ? 640 * S : 400 * S;
            var r = new Rect(W / 2 - ww / 2, H / 2 - wh / 2, ww, wh);
            Panel(new Rect(r.x, r.y + 8 * S, r.width, r.height), new Color(0, 0, 0, 0.4f), 34 * S);
            Panel(r, new Color(0.08f, 0.07f, 0.17f, 0.97f), 34 * S);
            Frame(r, new Color(0.75f, 0.6f, 1f, 0.8f), 3 * S, 34 * S);
            Txt(new Rect(r.x, r.y + 18 * S, r.width, 56 * S), portalIsHub ? "별빛 분수 · 계절의 문" : "귀환 포탈", 40, Cream, TextAnchor.MiddleCenter, true);
            Txt(new Rect(r.x, r.y + 70 * S, r.width, 34 * S), portalIsHub ? "가고 싶은 계절을 골라 주세요. 계절마다 몬스터의 레벨이 점점 높아져요." : "별빛 광장으로 돌아갈까요?", 22, new Color(1, 1, 1, 0.75f), TextAnchor.MiddleCenter);

            if (portalIsHub)
            {
                float cw = 320 * S, ch = 420 * S, gap = 28 * S;
                float x0 = r.x + (r.width - (4 * cw + 3 * gap)) / 2f, y = r.y + 118 * S;
                for (int s = 0; s < 4; s++)
                {
                    bool open = QuestManager.IsOpen(s);
                    Color c = Fx.SeasonColors[s];
                    var cr = new Rect(x0 + s * (cw + gap), y, cw, ch);
                    Panel(cr, open ? Color.Lerp(Ink, c, 0.28f) : new Color(0.13f, 0.13f, 0.17f, 1f), 24 * S);
                    Frame(cr, open ? new Color(c.r, c.g, c.b, 0.95f) : new Color(1, 1, 1, 0.12f), 3 * S, 24 * S);
                    var orb = new Rect(cr.x + cr.width / 2 - 52 * S, cr.y + 24 * S, 104 * S, 104 * S);
                    Panel(orb, open ? c : new Color(0.3f, 0.3f, 0.36f, 1f), 52 * S);
                    Frame(orb, new Color(1, 1, 1, 0.8f), 3 * S, 52 * S);
                    Txt(orb, WorldMap.SeasonNames[s], 38, open ? new Color(0.15f, 0.08f, 0.14f) : Dim, TextAnchor.MiddleCenter, true);
                    Txt(new Rect(cr.x, cr.y + 140 * S, cr.width, 40 * S), WorldMap.MapTitles[s], 30, open ? Cream : Dim, TextAnchor.MiddleCenter, true);
                    Txt(new Rect(cr.x + 16 * S, cr.y + 186 * S, cr.width - 32 * S, 34 * S), "몬스터 Lv." + (s * 3 + 1) + " ~ " + (s * 3 + 3), 22, open ? Gold : Dim, TextAnchor.MiddleCenter, true);
                    Txt(new Rect(cr.x + 16 * S, cr.y + 222 * S, cr.width - 32 * S, 34 * S), "수호자 Lv." + (s * 3 + 4), 20, open ? new Color(1f, 0.7f, 0.6f) : Dim, TextAnchor.MiddleCenter);
                    string note;
                    if (!open) note = s == 0 ? "" : WorldMap.SeasonNames[s - 1] + "의 수호자를 물리치면 열려요";
                    else note = qm != null ? "퀘스트 " + qm.ChapterProgress(s) + " 완료" : "";
                    Txt(new Rect(cr.x + 18 * S, cr.y + 262 * S, cr.width - 36 * S, 66 * S), note, 20, open ? Good : Bad, TextAnchor.UpperCenter);
                    if (Btn(new Rect(cr.x + 40 * S, cr.yMax - 76 * S, cr.width - 80 * S, 56 * S), open ? "이동하기" : "잠김", open, open ? c : Color.gray, 26)) Travel(s);
                }
            }
            else
            {
                if (Btn(new Rect(r.x + 90 * S, r.yMax - 150 * S, r.width - 180 * S, 62 * S), "별빛 광장으로 돌아가기", true, new Color(0.65f, 0.5f, 1f), 28)) Travel(WorldMap.Plaza);
            }
            if (Btn(new Rect(r.xMax - 150 * S, r.yMax - 76 * S, 120 * S, 48 * S), "닫기", true, new Color(0.5f, 0.5f, 0.6f), 22)) Close();
            Txt(new Rect(r.x + 30 * S, r.yMax - 70 * S, 400 * S, 34 * S), "Esc / F 로 닫기", 18, new Color(1, 1, 1, 0.5f), TextAnchor.MiddleLeft);
        }

        // ------------------------------------------------------------ 강화소
        static readonly string[] SkillDesc = { "회복", "광역 피해", "돌진 피해", "광역 피해 + 둔화" };
        static readonly float[] SkillBase = { 40f, 30f, 24f, 14f };

        void DrawShopWindow(float W, float H)
        {
            var pr = PlayerProgress.Instance; var pc = PlayerCombat.Instance; var st = PlayerStats.Instance;
            if (pr == null || pc == null) { Close(); return; }
            DrawDim(W, H);
            float ww = 1500 * S, wh = 820 * S;
            var r = new Rect(W / 2 - ww / 2, H / 2 - wh / 2, ww, wh);
            Panel(new Rect(r.x, r.y + 8 * S, r.width, r.height), new Color(0, 0, 0, 0.4f), 34 * S);
            Panel(r, new Color(0.08f, 0.07f, 0.17f, 0.97f), 34 * S);
            Frame(r, new Color(1f, 0.82f, 0.4f, 0.8f), 3 * S, 34 * S);
            Txt(new Rect(r.x + 40 * S, r.y + 20 * S, 700 * S, 56 * S), "모험가의 강화소", 40, Cream, TextAnchor.MiddleLeft, true);
            Txt(new Rect(r.x + 40 * S, r.y + 70 * S, 900 * S, 32 * S), "모험에서 얻은 코인으로 강해져 보세요. 유료 결제는 없어요.", 20, new Color(1, 1, 1, 0.65f));

            // 코인
            var cb = new Rect(r.xMax - 360 * S, r.y + 26 * S, 320 * S, 56 * S);
            Panel(cb, new Color(0.18f, 0.14f, 0.05f, 1f), 28 * S); Frame(cb, Gold, 2.5f * S, 28 * S);
            var cc = new Rect(cb.x + 12 * S, cb.y + 10 * S, 36 * S, 36 * S);
            Panel(cc, new Color(1f, 0.78f, 0.15f), 18 * S); Frame(cc, new Color(1f, 0.95f, 0.6f), 2.5f * S, 18 * S);
            Txt(new Rect(cb.x + 56 * S, cb.y, cb.width - 70 * S, cb.height), pr.coins.ToString("N0"), 34, Gold, TextAnchor.MiddleRight, true);

            // ---- 왼쪽: 능력치
            float colY = r.y + 124 * S;
            float lw = 620 * S;
            var left = new Rect(r.x + 40 * S, colY, lw, 540 * S);
            Panel(left, Panel2, 24 * S);
            Txt(new Rect(left.x + 24 * S, left.y + 12 * S, 300 * S, 40 * S), "능력 강화", 28, Gold, TextAnchor.MiddleLeft, true);
            StatRow(new Rect(left.x + 20 * S, left.y + 66 * S, left.width - 40 * S, 150 * S), "공격력", new Color(1f, 0.55f, 0.4f), pr.atkLv, PlayerProgress.MaxStat,
                "공격·스킬 피해 +" + Mathf.RoundToInt((pr.AtkMul - 1f) * 100f) + "%  →  +" + Mathf.RoundToInt((pr.AtkMul + 0.13f - 1f) * 100f) + "%",
                pr.AtkCost, pr.CanBuyAtk, () => { if (pr.BuyAtk()) Done("공격력이 올랐어요!"); });
            StatRow(new Rect(left.x + 20 * S, left.y + 226 * S, left.width - 40 * S, 150 * S), "체력", new Color(0.5f, 0.95f, 0.6f), pr.hpLv, PlayerProgress.MaxStat,
                "최대 체력 " + Mathf.RoundToInt(pr.MaxHp) + "  →  " + Mathf.RoundToInt(pr.MaxHp + 24f),
                pr.HpCost, pr.CanBuyHp, () => { if (pr.BuyHp()) Done("체력이 올랐어요!"); });
            // 회복약
            var pr3 = new Rect(left.x + 20 * S, left.y + 386 * S, left.width - 40 * S, 130 * S);
            Panel(pr3, Ink, 18 * S);
            Txt(new Rect(pr3.x + 20 * S, pr3.y + 10 * S, 300 * S, 40 * S), "회복약", 26, Color.white, TextAnchor.MiddleLeft, true);
            Txt(new Rect(pr3.x + 20 * S, pr3.y + 50 * S, 360 * S, 60 * S), "최대 체력의 60% 회복 · [R] 사용\n보유 " + pr.potions + " / " + PlayerProgress.MaxPotions, 20, new Color(1, 1, 1, 0.75f), TextAnchor.UpperLeft);
            if (Btn(new Rect(pr3.xMax - 220 * S, pr3.y + 26 * S, 200 * S, 78 * S), "구매  " + PlayerProgress.PotionCost + " ●", pr.CanBuyPotion, new Color(0.35f, 0.75f, 0.5f), 24)) { if (pr.BuyPotion()) Done("회복약을 샀어요"); }

            // ---- 오른쪽: 스킬
            var right = new Rect(left.xMax + 28 * S, colY, r.xMax - 40 * S - (left.xMax + 28 * S), 540 * S);
            Panel(right, Panel2, 24 * S);
            Txt(new Rect(right.x + 24 * S, right.y + 12 * S, 400 * S, 40 * S), "스킬 강화", 28, Gold, TextAnchor.MiddleLeft, true);
            Txt(new Rect(right.xMax - 460 * S, right.y + 16 * S, 440 * S, 34 * S), "레벨이 오르면 위력 +30% · 재사용 -7%", 19, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleRight);
            for (int i = 0; i < 4; i++)
            {
                var rr = new Rect(right.x + 20 * S, right.y + 62 * S + i * 118 * S, right.width - 40 * S, 108 * S);
                Color c = Fx.SeasonColors[i];
                bool un = pc.unlocked[i];
                Panel(rr, un ? Color.Lerp(Ink, c, 0.22f) : new Color(0.12f, 0.12f, 0.16f, 1f), 18 * S);
                Frame(rr, un ? new Color(c.r, c.g, c.b, 0.8f) : new Color(1, 1, 1, 0.1f), 2.5f * S, 18 * S);
                var ic = new Rect(rr.x + 16 * S, rr.y + 16 * S, 76 * S, 76 * S);
                Panel(ic, un ? c : new Color(0.3f, 0.3f, 0.36f), 38 * S); Frame(ic, new Color(1, 1, 1, 0.7f), 2.5f * S, 38 * S);
                Txt(ic, un ? (i + 1).ToString() : "?", 36, new Color(0.15f, 0.08f, 0.14f), TextAnchor.MiddleCenter, true);
                Txt(new Rect(rr.x + 108 * S, rr.y + 8 * S, 260 * S, 38 * S), PlayerCombat.SkillNames[i], 26, un ? Color.white : Dim, TextAnchor.MiddleLeft, true);
                // 레벨 점
                for (int l = 0; l < PlayerProgress.MaxSkill; l++)
                    Panel(new Rect(rr.x + 250 * S + l * 22 * S, rr.y + 20 * S, 16 * S, 16 * S), un && l < pr.skillLv[i] ? Gold : new Color(1, 1, 1, 0.18f), 8 * S);
                if (!un)
                {
                    Txt(new Rect(rr.x + 108 * S, rr.y + 48 * S, rr.width - 130 * S, 50 * S), WorldMap.SeasonNames[i] + "의 수호자를 물리치면 열려요", 20, Bad, TextAnchor.UpperLeft);
                    continue;
                }
                float pw = pr.SkillPower(i), cdm = pr.SkillCdMul(i);
                bool max = pr.skillLv[i] >= PlayerProgress.MaxSkill;
                float pwN = max ? pw : 1f + 0.30f * pr.skillLv[i], cdN = max ? cdm : 1f - 0.07f * pr.skillLv[i];
                float atk = SkillBase[i] * (i == 0 ? 1f : pr.AtkMul);
                string t1 = SkillDesc[i] + " " + Mathf.RoundToInt(atk * pw) + (max ? "" : "  →  " + Mathf.RoundToInt(atk * pwN));
                string t2 = "재사용 " + (pc.cooldown[i] * cdm).ToString("0.0") + "초" + (max ? "" : "  →  " + (pc.cooldown[i] * cdN).ToString("0.0") + "초");
                Txt(new Rect(rr.x + 108 * S, rr.y + 46 * S, 430 * S, 30 * S), t1, 20, new Color(1, 1, 1, 0.85f));
                Txt(new Rect(rr.x + 108 * S, rr.y + 72 * S, 430 * S, 30 * S), t2, 20, new Color(1, 1, 1, 0.85f));
                int ii = i;
                string lab = max ? "최대 레벨" : "강화  " + pr.SkillCost(i) + " ●";
                if (Btn(new Rect(rr.xMax - 200 * S, rr.y + 22 * S, 180 * S, 64 * S), lab, !max && pr.CanBuySkill(i), c, 22)) { if (pr.BuySkill(ii)) Done(PlayerCombat.SkillNames[ii] + " 강화!"); }
            }

            // 하단
            if (Time.unscaledTime < shopMsgUntil)
                Txt(new Rect(r.x + 40 * S, r.yMax - 100 * S, 700 * S, 40 * S), shopMsg, 26, Good, TextAnchor.MiddleLeft, true);
            Txt(new Rect(r.x + 40 * S, r.yMax - 56 * S, 760 * S, 34 * S), "Esc / K 로 닫기 · 몬스터를 쓰러뜨리면 코인이 나와요", 18, new Color(1, 1, 1, 0.5f), TextAnchor.MiddleLeft);
            if (Btn(new Rect(r.xMax - 180 * S, r.yMax - 84 * S, 140 * S, 52 * S), "닫기", true, new Color(0.5f, 0.5f, 0.6f), 24)) Close();
        }

        void Done(string msg)
        {
            shopMsg = msg; shopMsgUntil = Time.unscaledTime + 2f;
            var p = ThirdPersonController.Instance;
            if (p != null) Fx.Burst(p.transform.position + Vector3.up * 1.2f, Gold, 24, 3.5f, 0.2f, -0.05f);
        }

        void StatRow(Rect r, string name, Color c, int lv, int max, string effect, int cost, bool can, System.Action buy)
        {
            Panel(r, Ink, 18 * S);
            Frame(r, new Color(c.r, c.g, c.b, 0.7f), 2.5f * S, 18 * S);
            Txt(new Rect(r.x + 22 * S, r.y + 10 * S, 220 * S, 40 * S), name, 28, Color.white, TextAnchor.MiddleLeft, true);
            Txt(new Rect(r.x + 160 * S, r.y + 12 * S, 100 * S, 36 * S), "Lv." + lv, 24, c, TextAnchor.MiddleLeft, true);
            for (int l = 0; l < max; l++)
                Panel(new Rect(r.x + 24 * S + l * 40 * S, r.y + 62 * S, 32 * S, 14 * S), l < lv ? c : new Color(1, 1, 1, 0.16f), 7 * S);
            Txt(new Rect(r.x + 22 * S, r.y + 88 * S, r.width - 250 * S, 40 * S), lv >= max ? "최대 단계예요!" : effect, 20, new Color(1, 1, 1, 0.8f), TextAnchor.MiddleLeft);
            if (Btn(new Rect(r.xMax - 210 * S, r.y + 44 * S, 190 * S, 70 * S), lv >= max ? "최대" : "강화  " + cost + " ●", lv < max && can, c, 24)) buy();
        }
    }
}
