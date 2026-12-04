using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 실행 인자 -smoke 가 있을 때만 동작하는 자동 점검.
    /// 광장 → 분수 포탈 → 봄 마을 퀘스트(1→2→3단계 사냥터, 등불, 수호자) → 코인/강화 → 광장 복귀 → 여름·가을·겨울 맵 순회 → 사망/부활.
    /// </summary>
    public class SmokeTest : MonoBehaviour
    {
        string dir;

        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-smoke");
            if (i < 0) return;
            dir = i + 1 < args.Length ? args[i + 1] : Application.persistentDataPath;
            Directory.CreateDirectory(dir);
            StartCoroutine(Run());
        }

        void Log(string s) { Debug.Log("[SMOKE] " + s); }
        QuestManager Q { get { return QuestManager.Instance; } }
        void LogQuest(string tag)
        {
            Log(tag + ": active=" + Q.ActiveCount + " [" + Q.ActiveTitles + "] ch0=" + Q.ChapterProgress(0) + " open=" + QuestManager.IsOpen(0) + "," + QuestManager.IsOpen(1) + "," + QuestManager.IsOpen(2) + "," + QuestManager.IsOpen(3)
                + " coins=" + PlayerProgress.Instance.coins);
        }

        IEnumerator Shot(string name) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png")); yield return null; yield return null; }

        Npc FindNpc(string id) { foreach (var n in Npc.All) if (n.id == id) return n; return null; }

        IEnumerator TalkTo(string id, string shot = null)
        {
            var p = ThirdPersonController.Instance;
            var n = FindNpc(id);
            if (n == null) { Log("NPC missing: " + id); yield break; }
            Vector3 f = n.model != null ? n.model.forward : Vector3.forward;
            p.Teleport(n.transform.position + f * 2.2f + Vector3.up * 0.2f);
            yield return new WaitForSeconds(0.6f);
            if (shot != null) yield return Shot(shot + "_before");
            Q.Talk(n);
            yield return new WaitForSeconds(1.2f);
            if (shot != null) yield return Shot(shot);
            Q.DebugFinishDialog();
            yield return new WaitForSeconds(0.4f);
            if (GameUI.Instance.win != GameUI.Win.None) { Log("shop window opened by " + id); yield return Shot("shop_from_" + id); GameUI.Instance.Close(); }
            LogQuest("talk " + id);
        }

        IEnumerator Visit(Vector3 pos, float wait = 0.5f)
        {
            ThirdPersonController.Instance.Teleport(pos + Vector3.up * 0.2f);
            yield return new WaitForSeconds(wait);
        }

        /// <summary>다리 점검: 다리 한쪽 끝에서 반대쪽 끝까지 실제로 걸어서(CharacterController) 다리 위로 올라가 건너는지 본다.</summary>
        IEnumerator BridgeTest(int s)
        {
            Transform bridge = null;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == "StoneBridge" && WorldMap.MapIndex(t.position) == s) { bridge = t; break; }
            if (bridge == null) { Log("bridge " + s + ": none"); yield break; }
            var p = ThirdPersonController.Instance;
            var cc = p.GetComponent<CharacterController>();
            Vector3 c = bridge.position;
            // 다리 위 높이: 가운데로 위에서 광선
            float deck = Physics.Raycast(c + Vector3.up * 8f, Vector3.down, out var hit, 10f) ? hit.point.y - c.y : -1f;
            // 건너는 방향: 다리 메시가 더 긴 쪽
            var b = new Bounds(c, Vector3.zero);
            foreach (var r in bridge.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Vector3 lx = bridge.right, lz = bridge.forward;
            float ex = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(lx.x), 0, Mathf.Abs(lx.z))));
            float ez = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(lz.x), 0, Mathf.Abs(lz.z))));
            Vector3 axis = ex >= ez ? lx : lz; float half = Mathf.Max(ex, ez);
            Vector3 from = c - axis * (half + 1.5f), to = c + axis * (half + 1.5f);
            p.Teleport(from + Vector3.up * 0.2f);
            yield return new WaitForSeconds(0.4f);
            float maxY = 0f; float tEnd = Time.time + 8f;
            while (Time.time < tEnd)
            {
                Vector3 d = to - p.transform.position; d.y = 0f;
                if (d.magnitude < 0.8f) break;
                cc.Move(d.normalized * 3.5f * Time.deltaTime);
                maxY = Mathf.Max(maxY, p.transform.position.y - c.y);
                if (Mathf.Abs(Vector3.Dot(p.transform.position - c, axis)) < 0.6f && maxY > 0.3f && !shotBridge) { shotBridge = true; StartCoroutine(Shot("p18_bridge_" + s)); }
                yield return null;
            }
            float left = new Vector2(to.x - p.transform.position.x, to.z - p.transform.position.z).magnitude;
            Log("bridge " + s + ": deck=" + deck.ToString("F2") + " walkMaxY=" + maxY.ToString("F2") + " crossed=" + (left < 1.2f) + " left=" + left.ToString("F1"));
            shotBridge = false;
        }
        bool shotBridge;

        int KillAll(int season, int tier)
        {
            int n = 0;
            foreach (var e in new List<Enemy>(Enemy.All))
                if (!e.Dead && !e.boss && e.season == season && (tier < 0 || e.tier == tier)) { e.Damage(99999f, ThirdPersonController.Instance.transform.position, 0f); n++; }
            return n;
        }

        /// <summary>
        /// 땅 점검: 주변 캐릭터(플레이어·NPC·몬스터)의 발끝과 소품 바닥이 지면과 얼마나 떨어졌는지 잰다.
        /// 0.08m 넘게 떠 있거나 0.25m 넘게 파묻힌 것을 이름과 함께 기록한다.
        /// </summary>
        void Audit(string tag)
        {
            Vector3 c = ThirdPersonController.Instance.transform.position;
            var roots = new List<Transform> { ThirdPersonController.Instance.transform };
            foreach (var n in Npc.All) roots.Add(n.transform);
            foreach (var e in Enemy.All) if (!e.Dead && e.gameObject.activeInHierarchy) roots.Add(e.transform);
            int chars = 0, badChars = 0; float worstC = 0f; string worstCName = "-";
            foreach (var r in roots)
            {
                if ((r.position - c).magnitude > 70f) continue;
                float low = float.MaxValue;
                foreach (var rr in r.GetComponentsInChildren<Renderer>())
                {
                    if (!rr.enabled || !rr.gameObject.activeInHierarchy || rr is ParticleSystemRenderer || rr is LineRenderer || rr is TrailRenderer) continue;
                    if (rr.GetComponentInParent<Canvas>() != null || rr.name.Contains("Shadow") || rr.name.Contains("Marker") || rr.name.Contains("Ring")) continue;
                    low = Mathf.Min(low, rr.bounds.min.y);
                }
                if (low == float.MaxValue) continue;
                chars++;
                float gap = low - r.position.y;
                if (Mathf.Abs(gap) > Mathf.Abs(worstC)) { worstC = gap; worstCName = r.name; }
                if (gap > 0.08f || gap < -0.25f) badChars++;
            }
            int props = 0, badProps = 0; var bad = new List<string>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Model" || t.parent == null || (t.position - c).magnitude > 70f) continue;
                if (t.GetComponentInChildren<SkinnedMeshRenderer>() != null) continue;
                var rs = t.GetComponentsInChildren<MeshRenderer>();
                if (rs.Length == 0) continue;
                float low = float.MaxValue; foreach (var rr in rs) low = Mathf.Min(low, rr.bounds.min.y);
                props++;
                float gap = low - t.parent.position.y;
                if (gap > 0.08f || gap < (t.parent.name.Contains("Tree") ? -1.2f : -0.25f)) { badProps++; if (bad.Count < 8) bad.Add(t.parent.name + "(" + gap.ToString("F2") + ")"); }
            }
            Log("ground audit " + tag + ": chars=" + chars + " off=" + badChars + " worst=" + worstCName + "(" + worstC.ToString("F2") + ") props=" + props + " off=" + badProps + " " + string.Join(" ", bad));
            var gf = FindFirstObjectByType<GrassField>();
            Log("grass " + tag + ": instances=" + (gf != null ? gf.DrawnInstances : -1) + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("F0"));
        }

        static Portal HubPortal(int s) { foreach (var po in Portal.All) if (po.hub && po.season == s) return po; return null; }

        IEnumerator Travel(int m, string shot)
        {
            GameUI.Instance.Travel(m);
            yield return new WaitForSeconds(2.2f);
            Log("travel -> map " + m + " pos=" + ThirdPersonController.Instance.transform.position + " idx=" + WorldMap.MapIndex(ThirdPersonController.Instance.transform.position));
            if (shot != null) yield return Shot(shot);
            Audit("map " + m);
        }

        IEnumerator Run()
        {
            yield return new WaitForSeconds(1.5f);
            var p = ThirdPersonController.Instance; var pc = PlayerCombat.Instance; var st = PlayerStats.Instance; var pr = PlayerProgress.Instance;
            yield return Shot("p0_plaza");
            Log("npcs=" + Npc.All.Count + " enemies=" + Enemy.All.Count + " hp=" + st.hp + "/" + st.maxHp + " portals=" + Portal.All.Count);
            LogQuest("start");
            Audit("plaza");

            // 1) 길잡이
            yield return TalkTo("guide", "p1_guide");
            yield return TalkTo("merchant", "p1_merchant");

            // 2) 광장의 계절 문: 잠긴 여름 문은 막히고, 봄 문으로 이동
            for (int s = 0; s < 4; s++)
            {
                p.Teleport(WorldMap.HubArrival(s) + Vector3.up * 0.1f);
                p.model.rotation = Quaternion.LookRotation(new Vector3(WorldMap.HubPortalPos(s).x, 0, WorldMap.HubPortalPos(s).z) - new Vector3(p.transform.position.x, 0, p.transform.position.z));
                GameFlow.Instance.tpc.SnapBehind(p.transform, p.model.eulerAngles.y);
                yield return new WaitForSeconds(1.2f);
                yield return Shot("p2_hub_portal_" + s);
            }
            GameUI.Instance.UsePortal(HubPortal(1));
            yield return new WaitForSeconds(2.4f);
            Log("locked summer door: map=" + WorldMap.MapIndex(p.transform.position));
            p.Teleport(WorldMap.HubArrival(0) + Vector3.up * 0.1f);
            yield return new WaitForSeconds(0.5f);
            GameUI.Instance.UsePortal(HubPortal(0));
            yield return new WaitForSeconds(2.2f);
            Log("travel -> map 0 by spring door pos=" + p.transform.position + " idx=" + WorldMap.MapIndex(p.transform.position));
            yield return Shot("p3_spring_village");
            LogQuest("arrived");
            yield return TalkTo("s0a", "q1_a");
            yield return TalkTo("s0b", "q1_b");
            Log("s0a offers=" + Q.AvailableAt("s0a").Length + " s0b offers=" + Q.AvailableAt("s0b").Length);

            // 4) 1단계 사냥터
            p.Teleport(WorldMap.FieldCenter(0, 0) + new Vector3(4f, 0.2f, 4f));
            yield return new WaitForSeconds(2.5f);
            yield return Shot("p4_tier1_field");
            Audit("spring field");
            Log("spring enemies=" + Enemy.All.FindAll(e => e.season == 0).Count + " t0=" + Enemy.All.FindAll(e => e.season == 0 && e.tier == 0).Count + " hp=" + st.hp);
            pc.Attack(); pc.UseSkill(0);
            yield return new WaitForSeconds(0.25f);
            yield return Shot("p5_attack");
            int coins0 = pr.coins;
            Log("killed t0=" + KillAll(0, 0));
            yield return new WaitForSeconds(1.5f);
            Log("coins gained=" + (pr.coins - coins0));
            foreach (var it in new List<QuestItem>(QuestItem.All))
            {
                if (it.season != 0) continue;
                p.Teleport(it.transform.position - Vector3.up * 0.8f);
                yield return new WaitForSeconds(0.35f);
            }
            LogQuest("after tier1");
            yield return TalkTo("s0a");
            yield return TalkTo("s0b");
            yield return TalkTo("s0a", "q3_offer");
            yield return TalkTo("s0b");

            // 5) 강화: 코인 지급 후 구매 창
            pr.AddCoins(600);
            yield return new WaitForSeconds(0.3f);
            GameUI.Instance.OpenShop();
            yield return new WaitForSeconds(0.4f);
            yield return Shot("p6_shop");
            Log("buy atk=" + pr.BuyAtk() + " hp=" + pr.BuyHp() + " potion=" + pr.BuyPotion() + " skill0=" + pr.BuySkill(0) + " atkLv=" + pr.atkLv + " maxHp=" + st.maxHp);
            GameUI.Instance.Close();
            yield return new WaitForSeconds(0.3f);

            // 6) 2단계 사냥터
            p.Teleport(WorldMap.FieldCenter(0, 1) + new Vector3(4f, 0.2f, 4f));
            yield return new WaitForSeconds(2f);
            yield return Shot("p7_tier2_field");
            Log("killed t1=" + KillAll(0, 1));
            yield return new WaitForSeconds(1.5f);
            yield return TalkTo("s0a");
            yield return TalkTo("s0b");   // q4 수락
            LogQuest("q4 accepted");

            // 7) 등불 + 3단계 사냥터
            foreach (var lm in WorldMap.Landmarks(0)) yield return Visit(lm, 0.6f);
            p.Teleport(WorldMap.FieldCenter(0, 2) + new Vector3(4f, 0.2f, 4f));
            yield return new WaitForSeconds(2f);
            yield return Shot("p8_tier3_field");
            Log("killed t2=" + KillAll(0, 2));
            yield return new WaitForSeconds(1.5f);
            LogQuest("after q4 kills");
            yield return TalkTo("s0b");
            yield return TalkTo("s0a", "q5_guardian");
            LogQuest("guardian accepted");

            // 8) 수호자
            p.Teleport(WorldMap.CourtPos(0) + new Vector3(6f, 0.2f, 6f));
            yield return new WaitForSeconds(2.5f);
            LogQuest("at court");
            Log("boss present=" + (Enemy.ActiveBoss(p.transform.position) != null) + " enemies=" + Enemy.All.FindAll(e => e.boss).Count);
            yield return Shot("p9_boss");
            foreach (var e in new List<Enemy>(Enemy.All)) if (e.boss) e.Damage(99999f, p.transform.position, 0f);
            yield return new WaitForSeconds(1.5f);
            foreach (var s in Object.FindObjectsByType<SeasonShard>(FindObjectsSortMode.None)) if (s.seasonIndex == 0 && s.gameObject.activeInHierarchy) p.Teleport(new Vector3(s.transform.position.x, 0.2f, s.transform.position.z));
            yield return new WaitForSeconds(1.5f);
            LogQuest("after shard");
            yield return TalkTo("s0a");
            yield return new WaitForSeconds(1f);
            LogQuest("after report");
            Log("spring skill=" + pc.unlocked[0] + " shards=" + GameFlow.Instance.Shards + " summer open=" + QuestManager.IsOpen(1));

            // 9) 귀환 포탈 → 광장 → 여름
            p.Teleport(WorldMap.PortalPos(0) + new Vector3(0f, 0.2f, -3f));
            yield return new WaitForSeconds(0.6f);
            yield return Shot("p10_return_portal");
            Portal back = null; foreach (var po in Portal.All) if (!po.hub && po.season == 0) back = po;
            GameUI.Instance.UsePortal(back);
            yield return new WaitForSeconds(2.2f);
            Log("return portal -> pos=" + p.transform.position + " idx=" + WorldMap.MapIndex(p.transform.position) + " distToSpringDoor=" + (p.transform.position - WorldMap.HubPortalPos(0)).magnitude.ToString("F1"));
            yield return Shot("p11_back_plaza");
            yield return Travel(1, "p12_summer_village");
            p.Teleport(WorldMap.FieldCenter(1, 2) + new Vector3(4f, 0.2f, 4f));
            yield return new WaitForSeconds(2f);
            yield return Shot("p13_summer_t3");
            Log("summer enemies=" + Enemy.All.FindAll(e => e.season == 1).Count);

            // 10) 가을·겨울 맵 훑기
            yield return BridgeTest(WorldMap.MapIndex(p.transform.position));
            for (int s = 2; s < 4; s++)
            {
                QuestManager.Instance.OpenZone(s);
                yield return Travel(WorldMap.Plaza, null);
                yield return Travel(s, "p14_village_" + s);
                p.Teleport(WorldMap.FieldCenter(s, 1) + new Vector3(4f, 0.2f, 4f));
                yield return new WaitForSeconds(2f);
                yield return Shot("p15_field_" + s);
                p.Teleport(WorldMap.CourtPos(s) + new Vector3(8f, 0.2f, 8f));
                ZoneDirector.Instance.SpawnBoss(s);
                yield return new WaitForSeconds(2f);
                yield return Shot("p16_boss_" + s);
                Log("map " + s + " enemies=" + Enemy.All.FindAll(e => e.season == s).Count);
                yield return BridgeTest(s);
            }

            // 11) 사망/부활, 캐릭터 선택 화면
            st.Damage(99999f);
            yield return new WaitForSeconds(4f);
            Log("after death hp=" + st.hp + " dead=" + st.Dead + " pos=" + p.transform.position + " map=" + WorldMap.MapIndex(p.transform.position));
            GameFlow.Instance.DebugShowSelect();
            yield return new WaitForSeconds(2.6f);
            yield return Shot("p17_select");
            Log("DONE");
            Application.Quit();
        }
    }
}
