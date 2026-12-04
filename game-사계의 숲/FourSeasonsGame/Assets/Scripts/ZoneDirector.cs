using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 계절 맵의 몬스터를 관리한다. 맵(섬)마다 사냥터 3곳이 있고 안쪽으로 갈수록 더 강한 몬스터(1~3단계)가 나온다.
    /// 쓰러진 몬스터는 잠시 뒤 제자리에서 다시 나타난다. 수호자는 퀘스트가 부를 때 성 앞마당에 등장.
    /// </summary>
    public class ZoneDirector : MonoBehaviour
    {
        public static ZoneDirector Instance { get; private set; }

        /// <summary>index = 계절*3 + 단계</summary>
        public GameObject[] minionTemplates = new GameObject[12];
        public GameObject[] bossTemplates = new GameObject[4];
        public SeasonShard[] shards = new SeasonShard[4];
        public float respawnSeconds = 22f;

        static readonly string[] Names = { "봄", "여름", "가을", "겨울" };
        readonly bool[] spawned = new bool[4];
        readonly bool[] bossSpawned = new bool[4];

        void Awake() { Instance = this; }

        void Start()
        {
            for (int i = 0; i < minionTemplates.Length; i++) if (minionTemplates[i] != null) minionTemplates[i].SetActive(false);
            for (int i = 0; i < 4; i++)
            {
                if (bossTemplates[i] != null) bossTemplates[i].SetActive(false);
                if (shards[i] != null) shards[i].gameObject.SetActive(false);
            }
        }

        static readonly int[] PerCamp = { 3, 3, 4 };

        public void SpawnZone(int s)
        {
            if (s < 0 || s > 3 || spawned[s]) return;
            spawned[s] = true;
            for (int t = 0; t < 3; t++)
            {
                var camps = WorldMap.Camps(s, t);
                for (int c = 0; c < camps.Length; c++)
                    for (int n = 0; n < PerCamp[t]; n++)
                    {
                        float a = n / (float)PerCamp[t] * Mathf.PI * 2f + c;
                        Vector3 p = camps[c] + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 3.4f;
                        p.y = 0.1f;
                        Spawn(minionTemplates[s * 3 + t], p);
                    }
            }
        }

        GameObject Spawn(GameObject tpl, Vector3 pos)
        {
            if (tpl == null) return null;
            var go = Instantiate(tpl, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0f), tpl.transform.parent);
            go.SetActive(true);
            return go;
        }

        public void SpawnBoss(int s)
        {
            if (s < 0 || s > 3 || bossSpawned[s]) return;
            bossSpawned[s] = true;
            Vector3 p = WorldMap.CourtPos(s); p.y = 0.1f;
            Spawn(bossTemplates[s], p);
            Fx.Ring(p, 9f, Fx.SeasonColors[s], 1.2f);
            Fx.Burst(p + Vector3.up * 2f, Fx.SeasonColors[s], 50, 7f, 0.4f);
            if (GameFlow.Instance != null) GameFlow.Instance.Toast(Names[s] + "의 수호자가 나타났어요!", 3.5f);
        }

        public void OnMinionDefeated(int s, int tier, Vector3 home)
        {
            if (QuestManager.Instance != null) QuestManager.Instance.OnKill(s, tier, false);
            StartCoroutine(Respawn(s, tier, home));
        }

        IEnumerator Respawn(int s, int tier, Vector3 home)
        {
            yield return new WaitForSeconds(respawnSeconds + tier * 4f);
            // 플레이어가 바로 옆에 있으면 조금 더 기다린다
            var p = ThirdPersonController.Instance;
            while (p != null && (p.transform.position - home).sqrMagnitude < 12f * 12f) yield return new WaitForSeconds(3f);
            var go = Spawn(minionTemplates[s * 3 + tier], home);
            if (go != null) Fx.Burst(home + Vector3.up * 0.6f, Fx.SeasonColors[s], 14, 2.5f, 0.25f);
        }

        public void OnBossDefeated(int s, Vector3 pos)
        {
            if (shards[s] != null)
            {
                shards[s].transform.position = new Vector3(pos.x, 1.3f, pos.z);
                shards[s].gameObject.SetActive(true);
            }
            if (PlayerCombat.Instance != null && !PlayerCombat.Instance.unlocked[s])
            {
                PlayerCombat.Instance.Unlock(s);
                if (GameFlow.Instance != null)
                    GameFlow.Instance.Toast(Names[s] + "의 수호자를 물리쳤어요! 스킬 [" + PlayerCombat.SkillNames[s] + "] 해금 (" + (s + 1) + "번 키)", 4.5f);
            }
            if (QuestManager.Instance != null) QuestManager.Instance.OnKill(s, 3, true);
        }
    }
}
